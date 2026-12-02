namespace JJ.JewelCad.Domain;

public sealed class GeometryValidationResult
{
    private readonly GeometryValidationIssue[] _issues;

    public GeometryValidationResult(IEnumerable<GeometryValidationIssue>? issues = null)
    {
        _issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        if (_issues.Length > 512 || _issues.Any(issue => issue is null))
            throw new DomainValidationException("Geometry validation issue list is invalid or excessive.", nameof(issues));
    }

    public IReadOnlyList<GeometryValidationIssue> Issues => Array.AsReadOnly((GeometryValidationIssue[])_issues.Clone());
    public bool IsValid => _issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);
    public IReadOnlyList<GeometryValidationIssue> Errors => _issues.Where(issue => issue.Severity == GeometryValidationSeverity.Error).ToArray();
    public IReadOnlyList<GeometryValidationIssue> Warnings => _issues.Where(issue => issue.Severity == GeometryValidationSeverity.Warning).ToArray();
    public static GeometryValidationResult Valid { get; } = new();
}
