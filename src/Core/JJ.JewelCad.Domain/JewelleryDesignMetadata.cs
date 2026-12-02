namespace JJ.JewelCad.Domain;

public sealed class JewelleryDesignMetadata
{
    public JewelleryDesignMetadata(string? description = null, string? authorId = null, IEnumerable<string>? tags = null)
    {
        Description = string.IsNullOrWhiteSpace(description) ? string.Empty : Guard.Required(description, nameof(description), 4000);
        AuthorId = string.IsNullOrWhiteSpace(authorId) ? null : Guard.Required(authorId, nameof(authorId), 160);
        Tags = (tags ?? Array.Empty<string>())
            .Select(tag => Guard.Required(tag, nameof(tags), 64))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(64)
            .ToArray();
        if ((tags?.Count() ?? 0) > 64) throw new DomainValidationException("A design may contain at most 64 metadata tags.", nameof(tags));
    }

    public string Description { get; }
    public string? AuthorId { get; }
    public string[] Tags { get; }
}
