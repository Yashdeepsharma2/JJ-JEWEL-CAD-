namespace JJ.JewelCad.Domain;

public sealed class DesignPlanStep
{
    public DesignPlanStep(string stepId, GeometryOperation operation, IEnumerable<string>? dependsOn = null)
    {
        StepId = Guard.Required(stepId, nameof(stepId), 120);
        Operation = operation ?? throw new ArgumentNullException(nameof(operation));
        DependsOn = (dependsOn ?? Array.Empty<string>()).Select(x => Guard.Required(x, nameof(dependsOn), 120)).Distinct(StringComparer.Ordinal).ToArray();
        if (DependsOn.Contains(StepId, StringComparer.Ordinal))
        {
            throw new DomainValidationException("A plan step cannot depend on itself.", nameof(dependsOn));
        }
    }

    public string StepId { get; }
    public GeometryOperation Operation { get; }
    public IReadOnlyList<string> DependsOn { get; }
}

public sealed class DesignPlan
{
    private readonly List<DesignPlanStep> _steps;

    public DesignPlan(string planId, string documentId, string documentRevision, string createdBy, IEnumerable<DesignPlanStep> steps)
    {
        PlanId = Guard.Required(planId, nameof(planId), 160);
        DocumentId = Guard.Required(documentId, nameof(documentId), 200);
        DocumentRevision = Guard.Required(documentRevision, nameof(documentRevision), 120);
        CreatedBy = Guard.Required(createdBy, nameof(createdBy), 200);
        _steps = steps?.ToList() ?? throw new ArgumentNullException(nameof(steps));
        if (_steps.Count is < 1 or > 500)
        {
            throw new DomainValidationException("A design plan must contain between 1 and 500 steps.", nameof(steps));
        }

        var ids = new HashSet<string>(_steps.Select(x => x.StepId), StringComparer.Ordinal);
        if (ids.Count != _steps.Count || _steps.SelectMany(x => x.DependsOn).Any(id => !ids.Contains(id)))
        {
            throw new DomainValidationException("Plan step identifiers must be unique and dependencies must reference steps in the plan.", nameof(steps));
        }

        CreatedAt = DateTimeOffset.UtcNow;
    }

    public string PlanId { get; }
    public string DocumentId { get; }
    public string DocumentRevision { get; }
    public string CreatedBy { get; }
    public DateTimeOffset CreatedAt { get; }
    public IReadOnlyList<DesignPlanStep> Steps => _steps.AsReadOnly();
}
