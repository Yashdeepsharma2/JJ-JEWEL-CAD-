namespace JJ.JewelCad.Domain.Projects;

public enum ProjectAssetKind
{
    Material, Gemstone, Component, Animation, RenderingScene, ManufacturingProfile,
    ExportConfiguration, Texture, Thumbnail, Other, ReferenceDocument, Conversation, DesignPlan
}

/// <summary>A file-backed asset inside the project folder. An ID alone does not restore an asset.</summary>
public sealed class ProjectAssetReference
{
    public ProjectAssetReference(string id, ProjectAssetKind kind, string relativePath, bool required = true)
    {
        Id = Guard.Required(id, nameof(id), 160);
        if (!Enum.IsDefined(typeof(ProjectAssetKind), kind))
            throw new DomainValidationException("Unknown project asset kind.", nameof(kind));
        Kind = kind;
        RelativePath = ProjectPaths.RequireRelativeFile(relativePath);
        Required = required;
    }

    public string Id { get; }
    public ProjectAssetKind Kind { get; }
    public string RelativePath { get; }
    public bool Required { get; }
}

/// <summary>Portable manifest paths. Filesystem resolution must additionally reject symlinks/reparse points.</summary>
public static class ProjectPaths
{
    public static string RequireRelativeFile(string path)
    {
        var value = Guard.Required(path, nameof(path), 1024).Replace('\\', '/');
        var parts = value.Split('/');
        if (value.StartsWith("/", StringComparison.Ordinal) ||
            parts.Any(part => part.Length == 0 || part == "." || part == ".." ||
                part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal) ||
                part.Any(c => char.IsControl(c) || "<>:\"|?*".IndexOf(c) >= 0)))
            throw new DomainValidationException("Use a relative file path with no traversal or ambiguous segments.", nameof(path));
        foreach (var part in parts)
        {
            var stem = part.Split('.')[0].ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                Enumerable.Range(1, 9).Any(i => stem == "COM" + i || stem == "LPT" + i))
                throw new DomainValidationException("Reserved device names are not project paths.", nameof(path));
        }
        return value;
    }
}
