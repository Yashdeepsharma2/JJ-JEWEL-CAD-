using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>Per-user JSON-lines diagnostics. Message/state/exception text is intentionally never persisted.</summary>
internal sealed class RhinoJsonLoggerProvider : ILoggerProvider
{
    private const long MaximumLogBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly string _logPath;
    private int _disposed;

    public RhinoJsonLoggerProvider()
    {
        _logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JJ-JEWEL-CAD",
            "RhinoPlugin",
            "diagnostics.jsonl");
    }

    public string LogPath => _logPath;

    public ILogger CreateLogger(string categoryName) => new JsonLineLogger(this, categoryName);

    public void Dispose() => Interlocked.Exchange(ref _disposed, 1);

    private bool IsEnabled(LogLevel level) =>
        Volatile.Read(ref _disposed) == 0 &&
        (level == LogLevel.Information || level == LogLevel.Warning || level == LogLevel.Error || level == LogLevel.Critical);

    private void Write(LogLevel level, string category, EventId eventId, Exception? exception)
    {
        if (!IsEnabled(level)) return;
        var entry = new Dictionary<string, object?>
        {
            ["timestampUtc"] = DateTimeOffset.UtcNow,
            ["level"] = level.ToString(),
            ["category"] = category,
            ["eventId"] = eventId.Id,
            ["eventName"] = eventId.Name ?? "unnamed"
        };
        if (exception is not null) entry["exceptionType"] = exception.GetType().FullName;

        var json = JsonSerializer.Serialize(entry, JsonOptions);
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
                if (File.Exists(_logPath) && new FileInfo(_logPath).Length >= MaximumLogBytes)
                {
                    var backupPath = _logPath + ".1";
                    if (File.Exists(backupPath)) File.Delete(backupPath);
                    File.Move(_logPath, backupPath);
                }
                File.AppendAllText(_logPath, json + Environment.NewLine, new System.Text.UTF8Encoding(false));
            }
        }
        catch (Exception writeFailure) when (writeFailure is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException)
        {
            // Diagnostics are best-effort and must never prevent Rhino from opening or closing.
        }
    }

    private sealed class JsonLineLogger : ILogger
    {
        private readonly RhinoJsonLoggerProvider _provider;
        private readonly string _category;

        public JsonLineLogger(RhinoJsonLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => _provider.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (formatter is null) throw new ArgumentNullException(nameof(formatter));
            _provider.Write(logLevel, _category, eventId, exception);
        }
    }

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();
        public void Dispose() { }
    }
}
