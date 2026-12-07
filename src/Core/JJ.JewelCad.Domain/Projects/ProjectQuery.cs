namespace JJ.JewelCad.Domain.Projects;

public enum ProjectSort { Name, CreatedNewest, ModifiedNewest }

/// <summary>Searches supplied, actual metadata only. Owner filtering is mandatory, not authorization for filesystem access.</summary>
public sealed class ProjectQuery
{
    public ProjectQuery(string ownerId) => OwnerId = Guard.Required(ownerId, nameof(ownerId), 200);
    public string OwnerId { get; }
    public string? Search { get; set; }
    public JewelleryCategory? Category { get; set; }
    public string? Tag { get; set; }
    public bool IncludeArchived { get; set; }
    public DateTimeOffset? ModifiedSince { get; set; }
    public ProjectSort Sort { get; set; } = ProjectSort.ModifiedNewest;

    public IReadOnlyList<CadProject> Apply(IEnumerable<CadProject> projects)
    {
        if (projects is null) throw new ArgumentNullException(nameof(projects));
        if (!Enum.IsDefined(typeof(ProjectSort), Sort) ||
            (Category.HasValue && !Enum.IsDefined(typeof(JewelleryCategory), Category.Value)))
            throw new DomainValidationException("Invalid project query.", nameof(Sort));
        var text = Search?.Trim();
        var rows = projects.Where(p => string.Equals(p.OwnerId, OwnerId, StringComparison.Ordinal))
            .Where(p => IncludeArchived || !p.Archived)
            .Where(p => !Category.HasValue || p.Category == Category.Value)
            .Where(p => (Tag is null || string.IsNullOrWhiteSpace(Tag)) || p.Tags.Contains(Tag!, StringComparer.OrdinalIgnoreCase))
            .Where(p => !ModifiedSince.HasValue || p.ModifiedAt >= ModifiedSince.Value)
            .Where(p => (text is null || string.IsNullOrWhiteSpace(text)) || new[] { p.Name, p.Description, p.ClientReference, p.Collection }
                .Concat(p.Tags).Any(value => value.IndexOf(text!, StringComparison.OrdinalIgnoreCase) >= 0));
        var ordered = Sort switch
        {
            ProjectSort.Name => rows.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            ProjectSort.CreatedNewest => rows.OrderByDescending(p => p.CreatedAt),
            _ => rows.OrderByDescending(p => p.ModifiedAt)
        };
        return Array.AsReadOnly(ordered.ThenBy(p => p.Id).ToArray());
    }
}
