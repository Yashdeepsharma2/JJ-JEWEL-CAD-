using System.Text.Json;
using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>Bounded metadata I/O. Does not create geometry or claim that the linked document is readable by Rhino.</summary>
public static class ProjectMetadataFile
{
    public const string FileName = "project.jjproject.json";
    public const long MaximumBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, MaxDepth = 24 };
    public sealed record Asset(string Id, ProjectAssetKind Kind, string RelativePath, bool Required);
    public sealed record Document(int Schema, Guid Id, string OwnerId, string Name, string DocumentPath,
        DateTimeOffset CreatedAt, DateTimeOffset ModifiedAt, JewelleryCategory Category,
        string Description, string[] Tags, Asset[] Assets, string ClientReference, string Collection,
        bool Archived, string CustomCategoryName);

    public static CadProject Load(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length == 0 || input.Length > MaximumBytes)
            throw new InvalidDataException("Project metadata is empty or exceeds 4 MiB.");
        var data = JsonSerializer.Deserialize<Document>(input, Options)
            ?? throw new InvalidDataException("Project metadata is missing.");
        if (data.Schema != CadProject.SchemaVersion || data.Assets is null || data.Tags is null ||
            data.Assets.Any(asset => asset is null))
            throw new InvalidDataException("Unsupported or malformed project metadata.");
        return new CadProject(data.Id, data.OwnerId, data.Name, data.DocumentPath,
            data.CreatedAt, data.ModifiedAt, data.Category, data.Description, data.Tags,
            data.Assets.Select(a => new ProjectAssetReference(a.Id, a.Kind, a.RelativePath, a.Required)),
            data.ClientReference, data.Collection, data.Archived, data.CustomCategoryName);
    }

    /// <summary>Writes a new metadata file only. Editing/concurrency control must be implemented before replacement is exposed.</summary>
    public static void Create(string path, CadProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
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
        using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            output.Write(bytes);
            output.Flush(flushToDisk: true);
        }
        Load(temporary); // validate serialized data before publication
        File.Move(temporary, full, overwrite: false);
    }
}
