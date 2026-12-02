using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Logging;

public sealed class RedactedJsonLoggerProvider : ILoggerProvider
{
    private readonly DiagnosticOptions _options;
    private readonly SensitiveDataRedactor _redactor;
    private readonly string _applicationName;
    private readonly LoggerExternalScopeProvider _scopeProvider = new();
    private readonly object _gate = new();
    private bool _disposed;

    public RedactedJsonLoggerProvider(DiagnosticOptions options, SensitiveDataRedactor redactor, string applicationName)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _redactor = redactor ?? throw new ArgumentNullException(nameof(redactor));
        _applicationName = SanitizeFileName(applicationName);
    }

    public ILogger CreateLogger(string categoryName) => new RedactedJsonLogger(this, categoryName);

    public void Dispose()
    {
        lock (_gate) _disposed = true;
    }

    private void Write(
        string category,
        LogLevel level,
        EventId eventId,
        string message,
        Exception? exception,
        IEnumerable<KeyValuePair<string, object?>>? state)
    {
        var safeProperties = ExtractProperties(state);
        foreach (var property in state ?? Array.Empty<KeyValuePair<string, object?>>())
        {
            if (!_redactor.IsSensitiveKey(property.Key) || property.Value is null) continue;
            var raw = Convert.ToString(property.Value, CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(raw)) message = message.Replace(raw, "[REDACTED]", StringComparison.Ordinal);
        }

        var safeScopes = new List<Dictionary<string, object?>>();
        _scopeProvider.ForEachScope((scope, target) =>
        {
            var properties = ExtractProperties(scope as IEnumerable<KeyValuePair<string, object?>>);
            if (properties.Count > 0) target.Add(properties);
        }, safeScopes);

        var record = new Dictionary<string, object?>
        {
            ["timestamp"] = DateTimeOffset.UtcNow,
            ["level"] = level.ToString(),
            ["category"] = _redactor.Redact(category),
            ["eventId"] = eventId.Id,
            ["message"] = _redactor.Redact(message),
            ["properties"] = safeProperties,
            ["scopes"] = safeScopes,
            ["traceId"] = Activity.Current?.TraceId.ToString(),
            ["spanId"] = Activity.Current?.SpanId.ToString(),
            ["exception"] = exception is null ? null : _redactor.Redact(exception.ToString())
        };
        var line = JsonSerializer.Serialize(record);

        lock (_gate)
        {
            if (_disposed) return;
            var directory = ResolveLogDirectory();
            if (directory is null)
            {
                Fallback(line);
                return;
            }

            try
            {
                Directory.CreateDirectory(directory);
                DeleteExpired(directory);
                var path = SelectLogPath(directory);
                File.AppendAllText(path, line + Environment.NewLine);
                if (_options.EnableConsole) Fallback(line);
            }
            catch
            {
                // Logging is best-effort and must not crash the application if disk/ACL access fails.
                Fallback(line);
            }
        }
    }

    private Dictionary<string, object?> ExtractProperties(IEnumerable<KeyValuePair<string, object?>>? state)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (state is null) return result;
        foreach (var property in state)
        {
            if (string.Equals(property.Key, "{OriginalFormat}", StringComparison.Ordinal)) continue;
            var key = _redactor.Redact(property.Key);
            result[key] = _redactor.IsSensitiveKey(property.Key) ? "[REDACTED]" : SafeValue(property.Value);
        }
        return result;
    }

    private object? SafeValue(object? value) => value switch
    {
        null => null,
        string text => _redactor.Redact(text),
        byte[] => "[binary omitted]",
        bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
        DateTime or DateTimeOffset or TimeSpan or Guid => value,
        Enum => value.ToString(),
        _ => "[structured value omitted]"
    };

    private string? ResolveLogDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_options.LogDirectory))
            return Path.Combine(Path.GetFullPath(_options.LogDirectory), _applicationName);
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrWhiteSpace(root) ? null : Path.Combine(root, "JJ-JEWEL-CAD", "Logs", _applicationName);
    }

    private string SelectLogPath(string directory)
    {
        var date = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        for (var index = 0; index < 10_000; index++)
        {
            var suffix = index == 0 ? string.Empty : $"-{index:000}";
            var path = Path.Combine(directory, $"{_applicationName}-{date}{suffix}.jsonl");
            if (!File.Exists(path) || new FileInfo(path).Length < Math.Max(64 * 1024, _options.MaximumLogFileBytes)) return path;
        }

        return Path.Combine(directory, $"{_applicationName}-{Guid.NewGuid():N}.jsonl");
    }

    private void DeleteExpired(string directory)
    {
        var retention = Math.Clamp(_options.RetentionDays, 1, 365);
        var threshold = DateTime.UtcNow.AddDays(-retention);
        foreach (var path in Directory.EnumerateFiles(directory, _applicationName + "-*.jsonl"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(path) < threshold) File.Delete(path);
            }
            catch
            {
                // An undeletable old diagnostic file does not prevent the application from logging.
            }
        }
    }

    private static void Fallback(string line)
    {
        try { Console.Error.WriteLine(line); }
        catch { /* Logging remains non-fatal without a console. */ }
    }

    private static string SanitizeFileName(string value) =>
        string.Concat((value ?? string.Empty).Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));

    private sealed class RedactedJsonLogger : ILogger
    {
        private readonly RedactedJsonLoggerProvider _provider;
        private readonly string _category;

        public RedactedJsonLogger(RedactedJsonLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => _provider._scopeProvider.Push(state);
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel) || formatter is null) return;
            string message;
            try { message = formatter(state, exception); }
            catch { message = "A log message could not be formatted."; }
            var properties = state as IEnumerable<KeyValuePair<string, object?>>;
            _provider.Write(_category, logLevel, eventId, message, exception, properties);
        }
    }
}
