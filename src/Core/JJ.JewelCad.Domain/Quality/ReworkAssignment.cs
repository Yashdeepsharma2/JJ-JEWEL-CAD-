namespace JJ.JewelCad.Domain.Quality;

public sealed class ReworkAssignment
{
    public ReworkAssignment(Guid id, InspectionRecord failedInspection, Guid departmentId, Guid workerId,
        string assignedBy, DateTimeOffset assignedAt, DateTimeOffset dueAt, string instructions)
    {
        if (failedInspection is null) throw new ArgumentNullException(nameof(failedInspection));
        if (id == Guid.Empty || departmentId == Guid.Empty || workerId == Guid.Empty ||
            failedInspection.Outcome != InspectionOutcome.Failed || assignedAt < failedInspection.CompletedAt || dueAt < assignedAt)
            throw new DomainValidationException("Rework requires a failed inspection, assigned resource and valid deadline.");
        Id = id; InspectionId = failedInspection.Id; JobId = failedInspection.JobId;
        BusinessId = failedInspection.BusinessId; DepartmentId = departmentId; WorkerId = workerId;
        AssignedBy = Guard.Required(assignedBy, nameof(assignedBy), 200);
        AssignedAt = assignedAt.ToUniversalTime(); DueAt = dueAt.ToUniversalTime();
        Instructions = Guard.Required(instructions, nameof(instructions), 8000);
    }
    public Guid Id { get; }
    public Guid InspectionId { get; }
    public Guid JobId { get; }
    public Guid BusinessId { get; }
    public Guid DepartmentId { get; }
    public Guid WorkerId { get; }
    public string AssignedBy { get; }
    public DateTimeOffset AssignedAt { get; }
    public DateTimeOffset DueAt { get; }
    public string Instructions { get; }
}

/// <summary>Approval evidence shape only. Not authority to dispatch: repository must verify latest inspection, open defects and supervisor permission.</summary>
public sealed class FinalInspectionApproval
{
    public FinalInspectionApproval(Guid id, InspectionRecord passedInspection, string supervisorId,
        DateTimeOffset at, string evidenceReference)
    {
        if (passedInspection is null) throw new ArgumentNullException(nameof(passedInspection));
        supervisorId = Guard.Required(supervisorId, nameof(supervisorId), 200);
        if (id == Guid.Empty || passedInspection.Outcome != InspectionOutcome.Passed ||
            passedInspection.Checklist.Scope != InspectionScope.PhysicalProduct || at < passedInspection.CompletedAt ||
            string.Equals(supervisorId, passedInspection.InspectorId, StringComparison.Ordinal))
            throw new DomainValidationException("Final approval requires a passed physical inspection and a separate supervisor.");
        Id = id; InspectionId = passedInspection.Id; SupervisorId = supervisorId;
        At = at.ToUniversalTime(); EvidenceReference = Guard.Required(evidenceReference, nameof(evidenceReference), 1000);
    }
    public Guid Id { get; }
    public Guid InspectionId { get; }
    public string SupervisorId { get; }
    public DateTimeOffset At { get; }
    public string EvidenceReference { get; }
}
