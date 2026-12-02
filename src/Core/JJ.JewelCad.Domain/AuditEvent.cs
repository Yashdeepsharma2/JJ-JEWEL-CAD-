namespace JJ.JewelCad.Domain;

public sealed class AuditEvent
{
    public AuditEvent(string eventId, string actorId, string action, string resourceType, string resourceId, string correlationId, DateTimeOffset occurredAt)
    {
        EventId = Guard.Required(eventId, nameof(eventId), 160);
        ActorId = Guard.Required(actorId, nameof(actorId), 200);
        Action = Guard.Required(action, nameof(action), 120);
        ResourceType = Guard.Required(resourceType, nameof(resourceType), 120);
        ResourceId = Guard.Required(resourceId, nameof(resourceId), 200);
        CorrelationId = Guard.Required(correlationId, nameof(correlationId), 160);
        OccurredAt = occurredAt.ToUniversalTime();
    }

    public string EventId { get; }
    public string ActorId { get; }
    public string Action { get; }
    public string ResourceType { get; }
    public string ResourceId { get; }
    public string CorrelationId { get; }
    public DateTimeOffset OccurredAt { get; }
}
