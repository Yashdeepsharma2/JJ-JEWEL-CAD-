using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record ReferencePackageEntry(string RelativePath, long Bytes, long CompressedBytes, string Kind, bool Supported);
public sealed record ReferencePackageReview(string SourceSha256, long ExpandedBytes, IReadOnlyList<ReferencePackageEntry> Entries, string Notice);
public sealed record ExtractedReferenceFile(string RelativePath, long Bytes, string Sha256, string Kind, bool Supported);
public sealed class ReferencePackageLease : IDisposable
{
    private FileStream? _ownership;
    internal ReferencePackageLease(string root, ReferencePackageReview review, IReadOnlyList<ExtractedReferenceFile> files, FileStream ownership)
    { Root = root; Review = review; Files = files; _ownership = ownership; }
    public string Root { get; }
    public ReferencePackageReview Review { get; }
    public IReadOnlyList<ExtractedReferenceFile> Files { get; }
    public void Dispose()
    {
        Interlocked.Exchange(ref _ownership, null)?.Dispose();
        if (Directory.Exists(Root)) Directory.Delete(Root, true); // Only the GUID directory created by this service; report cleanup failures.
    }
}

/// <summary>Bounded data-only ZIP review then explicit extraction to owned temporary storage. Never launch or automatically analyze package entries.</summary>
public static class ReferencePackageReader
{
    public const int MaximumArchiveBytes = 50 * 1024 * 1024;
    public const long MaximumExpandedBytes = 100 * 1024 * 1024;
    public const int MaximumEntries = 200;
    private static readonly uint[] CrcTable = BuildCrcTable();
    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++) value = (value >> 1) ^ (0xedb88320u & (uint)-(int)(value & 1));
            table[index] = value;
        }
        return table;
    }
    private static readonly HashSet<string> NestedArchives = new(StringComparer.OrdinalIgnoreCase) { ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz" };
    public static ReferencePackageReview Review(byte[] source)
    {
        if (source is null || source.Length is < 22 or > MaximumArchiveBytes) throw new InvalidDataException("ZIP exceeds compressed byte limit or is empty/truncated.");
        using var zip = new ZipArchive(new MemoryStream(source, false), ZipArchiveMode.Read);
        if (zip.Entries.Count is < 1 or > MaximumEntries) throw new InvalidDataException("ZIP entry count outside 1–200.");
        var entries = new List<ReferencePackageEntry>(); var paths = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); long total = 0;
        foreach (var entry in zip.Entries)
        {
            var directory = entry.FullName.EndsWith("/", StringComparison.Ordinal);
            var path = SafePath(directory ? entry.FullName[..^1] : entry.FullName);
            var mode = (entry.ExternalAttributes >> 16) & 0xF000;
            if (mode != 0 && mode != 0x8000 && mode != 0x4000 || (entry.ExternalAttributes & 0x400) != 0)
                throw new InvalidDataException("ZIP special files, symlinks and reparse entries are forbidden.");
            if (!paths.TryAdd(path, directory)) throw new InvalidDataException("ZIP contains ambiguous/duplicate paths.");
            if (directory) { if (entry.Length != 0) throw new InvalidDataException("Directory entry contains payload."); continue; }
            if (NestedArchives.Contains(Path.GetExtension(path))) throw new InvalidDataException("Nested archives are forbidden; DOCX is treated only as an unparsed document asset.");
            if (entry.Length < 0 || entry.CompressedLength < 0 || entry.CompressedLength > source.Length || entry.Length > MaximumExpandedBytes ||
                (total += entry.Length) > MaximumExpandedBytes || entry.Length > Math.Max(1, entry.CompressedLength) * 100L)
                throw new InvalidDataException("ZIP expanded bytes or 100:1 expansion-ratio budget exceeded.");
            var (kind, supported) = Classify(path);
            entries.Add(new(path, entry.Length, entry.CompressedLength, kind, supported));
        }
        foreach (var path in paths.Keys)
        {
            var segments = path.Split('/'); var prefix = segments[0];
            for (var i = 1; i < segments.Length; i++)
            {
                if (paths.TryGetValue(prefix, out var isDirectory) && !isDirectory) throw new InvalidDataException("ZIP file/directory prefix collision.");
                prefix += "/" + segments[i];
            }
        }
        if (entries.Count == 0) throw new InvalidDataException("Package has no files.");
        return new(Convert.ToHexString(SHA256.HashData(source)), total, entries.AsReadOnly(),
            "Metadata review only; not verified file content or parser safety. Unsupported entries remain inert. No extraction/upload/analysis yet. Original ZIP preserved during explicitly approved temporary extraction; source files are never overwritten. Nested generic archives/special files rejected. DOCX is not recursively unpacked here.");
    }
    public static async Task<ReferencePackageLease> ExtractAsync(byte[] source, string reviewedSha256, bool userApproved, CancellationToken token)
    {
        if (!userApproved) throw new UnauthorizedAccessException("Review and explicit local extraction approval required.");
        if (source is null || source.Length > MaximumArchiveBytes) throw new InvalidDataException("ZIP byte budget exceeded.");
        var snapshot = (byte[])source.Clone(); var review = Review(snapshot);
        if (!string.Equals(review.SourceSha256, reviewedSha256, StringComparison.Ordinal)) throw new InvalidDataException("Package changed since review; inspect again.");
        token.ThrowIfCancellationRequested();
        var root = Path.Combine(Path.GetTempPath(), ReferencePackageRetention.Prefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        FileStream? ownership = null;
        try
        {
            ownership = ReferencePackageRetention.MarkOwned(root);
            await File.WriteAllBytesAsync(Path.Combine(root, "source.zip"), snapshot, token).ConfigureAwait(false);
            var assets = Path.Combine(root, "assets"); Directory.CreateDirectory(assets);
            using var zip = new ZipArchive(new MemoryStream(snapshot, false), ZipArchiveMode.Read);
            var files = new List<ExtractedReferenceFile>(); long actualTotal = 0;
            foreach (var entry in zip.Entries)
            {
                token.ThrowIfCancellationRequested();
                var directory = entry.FullName.EndsWith("/", StringComparison.Ordinal);
                var path = SafePath(directory ? entry.FullName[..^1] : entry.FullName);
                var target = Path.Combine(assets, path.Replace('/', Path.DirectorySeparatorChar));
                if (directory) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using var input = entry.Open();
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, true);
                var buffer = new byte[8192]; long actual = 0; int read; uint crc = 0xffffffff;

                while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    actual += read; actualTotal += read;
                    if (actual > entry.Length || actualTotal > MaximumExpandedBytes || actual > Math.Max(1, entry.CompressedLength) * 100L)
                        throw new InvalidDataException("Actual ZIP expansion exceeds reviewed/allowed budget.");
                    for (var b = 0; b < read; b++) crc = (crc >> 8) ^ CrcTable[(crc ^ buffer[b]) & 255];
                    hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                }
                if (actual != entry.Length || ~crc != entry.Crc32) throw new InvalidDataException("ZIP entry length/CRC mismatch.");
                var (kind, supported) = Classify(path);
                files.Add(new(path, actual, Convert.ToHexString(hash.GetHashAndReset()), kind, supported));
            }
            token.ThrowIfCancellationRequested();
            return new(root, review, files.AsReadOnly(), ownership);
        }
        catch { ownership?.Dispose(); Directory.Delete(root, true); throw; }
    }
    private static string SafePath(string path)
    {
        if (path.Contains('\\') || path.Length > 512 || path != path.Normalize(NormalizationForm.FormC)) throw new InvalidDataException("ZIP path must be bounded, canonical NFC, forward-slash relative syntax.");
        path = ProjectPaths.RequireRelativeFile(path);
        if (path.Split('/').Length > 8) throw new InvalidDataException("ZIP folder nesting exceeds eight segments.");
        return path;
    }
    private static (string Kind, bool Supported) Classify(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".txt" or ".md" or ".csv" or ".docx" => ("document (separate bounded reader)", true),
        ".png" or ".jpg" or ".jpeg" => ("image (separate native decode/re-encode)", true),
        ".obj" or ".stl" => ("mesh (supported subsets only)", true),
        ".3dm" => ("CAD (separate offline/native inspector required)", false),
        ".step" or ".stp" => ("STEP (qualified native translator required)", false),
        ".pdf" => ("PDF/OCR (unsupported reader)", false),
        _ => ("unsupported inert file; never execute", false)
    };
}
