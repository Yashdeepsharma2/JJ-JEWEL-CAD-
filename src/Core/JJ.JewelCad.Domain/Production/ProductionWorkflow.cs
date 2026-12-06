namespace JJ.JewelCad.Domain.Production;

/// <summary>Ordered, business-selected stage list. Rework stays on the current stage; downstream work cannot skip it.</summary>
public sealed class ProductionWorkflow
{
    public ProductionWorkflow(Guid jobId, IEnumerable<ProductionStageDefinition> stages)
    {
        if (jobId == Guid.Empty) throw new DomainValidationException("Workflow requires a job identity.");
        if (stages is null) throw new ArgumentNullException(nameof(stages));
        var definitions = stages.Take(101).ToArray();
        if (definitions.Length == 0 || definitions.Length > 100 || definitions.Any(s => s is null) ||
            definitions.GroupBy(s => s.Id).Any(g => g.Count() > 1))
            throw new DomainValidationException("Provide 1–100 distinct stage definitions.");
        JobId = jobId;
        Stages = Array.AsReadOnly(definitions.Select(d => new ProductionStage(d)).ToArray());
    }
    private ProductionWorkflow(Guid jobId, IReadOnlyList<ProductionStage> stages) { JobId = jobId; Stages = stages; }
    public Guid JobId { get; }
    public IReadOnlyList<ProductionStage> Stages { get; }
    public ProductionStage? Current => Stages.FirstOrDefault(s => s.Status != ProductionStageStatus.Completed);
    public bool AllRecordedStagesCompleted => Current is null;

    public ProductionWorkflow Transition(Guid stageId, Guid eventId, ProductionStageStatus next,
        DateTimeOffset at, string actorId, string comment)
    {
        var current = Current;
        if (current is null || current.Definition.Id != stageId)
            throw new DomainValidationException("Only the current incomplete stage can transition.");
        if (Stages.SelectMany(s => s.History).Any(e => e.Id == eventId || e.At > at))
            throw new DomainValidationException("Duplicate or out-of-order workflow event.");
        var changed = current.Transition(eventId, next, at, actorId, comment);
        return new ProductionWorkflow(JobId, Array.AsReadOnly(Stages.Select(s => s.Definition.Id == stageId ? changed : s).ToArray()));
    }
}
