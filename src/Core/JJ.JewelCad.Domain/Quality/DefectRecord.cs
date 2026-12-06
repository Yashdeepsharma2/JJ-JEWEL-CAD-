namespace JJ.JewelCad.Domain.Quality;

public enum DefectSeverity { Minor, Major, Critical }
public enum DefectEvidenceKind { HumanObservation, AiSuspicion }

/// <summary>Observation provenance is immutable. AI suspicions are not confirmed defects.</summary>
public sealed class DefectRecord
{
    public DefectRecord(Guid id, Guid inspectionId, QualityArea area, DefectSeverity severity,
        string location, string description, string recordedBy, DateTimeOffset recordedAt,
        DefectEvidenceKind evidenceKind, string sourceReference, double? confidence = null)
    {
        if (id == Guid.Empty || inspectionId == Guid.Empty || recordedAt == default ||
            !Enum.IsDefined(typeof(QualityArea), area) || !Enum.IsDefined(typeof(DefectSeverity), severity) ||
            !Enum.IsDefined(typeof(DefectEvidenceKind), evidenceKind) ||
            (confidence.HasValue && (!Guard.IsFiniteValue(confidence.Value) || confidence < 0 || confidence > 1)) ||
            (evidenceKind == DefectEvidenceKind.HumanObservation && confidence.HasValue))
            throw new DomainValidationException("Invalid defect provenance, severity or confidence.");
        Id = id; InspectionId = inspectionId; Area = area; Severity = severity;
        Location = Guard.Required(location, nameof(location), 1000);
        Description = Guard.Required(description, nameof(description), 4000);
        RecordedBy = Guard.Required(recordedBy, nameof(recordedBy), 200);
        RecordedAt = recordedAt.ToUniversalTime(); EvidenceKind = evidenceKind;
        SourceReference = Guard.Required(sourceReference, nameof(sourceReference), 1000); Confidence = confidence;
    }
    public Guid Id { get; }
    public Guid InspectionId { get; }
    public QualityArea Area { get; }
    public DefectSeverity Severity { get; }
    public string Location { get; }
    public string Description { get; }
    public string RecordedBy { get; }
    public DateTimeOffset RecordedAt { get; }
    public DefectEvidenceKind EvidenceKind { get; }
    public string SourceReference { get; }
    public double? Confidence { get; }
    public bool RequiresHumanConfirmation => EvidenceKind == DefectEvidenceKind.AiSuspicion;
}

/// <summary>Separate human decision, retaining the original observation/suspicion. Identity must be authorized by a service.</summary>
public sealed class DefectReview
{
    public DefectReview(Guid id, DefectRecord defect, string inspectorId, DateTimeOffset at, bool confirmed, string reason)
    {
        if (defect is null) throw new ArgumentNullException(nameof(defect));
        if (id == Guid.Empty || at < defect.RecordedAt) throw new DomainValidationException("Invalid defect review identity or timestamp.");
        Id = id; DefectId = defect.Id; InspectorId = Guard.Required(inspectorId, nameof(inspectorId), 200);
        At = at.ToUniversalTime(); Confirmed = confirmed; Reason = Guard.Required(reason, nameof(reason), 4000);
    }
    public Guid Id { get; }
    public Guid DefectId { get; }
    public string InspectorId { get; }
    public DateTimeOffset At { get; }
    public bool Confirmed { get; }
    public string Reason { get; }
}
