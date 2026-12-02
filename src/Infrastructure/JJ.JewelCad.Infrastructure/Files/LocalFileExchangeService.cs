using JJ.JewelCad.Application.Abstractions;
using Microsoft.Extensions.Options;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed class LocalFileExchangeService : IFileExchangeService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".3dm", ".stl", ".obj", ".step", ".stp", ".3mf", ".gltf", ".glb", ".png", ".jpg", ".jpeg"
    };
    private readonly long _defaultMaximumBytes;

    public LocalFileExchangeService(IOptions<JewelCadOptions> options) => _defaultMaximumBytes = options.Value.MaximumImportBytes;

    public async Task<byte[]> ImportAsync(string path, long maximumBytes, CancellationToken cancellationToken)
    {
        var fullPath = ValidatePath(path);
        var limit = Math.Clamp(maximumBytes <= 0 ? _defaultMaximumBytes : maximumBytes, 1, 250L * 1024 * 1024);
        var info = new FileInfo(fullPath);
        if (!info.Exists) throw new FileNotFoundException("The selected file does not exist.", fullPath);
        if (info.Length > limit) throw new InvalidDataException("The selected file exceeds the configured import limit.");
        await using var input = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var output = new MemoryStream(checked((int)info.Length));
        await input.CopyToAsync(output, 81920, cancellationToken).ConfigureAwait(false);
        if (output.Length > limit) throw new InvalidDataException("The selected file grew beyond the configured import limit while reading.");
        return output.ToArray();
    }

    public async Task ExportAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var fullPath = ValidatePath(path);
        if (content.Length > 250L * 1024 * 1024) throw new InvalidDataException("The export exceeds the supported size limit.");
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporary = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await output.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    private static string ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.", nameof(path));
        var fullPath = Path.GetFullPath(path);
        if (!AllowedExtensions.Contains(Path.GetExtension(fullPath))) throw new InvalidDataException("File type is not supported.");
        return fullPath;
    }
}
