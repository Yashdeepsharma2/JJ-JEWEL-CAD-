namespace JJ.JewelCad.Domain;

public sealed class CadDocumentChange
{
    public CadDocumentChange(long sequence, string documentId, string revision, string kind, IEnumerable<string> objectIds, DateTimeOffset occurredAt)
    {
        if (sequence < 1) throw new DomainValidationException("Change sequence must be positive.", nameof(sequence));
        Sequence = sequence;
        DocumentId = Guard.Required(documentId, nameof(documentId), 200);
        Revision = Guard.Required(revision, nameof(revision), 120);
        Kind = Guard.Required(kind, nameof(kind), 80);
        ObjectIds = (objectIds ?? throw new ArgumentNullException(nameof(objectIds))).Select(id => Guard.Required(id, nameof(objectIds), 80)).Take(64).ToArray();
        OccurredAt = occurredAt.ToUniversalTime();
    }

    public long Sequence { get; }
    public string DocumentId { get; }
    public string Revision { get; }
    public string Kind { get; }
    public IReadOnlyList<string> ObjectIds { get; }
    public DateTimeOffset OccurredAt { get; }
}
