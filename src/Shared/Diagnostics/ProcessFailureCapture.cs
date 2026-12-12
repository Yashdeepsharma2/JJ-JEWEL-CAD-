using System;
using System.IO;
using System.Threading.Tasks;
using System.Text.Json;

namespace JJ.JewelCad.Diagnostics;

/// <summary>Best-effort metadata only. Never marks unknown task exceptions observed or resumes a failed operation.</summary>
public sealed class ProcessFailureCapture : IDisposable
{
    private readonly object _gate = new();
    private readonly string _directory;
    private readonly string _marker;
    private bool _disposed;
    public ProcessFailureCapture(string component) : this(component, Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JJ-JEWEL-CAD", "Logs", "Failures")) { }

    internal ProcessFailureCapture(string component, string root)
    {
        if (component is not ("Customer" or "Owner" or "RhinoPlugin")) throw new ArgumentOutOfRangeException(nameof(component));
        _directory = Path.Combine(root, component);
        _marker = Path.Combine(_directory, "session.open");
        try
        {
            Directory.CreateDirectory(_directory);
            var interrupted = File.Exists(_marker);
            File.WriteAllText(_marker, "schema=1\n");
            Record(interrupted ? "previous-session-not-closed" : "session-start", null);
        }
        catch { /* Failure capture cannot prevent startup. */ }
        AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
        TaskScheduler.UnobservedTaskException += OnUnobserved;
    }
    private void OnUnhandled(object sender, UnhandledExceptionEventArgs e) => Record("process-unhandled", e.ExceptionObject as Exception);
    private void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e) => Record("task-unobserved", e.Exception);
    public void Record(string code, Exception? exception)
    {
        if (code is not ("process-unhandled" or "task-unobserved" or "ui-unhandled" or "startup-failed" or "previous-session-not-closed" or "session-start")) return;
        try
        {
            lock (_gate)
            {
                if (_disposed) return;
                Directory.CreateDirectory(_directory);
                var path = Path.Combine(_directory, "failures.jsonl");
                if (File.Exists(path) && new FileInfo(path).Length >= 256 * 1024) File.Move(path, path + ".1", true);
                File.AppendAllText(path, JsonSerializer.Serialize(new { schema = 1, timestamp = DateTimeOffset.UtcNow, code, exceptionPresent = exception is not null }) + Environment.NewLine);
            }
        }
        catch { /* Disk full, corruption and ACL failures must not mask original failure. */ }
    }
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
            try { File.Delete(_marker); } catch { /* A stale marker is only an interruption hint. */ }
        }
    }
}
