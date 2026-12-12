using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Logging;

public sealed class RedactedJsonLoggerProvider : ILoggerProvider
{
    private readonly DiagnosticOptions _options;
    private readonly string _applicationName;
    private readonly object _gate = new();
    private bool _disposed;
    private DateTime _nextMaintenance;
    private string? _currentPath;

    public RedactedJsonLoggerProvider(DiagnosticOptions options, SensitiveDataRedactor redactor, string applicationName)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        ArgumentNullException.ThrowIfNull(redactor);
        _applicationName = SanitizeFileName(applicationName);
    }

    public ILogger CreateLogger(string categoryName) => new RedactedJsonLogger(this, categoryName);

    public void Dispose()
    {
        lock (_gate) _disposed = true;
    }

    private void Write(LogLevel level, EventId eventId, Exception? exception)
    {
        // Diagnostics are metadata-only: regex redaction cannot make arbitrary prose,
        // exception messages, scope values or model output safe to persist.
        var record = new Dictionary<string, object?>
        {
            ["timestamp"] = DateTimeOffset.UtcNow,
            ["level"] = level.ToString(),
            ["eventId"] = eventId.Id,
            ["traceId"] = Activity.Current?.TraceId.ToString(),
            ["exceptionPresent"] = exception is not null
        };
        var line = JsonSerializer.Serialize(record);

        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                var directory = ResolveLogDirectory();
                if (directory is null) { Fallback(line); return; }
                Directory.CreateDirectory(directory);
                if (DateTime.UtcNow >= _nextMaintenance)
                {
                    DeleteExpired(directory);
                    _nextMaintenance = DateTime.UtcNow.AddMinutes(1);
                }
                if (_currentPath is null || !File.Exists(_currentPath) ||
                    new FileInfo(_currentPath).Length >= Math.Clamp(_options.MaximumLogFileBytes, 65_536, 100L * 1024 * 1024))
                {
                    DeleteExpired(directory);
                    _currentPath = SelectLogPath(directory);
                }
                File.AppendAllText(_currentPath, line + Environment.NewLine);
                if (_options.EnableConsole) Fallback(line);
            }
            catch
            {
                // Logging is best-effort and must not crash the application if disk/ACL access fails.
                Fallback(line);
            }
        }
    }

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
            if (!File.Exists(path) || new FileInfo(path).Length < Math.Clamp(_options.MaximumLogFileBytes, 65_536, 100L * 1024 * 1024)) return path;
        }

        return Path.Combine(directory, $"{_applicationName}-{Guid.NewGuid():N}.jsonl");
    }

    private void DeleteExpired(string directory)
    {
        var retention = Math.Clamp(_options.RetentionDays, 1, 365);
        var threshold = DateTime.UtcNow.AddDays(-retention);
        var files = Directory.EnumerateFiles(directory, _applicationName + "-*.jsonl")
            .Select(p => new FileInfo(p)).OrderByDescending(f => f.LastWriteTimeUtc).ToArray();
        long retainedBytes = 0;
        foreach (var file in files)
        {
            try
            {
                retainedBytes += file.Length;
                if (file.LastWriteTimeUtc < threshold || retainedBytes > 64L * 1024 * 1024) file.Delete();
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

        public RedactedJsonLogger(RedactedJsonLoggerProvider provider, string category)
        {
            _provider = provider;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel) || formatter is null) return;
            _provider.Write(logLevel, eventId, exception);
        }
    }
}
