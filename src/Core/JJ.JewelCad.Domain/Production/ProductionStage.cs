namespace JJ.JewelCad.Domain.Production;

public enum ProductionStageStatus { Pending, InProgress, AwaitingApproval, Completed, Rejected, Rework }

/// <summary>User-configured stage. No universal seventeen-stage process is assumed.</summary>
public sealed class ProductionStageDefinition
{
    public ProductionStageDefinition(Guid id, string name, string instructions, bool requiresApproval)
    {
        if (id == Guid.Empty) throw new DomainValidationException("Stage identity is required.");
        Id = id; Name = Guard.Required(name, nameof(name), 120);
        Instructions = Guard.Required(instructions, nameof(instructions), 4000); RequiresApproval = requiresApproval;
    }
    public Guid Id { get; }
    public string Name { get; }
    public string Instructions { get; }
    public bool RequiresApproval { get; }
}

public sealed record ProductionStageEvent(Guid Id, ProductionStageStatus From, ProductionStageStatus To,
    DateTimeOffset At, string ActorId, string Comment);

/// <summary>Immutable stage state. Caller must authorize actors and serialize concurrent changes in persistent storage.</summary>
public sealed class ProductionStage
{
    public ProductionStage(ProductionStageDefinition definition)
        : this(definition ?? throw new ArgumentNullException(nameof(definition)), ProductionStageStatus.Pending,
            Array.Empty<ProductionStageEvent>()) { }

    private ProductionStage(ProductionStageDefinition definition, ProductionStageStatus status,
        IReadOnlyList<ProductionStageEvent> history)
    { Definition = definition; Status = status; History = history; }
    public ProductionStageDefinition Definition { get; }
    public ProductionStageStatus Status { get; }
    public IReadOnlyList<ProductionStageEvent> History { get; }

    public ProductionStage Transition(Guid eventId, ProductionStageStatus next, DateTimeOffset at,
        string actorId, string comment)
    {
        actorId = Guard.Required(actorId, nameof(actorId), 200);
        comment = Guard.Required(comment, nameof(comment), 2000);
        if (eventId == Guid.Empty || at == default || History.Any(e => e.Id == eventId) ||
            (History.Count > 0 && at < History[History.Count - 1].At))
            throw new DomainValidationException("Stage events require unique identities and chronological timestamps.");
        if (History.Count >= 10000) throw new DomainValidationException("Stage history limit reached; archive through an audited service.");
        var allowed = Status switch
        {
            ProductionStageStatus.Pending => next == ProductionStageStatus.InProgress,
            ProductionStageStatus.InProgress => next == ProductionStageStatus.Rejected ||
                next == (Definition.RequiresApproval ? ProductionStageStatus.AwaitingApproval : ProductionStageStatus.Completed),
            ProductionStageStatus.AwaitingApproval => next == ProductionStageStatus.Completed || next == ProductionStageStatus.Rejected,
            ProductionStageStatus.Rejected => next == ProductionStageStatus.Rework,
            ProductionStageStatus.Rework => next == ProductionStageStatus.InProgress,
            _ => false
        };
        if (!allowed) throw new DomainValidationException("Stage transition is not permitted.");
        // A required approval cannot be the same actor who submitted the work for inspection.
        if (Status == ProductionStageStatus.AwaitingApproval && next == ProductionStageStatus.Completed &&
            string.Equals(History[History.Count - 1].ActorId, actorId, StringComparison.Ordinal))
            throw new DomainValidationException("A different authorized reviewer must approve this stage.");
        var entry = new ProductionStageEvent(eventId, Status, next, at.ToUniversalTime(), actorId, comment);
        return new ProductionStage(Definition, next, Array.AsReadOnly(History.Concat(new[] { entry }).ToArray()));
    }
}
