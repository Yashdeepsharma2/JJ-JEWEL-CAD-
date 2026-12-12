using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Diagnostics;
using JJ.JewelCad.Infrastructure.Logging;
using Microsoft.Extensions.Logging;

internal static class DiagnosticsPrivacyChecks
{
    public static async Task RunAsync()
    {
        var directory = Path.Combine(Path.GetTempPath(), "jj-diagnostics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const string secret = "private-design-and-proof-not-for-diagnostics";
            var options = new DiagnosticOptions { LogDirectory = directory, MaximumLogFileBytes = 65_536 };
            var timer = Stopwatch.StartNew();
            using (var provider = new RedactedJsonLoggerProvider(options, new SensitiveDataRedactor(), "JJ-JEWEL-CAD"))
            {
                var logger = provider.CreateLogger(secret);
                using var scope = logger.BeginScope(secret);
                for (var i = 0; i < 2000; i++)
                    logger.Log(LogLevel.Warning, new EventId(42, secret), secret, new InvalidOperationException(secret),
                        (_, _) => throw new InvalidOperationException("Formatter must never be invoked"));
            }
            timer.Stop();
            var logs = Directory.GetFiles(Path.Combine(directory, "JJ-JEWEL-CAD"), "*.jsonl");
            if (logs.Length < 2 || logs.Any(p => File.ReadAllText(p).Contains(secret, StringComparison.Ordinal))) throw new InvalidOperationException("Diagnostic rotation/privacy regression.");
            foreach (var line in logs.SelectMany(File.ReadLines))
            {
                using var json = JsonDocument.Parse(line);
                if (json.RootElement.GetProperty("eventId").GetInt32() != 42 || json.RootElement.TryGetProperty("message", out _)) throw new InvalidOperationException("Metadata contract changed.");
            }
            // Old log schemas are not safe to copy even if their producer called them redacted.
            await File.WriteAllTextAsync(Path.Combine(directory, "legacy.jsonl"),
                JsonSerializer.Serialize(new { timestamp = DateTimeOffset.UtcNow, level = "Error", eventId = 7, message = secret, exception = secret, path = secret }) + "\nnot-json\n{\"timestamp\":42}\n");
            var target = Path.Combine(directory, "support.zip");
            var exporter = new DiagnosticsExportService(options);
            await exporter.ExportAsync(target, CancellationToken.None);
            using (var archive = ZipFile.OpenRead(target))
            {
                if (archive.Entries.Count != 1 || archive.Entries[0].FullName != "diagnostics-metadata.jsonl") throw new InvalidOperationException("Unexpected diagnostic bundle content.");
                using var reader = new StreamReader(archive.Entries[0].Open());
                var content = await reader.ReadToEndAsync();
                if (content.Contains(secret, StringComparison.Ordinal) || !content.Contains("\"eventId\":7", StringComparison.Ordinal)) throw new InvalidOperationException("Legacy log export leaked prose or lost safe metadata.");
            }
            var original = await File.ReadAllBytesAsync(target);
            try { await exporter.ExportAsync(target, CancellationToken.None); throw new InvalidOperationException("Existing export overwritten."); }
            catch (IOException) { }
            if (!original.SequenceEqual(await File.ReadAllBytesAsync(target))) throw new InvalidOperationException("Existing export changed.");
            using var canceled = new CancellationTokenSource(); canceled.Cancel();
            var canceledTarget = Path.Combine(directory, "canceled.zip");
            try { await exporter.ExportAsync(canceledTarget, canceled.Token); throw new InvalidOperationException("Canceled export published."); }
            catch (OperationCanceledException) { }
            if (File.Exists(canceledTarget) || Directory.GetFiles(directory, "*.tmp").Length != 0) throw new InvalidOperationException("Export left incomplete artifact.");
            Console.WriteLine($"MEASURED synthetic metadata logging: 2000 events, {timer.Elapsed.TotalMilliseconds:F1} ms, {logs.Length} files. Not a Rhino/UI/startup benchmark.");
            Console.WriteLine("PASS: metadata-only logging without formatter evaluation; rotation, legacy sanitization, no-overwrite and cancellation cleanup.");
        }
        finally { Directory.Delete(directory, true); }
    }
}
