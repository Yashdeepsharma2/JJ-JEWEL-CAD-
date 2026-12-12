using System.IO.Compression;
using System.Text;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Diagnostics;

/// <summary>Explicit local export. Reconstructs metadata; never copies legacy log prose or raw files.</summary>
public sealed class DiagnosticsExportService : IDiagnosticsExportService
{
    private readonly DiagnosticOptions _options;
    private const int MaximumRecords = 20_000;
    private const long MaximumInputBytes = 8 * 1024 * 1024;
    public DiagnosticsExportService(DiagnosticOptions options) => _options = options;

    public async Task<string> ExportAsync(string destinationPath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("Destination is required.", nameof(destinationPath));
        var directory = Path.GetFullPath(_options.LogDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JJ-JEWEL-CAD", "Logs"));
        var target = Path.GetFullPath(destinationPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                var entry = archive.CreateEntry("diagnostics-metadata.jsonl", CompressionLevel.Fastest);
                await using var stream = entry.Open();
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                long bytes = 0; var records = 0; var skipped = 0;
                // Only fixed application directories, never recursive traversal of private project trees.
                foreach (var folder in new[] { directory, Path.Combine(directory, "JJ-JEWEL-CAD"), Path.Combine(directory, "JJ-JEWEL-OWNER") })
                {
                    if (!Directory.Exists(folder) || IsReparse(directory) || IsReparse(folder)) continue;
                    foreach (var path in Directory.EnumerateFiles(folder, "*.jsonl").Take(100))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var info = new FileInfo(path);
                        if (IsReparse(path) || info.Length > 2 * 1024 * 1024 || bytes + info.Length > MaximumInputBytes) { skipped++; continue; }
                        bytes += info.Length;
                        // Snapshot bound also applies if a producer appends after the size check.
                        await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.Asynchronous);
                        var buffer = new byte[checked((int)info.Length)]; var read = 0;
                        while (read < buffer.Length)
                        {
                            var count = await source.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false);
                            if (count == 0) break;
                            read += count;
                        }
                        using var reader = new StringReader(Encoding.UTF8.GetString(buffer, 0, read));
                        while (reader.ReadLine() is { } line)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (records >= MaximumRecords) { skipped++; break; }
                            if (line.Length > 4096) { skipped++; continue; }
                            try
                            {
                                using var json = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 8 });
                                var root = json.RootElement;
                                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("timestamp", out var time) ||
                                    !time.TryGetDateTimeOffset(out var timestamp) || !root.TryGetProperty("eventId", out var id) || !id.TryGetInt32(out var eventId)) { skipped++; continue; }
                                var level = root.TryGetProperty("level", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
                                if (level is not ("Trace" or "Debug" or "Information" or "Warning" or "Error" or "Critical")) { skipped++; continue; }
                                await writer.WriteLineAsync(JsonSerializer.Serialize(new { timestamp, level, eventId }).AsMemory(), cancellationToken).ConfigureAwait(false);
                                records++;
                            }
                            catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { skipped++; }
                        }
                    }
                }
                await writer.WriteLineAsync(JsonSerializer.Serialize(new { schema = 1, records, skipped, scope = "Bounded metadata only; no crash dump, design, raw log, message, path, identity or credential. Absence is not proof of health." }).AsMemory(), cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: false);
            return target;
        }
        catch
        {
            try { File.Delete(temporary); } catch { /* Preserve original failure. */ }
            throw;
        }
    }
    private static bool IsReparse(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}
