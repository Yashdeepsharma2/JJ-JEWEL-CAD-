using System.IO.Compression;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Diagnostics;

public sealed class DiagnosticsExportService : IDiagnosticsExportService
{
    private readonly DiagnosticOptions _options;

    public DiagnosticsExportService(DiagnosticOptions options) => _options = options;

    public async Task<string> ExportAsync(string destinationPath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("Destination is required.", nameof(destinationPath));
        var directory = _options.LogDirectory;
        if (string.IsNullOrWhiteSpace(directory))
        {
            directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JJ-JEWEL-CAD", "Logs");
        }

        var target = Path.GetFullPath(destinationPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + ".tmp";
        try
        {
            await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous))
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                if (Directory.Exists(directory))
                {
                    foreach (var path in Directory.EnumerateFiles(directory, "*.jsonl").Take(100))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var info = new FileInfo(path);
                        if (info.Length > 20 * 1024 * 1024) continue;
                        var entry = archive.CreateEntry(Path.GetFileName(path), CompressionLevel.Fastest);
                        await using var entryStream = entry.Open();
                        await using var source = File.OpenRead(path);
                        await source.CopyToAsync(entryStream, cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            File.Move(temporary, target, overwrite: true);
            return target;
        }
        catch
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
            throw;
        }
    }
}
