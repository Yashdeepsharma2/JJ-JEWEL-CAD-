using JJ.JewelCad.Domain.Production;

namespace JJ.JewelCad.Domain.Quality;

/// <summary>Completed, immutable inspection. In-progress edits belong in a separate draft, never overwrite a failed record.</summary>
public sealed class InspectionRecord
{
    public InspectionRecord(Guid id, ProductionJob job, InspectionChecklist checklist, string inspectorId,
        DateTimeOffset startedAt, DateTimeOffset completedAt, IEnumerable<InspectionAnswer> answers,
        InspectionRecord? reinspects = null)
    {
        if (job is null || checklist is null || answers is null) throw new ArgumentNullException(nameof(job));
        if (id == Guid.Empty || startedAt < job.CreatedAt || completedAt < startedAt ||
            checklist.Category != job.Category)
            throw new DomainValidationException("Invalid inspection identity, chronology or product checklist.");
        if (reinspects is not null && (reinspects.Id == id || reinspects.JobId != job.Id ||
            reinspects.BusinessId != job.BusinessId || reinspects.ProjectId != job.ProjectId ||
            reinspects.SnapshotId != job.Design.SnapshotId || reinspects.DocumentSha256 != job.Design.DocumentSha256 ||
            reinspects.Checklist.Scope != checklist.Scope || reinspects.CompletedAt > startedAt ||
            reinspects.Outcome != InspectionOutcome.Failed))
            throw new DomainValidationException("Reinspection must reference an earlier failed inspection of the same job, design and scope.");
        var rows = answers.Take(501).ToArray();
        if (rows.Length > 500 || rows.Any(a => a is null) || rows.GroupBy(a => a.ItemId).Any(g => g.Count() > 1))
            throw new DomainValidationException("Invalid or duplicate inspection answers.");
        foreach (var answer in rows)
        {
            var criterion = checklist.Items.FirstOrDefault(i => i.Id == answer.ItemId)
                ?? throw new DomainValidationException("Answer refers to an unknown checklist item.");
            if (answer.Result == InspectionItemResult.NotApplicable && !criterion.AllowNotApplicable)
                throw new DomainValidationException("Not applicable is not allowed for this criterion.");
        }
        if (checklist.Items.Where(i => i.Required).Any(i => !rows.Any(a => a.ItemId == i.Id)))
            throw new DomainValidationException("Required inspection answers are missing; no result can be recorded.");
        if (!rows.Any(a => a.Result != InspectionItemResult.NotApplicable))
            throw new DomainValidationException("An entirely not-applicable inspection cannot pass.");
        Id = id; JobId = job.Id; BusinessId = job.BusinessId; OrderId = job.OrderId; ProjectId = job.ProjectId;
        SnapshotId = job.Design.SnapshotId; DocumentSha256 = job.Design.DocumentSha256;
        Checklist = checklist; InspectorId = Guard.Required(inspectorId, nameof(inspectorId), 200);
        StartedAt = startedAt.ToUniversalTime(); CompletedAt = completedAt.ToUniversalTime();
        Answers = Array.AsReadOnly(rows); ReinspectsId = reinspects?.Id;
        Outcome = rows.Any(a => a.Result == InspectionItemResult.Fail) ? InspectionOutcome.Failed : InspectionOutcome.Passed;
    }
    public Guid Id { get; }
    public Guid BusinessId { get; }
    public Guid JobId { get; }
    public Guid OrderId { get; }
    public Guid ProjectId { get; }
    public Guid SnapshotId { get; }
    public string DocumentSha256 { get; }
    public InspectionChecklist Checklist { get; }
    public string InspectorId { get; }
    public DateTimeOffset StartedAt { get; }
    public DateTimeOffset CompletedAt { get; }
    public IReadOnlyList<InspectionAnswer> Answers { get; }
    public Guid? ReinspectsId { get; }
    public InspectionOutcome Outcome { get; }
    public const string ScopeNotice = "CAD checks do not establish manufactured-product quality. Physical observations do not constitute gemstone certification or invisible-defect testing.";
}
