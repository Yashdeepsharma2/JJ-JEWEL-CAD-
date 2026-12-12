using System.Text.Json;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record PackageCleanupReview(int Removed, int RetainedOrUnavailable, bool ScanLimited);

/// <summary>Explicit retention cleanup of marked, inactive package folders only. Never deletes unmarked legacy folders.</summary>
public static class ReferencePackageRetention
{
    internal const string Prefix = "JJ-JEWEL-CAD-package-";
    internal const string Marker = ".jj-package-owner.json";
    private sealed record Ownership(int SchemaVersion, string Folder, DateTimeOffset CreatedAt);

    internal static FileStream MarkOwned(string root)
    {
        var marker = new FileStream(Path.Combine(root, Marker), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            JsonSerializer.Serialize(marker, new Ownership(1, Path.GetFileName(root), DateTimeOffset.UtcNow));
            marker.Flush(true);
            return marker;
        }
        catch { marker.Dispose(); throw; }
    }

    public static PackageCleanupReview CleanupExpired(string parent, DateTimeOffset now, TimeSpan retention)
    {
        if (retention < TimeSpan.FromHours(1) || retention > TimeSpan.FromDays(30)) throw new ArgumentOutOfRangeException(nameof(retention));
        parent = Path.GetFullPath(parent);
        if (!Directory.Exists(parent)) return new(0, 0, false);
        if (Reparse(parent)) throw new IOException("Retention parent must not be a reparse point.");
        var roots = Directory.EnumerateDirectories(parent, Prefix + "*", SearchOption.TopDirectoryOnly).Take(201).ToArray();
        var removed = 0; var retained = 0;
        foreach (var root in roots.Take(200))
        {
            try
            {
                var name = Path.GetFileName(root);
                if (Reparse(root) || !Guid.TryParseExact(name[Prefix.Length..], "N", out _)) { retained++; continue; }
                var path = Path.Combine(root, Marker);
                if (!File.Exists(path) || Reparse(path)) { retained++; continue; }
                // Active processes hold this marker exclusively until package session disposal.
                using (var marker = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    if (marker.Length is < 2 or > 4096) { retained++; continue; }
                    using var json = JsonDocument.Parse(marker, new JsonDocumentOptions { MaxDepth = 4 });
                    var p = json.RootElement;
                    if (p.ValueKind != JsonValueKind.Object || p.EnumerateObject().Count() != 3 || p.EnumerateObject().Select(v => v.Name).Distinct(StringComparer.Ordinal).Count() != 3 ||
                        p.GetProperty("SchemaVersion").GetInt32() != 1 || p.GetProperty("Folder").GetString() != name)
                    { retained++; continue; }
                    var created = p.GetProperty("CreatedAt").GetDateTimeOffset();
                    if (created > now || now - created < retention) { retained++; continue; }
                    VerifyTree(root);
                }
                Directory.Delete(root, true);
                removed++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            { retained++; }
        }
        return new(removed, retained, roots.Length > 200);
    }

    private static bool Reparse(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    private static void VerifyTree(string root)
    {
        var pending = new Stack<string>(); pending.Push(root); var count = 0;
        while (pending.Count > 0)
            foreach (var child in Directory.EnumerateFileSystemEntries(pending.Pop()))
            {
                if (++count > 2000 || Reparse(child)) throw new IOException("Unsafe/excessive package tree; cleanup refused.");
                if (Directory.Exists(child)) pending.Push(child);
            }
    }
}
