namespace JJ.JewelCad.Domain.Projects;

/// <summary>Immutable metadata for a native Rhino document; never a substitute geometry format.</summary>
public sealed class CadProject
{
    public const int SchemaVersion = 1;
    public const int MaximumAssets = 4096;

    public CadProject(Guid id, string ownerId, string name, string documentPath,
        DateTimeOffset createdAt, DateTimeOffset modifiedAt, JewelleryCategory category,
        string? description = null, IEnumerable<string>? tags = null,
        IEnumerable<ProjectAssetReference>? assets = null, string? clientReference = null,
        string? collection = null, bool archived = false, string? customCategoryName = null)
    {
        if (id == Guid.Empty) throw new DomainValidationException("Project ID is required.", nameof(id));
        if (createdAt == default || modifiedAt < createdAt)
            throw new DomainValidationException("Project timestamps are invalid.", nameof(modifiedAt));
        if (!Enum.IsDefined(typeof(JewelleryCategory), category))
            throw new DomainValidationException("Unknown jewellery category.", nameof(category));
        Id = id;
        OwnerId = Guard.Required(ownerId, nameof(ownerId), 200);
        Name = Guard.Required(name, nameof(name), 120);
        DocumentPath = ProjectPaths.RequireRelativeFile(documentPath);
        if (!DocumentPath.EndsWith(".3dm", StringComparison.OrdinalIgnoreCase))
            throw new DomainValidationException("Projects must reference a native .3dm document.", nameof(documentPath));
        CreatedAt = createdAt.ToUniversalTime();
        ModifiedAt = modifiedAt.ToUniversalTime();
        Category = category;
        CustomCategoryName = Optional(customCategoryName, 120);
        if (category == JewelleryCategory.Custom && CustomCategoryName.Length == 0)
            throw new DomainValidationException("Name the custom jewellery category.", nameof(customCategoryName));
        Description = Optional(description, 8000);
        ClientReference = Optional(clientReference, 200);
        Collection = Optional(collection, 200);
        Archived = archived;
        var cleanTags = (tags ?? Array.Empty<string>()).Take(65)
            .Select(tag => Guard.Required(tag, nameof(tags), 64)).ToArray();
        if (cleanTags.Length > 64)
            throw new DomainValidationException("At most 64 tags are supported.", nameof(tags));
        Tags = Array.AsReadOnly(cleanTags.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var links = (assets ?? Array.Empty<ProjectAssetReference>()).Take(MaximumAssets + 1).ToArray();
        if (links.Length > MaximumAssets || links.Any(link => link is null))
            throw new DomainValidationException("Invalid project asset list.", nameof(assets));
        if (links.GroupBy(link => link.Id, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1) ||
            links.Select(link => link.RelativePath).Append(DocumentPath)
                .GroupBy(path => path, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new DomainValidationException("Asset IDs and project file paths must be unique.", nameof(assets));
        Assets = Array.AsReadOnly(links);
    }

    public Guid Id { get; }
    public string OwnerId { get; }
    public string Name { get; }
    public string DocumentPath { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ModifiedAt { get; }
    public JewelleryCategory Category { get; }
    public string CustomCategoryName { get; }
    public string Description { get; }
    public string ClientReference { get; }
    public string Collection { get; }
    public bool Archived { get; }
    public IReadOnlyList<string> Tags { get; }
    public IReadOnlyList<ProjectAssetReference> Assets { get; }

    private static string Optional(string? value, int limit) =>
        (value is null || string.IsNullOrWhiteSpace(value)) ? string.Empty : Guard.Required(value, nameof(value), limit);
}
