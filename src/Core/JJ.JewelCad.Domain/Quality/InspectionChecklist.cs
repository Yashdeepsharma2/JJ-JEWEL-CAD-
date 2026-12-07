using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Domain.Quality;

public enum InspectionScope { CadGeometry, PhysicalProduct }
public enum InspectionItemResult { Pass, Fail, NotApplicable }
public enum InspectionOutcome { Passed, Failed }
public enum QualityArea
{
    Appearance, DesignConformity, MetalFinish, Surface, Dimensions, Weight, StonePlacement,
    Prongs, Settings, SolderJoints, HingesClasps, Engraving, Polishing, Plating, SharpEdges, Assembly, Packaging, Other
}

public sealed class InspectionChecklistItem
{
    public InspectionChecklistItem(Guid id, string title, QualityArea area, string acceptanceCriteria,
        bool required, bool allowNotApplicable = false)
    {
        if (id == Guid.Empty || !Enum.IsDefined(typeof(QualityArea), area))
            throw new DomainValidationException("Checklist identity and area are required.");
        Id = id; Title = Guard.Required(title, nameof(title), 200); Area = area;
        AcceptanceCriteria = Guard.Required(acceptanceCriteria, nameof(acceptanceCriteria), 4000);
        Required = required; AllowNotApplicable = allowNotApplicable;
    }
    public Guid Id { get; }
    public string Title { get; }
    public QualityArea Area { get; }
    public string AcceptanceCriteria { get; }
    public bool Required { get; }
    public bool AllowNotApplicable { get; }
}

/// <summary>Immutable versioned criteria. Scope prevents a CAD-only checklist being passed off as physical inspection.</summary>
public sealed class InspectionChecklist
{
    public InspectionChecklist(Guid id, int version, string name, JewelleryCategory category,
        InspectionScope scope, IEnumerable<InspectionChecklistItem> items)
    {
        if (id == Guid.Empty || version < 1 || !Enum.IsDefined(typeof(JewelleryCategory), category) ||
            !Enum.IsDefined(typeof(InspectionScope), scope))
            throw new DomainValidationException("Invalid checklist identity, version or scope.");
        if (items is null) throw new ArgumentNullException(nameof(items));
        var rows = items.Take(501).ToArray();
        if (rows.Length == 0 || rows.Length > 500 || rows.Any(i => i is null) ||
            rows.GroupBy(i => i.Id).Any(g => g.Count() > 1) || !rows.Any(i => i.Required))
            throw new DomainValidationException("Provide 1–500 distinct criteria with at least one required item.");
        Id = id; Version = version; Name = Guard.Required(name, nameof(name), 200);
        Category = category; Scope = scope; Items = Array.AsReadOnly(rows);
    }
    public Guid Id { get; }
    public int Version { get; }
    public string Name { get; }
    public JewelleryCategory Category { get; }
    public InspectionScope Scope { get; }
    public IReadOnlyList<InspectionChecklistItem> Items { get; }
}

/// <summary>Human-recorded answer. Source is a measurement/observation reference, not generated evidence.</summary>
public sealed class InspectionAnswer
{
    public InspectionAnswer(Guid itemId, InspectionItemResult result, string source, string? comment = null)
    {
        if (itemId == Guid.Empty || !Enum.IsDefined(typeof(InspectionItemResult), result))
            throw new DomainValidationException("Invalid inspection answer.");
        ItemId = itemId; Result = result; Source = Guard.Required(source, nameof(source), 1000);
        Comment = (comment is null || string.IsNullOrWhiteSpace(comment)) ? string.Empty : Guard.Required(comment, nameof(comment), 4000);
        if (result != InspectionItemResult.Pass && Comment.Length == 0)
            throw new DomainValidationException("Failure or not-applicable decisions require a reason.");
    }
    public Guid ItemId { get; }
    public InspectionItemResult Result { get; }
    public string Source { get; }
    public string Comment { get; }
}
