using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>Bounded metadata I/O. Does not create geometry or claim that the linked document is readable by Rhino.</summary>
public static class ProjectMetadataFile
{
    public const string FileName = "project.jjproject.json";
    public const long MaximumBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, MaxDepth = 24, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public sealed record Asset(string Id, ProjectAssetKind Kind, string RelativePath, bool Required);
    public sealed record Document(int Schema, Guid Id, string OwnerId, string Name, string DocumentPath,
        DateTimeOffset CreatedAt, DateTimeOffset ModifiedAt, JewelleryCategory Category,
        string Description, string[] Tags, Asset[] Assets, string ClientReference, string Collection,
        bool Archived, string CustomCategoryName);

    public static CadProject Load(string path)
    {
        var bytes = ReadBytes(path);
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
        void Check(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in value.EnumerateObject()) { if (!seen.Add(p.Name)) throw new InvalidDataException("Duplicate project metadata field."); Check(p.Value); }
            }
            else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) Check(item);
        }
        Check(json.RootElement);
        var data = JsonSerializer.Deserialize<Document>(bytes, Options) ?? throw new InvalidDataException("Project metadata is missing.");
        if (data.Schema != CadProject.SchemaVersion || data.Assets is null || data.Tags is null ||
            data.Assets.Any(asset => asset is null))
            throw new InvalidDataException("Unsupported or malformed project metadata.");
        return new CadProject(data.Id, data.OwnerId, data.Name, data.DocumentPath,
            data.CreatedAt, data.ModifiedAt, data.Category, data.Description, data.Tags,
            data.Assets.Select(a => new ProjectAssetReference(a.Id, a.Kind, a.RelativePath, a.Required)),
            data.ClientReference, data.Collection, data.Archived, data.CustomCategoryName);
    }

    public static string Fingerprint(string path) => Convert.ToHexString(SHA256.HashData(ReadBytes(path)));
    private static byte[] ReadBytes(string path)
    {
        RejectLinks(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Project metadata outside byte budget.");
        using var output = new MemoryStream(); var block = new byte[8192]; int count;
        while ((count = input.Read(block, 0, block.Length)) != 0)
        { if (output.Length + count > MaximumBytes) throw new InvalidDataException("Growing project metadata exceeds byte budget."); output.Write(block, 0, count); }
        return output.ToArray();
    }
    private static void RejectLinks(string path)
    {
        var full = Path.GetFullPath(path);
        if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked project metadata refused.");
        for (DirectoryInfo? directory = new DirectoryInfo(Path.GetDirectoryName(full)!); directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked project directory refused.");
    }
    /// <summary>Cooperating-writer lock plus exact hash check; never rebinds identity/owner. Not a hostile-filesystem transaction.</summary>
    public static void Update(string path, string expectedSha256, CadProject replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        RejectLinks(path); RejectLinks(path + ".jjlock");
        using var lease = new FileStream(path + ".jjlock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (!string.Equals(Fingerprint(path), expectedSha256, StringComparison.Ordinal)) throw new IOException("Project changed; reload before editing.");
        var original = Load(path);
        if (original.Id != replacement.Id || original.OwnerId != replacement.OwnerId || original.CreatedAt != replacement.CreatedAt || replacement.ModifiedAt < original.ModifiedAt)
            throw new InvalidDataException("Project identity/owner/history cannot be replaced by metadata edits.");
        var staged = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, ".jj-edit-" + Guid.NewGuid().ToString("N"));
        try
        {
            Create(staged, replacement);
            if (Fingerprint(path) != expectedSha256) throw new IOException("Project changed during preparation; original retained.");
            RejectLinks(path);
            File.Move(staged, path, true);
        }
        finally { if (File.Exists(staged) && (File.GetAttributes(staged) & FileAttributes.ReparsePoint) == 0) File.Delete(staged); }
    }

    /// <summary>Writes new metadata only; replacement requires Update with the exact previous hash.</summary>
    public static void Create(string path, CadProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        RejectLinks(path);
        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full)!;
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
        var document = new Document(CadProject.SchemaVersion, project.Id, project.OwnerId, project.Name,
            project.DocumentPath, project.CreatedAt, project.ModifiedAt, project.Category, project.Description,
            project.Tags.ToArray(), project.Assets.Select(a => new Asset(a.Id, a.Kind, a.RelativePath, a.Required)).ToArray(),
            project.ClientReference, project.Collection, project.Archived, project.CustomCategoryName);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, Options);
        if (bytes.LongLength > MaximumBytes) throw new InvalidDataException("Project metadata exceeds 4 MiB.");
        var temporary = Path.Combine(parent, ".jj-metadata-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            Load(temporary); // validate serialized data before publication
            RejectLinks(full);
            File.Move(temporary, full, overwrite: false);
        }
        finally
        {
            // Only this operation's random stage, never a shared cache or user's project file.
            if (File.Exists(temporary) && (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) == 0) File.Delete(temporary);
        }
    }
}
