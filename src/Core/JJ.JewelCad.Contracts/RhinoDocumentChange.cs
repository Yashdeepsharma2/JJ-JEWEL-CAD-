namespace JJ.JewelCad.Contracts;

public sealed class RhinoDocumentChange
{
    public RhinoDocumentChange(long sequence, string documentId, string documentRevision, string kind, string[]? objectIds, DateTimeOffset occurredAt)
    {
        Sequence = sequence;
        DocumentId = documentId;
        DocumentRevision = documentRevision;
        Kind = kind;
        ObjectIds = objectIds is null ? Array.Empty<string>() : (string[])objectIds.Clone();
        OccurredAt = occurredAt.ToUniversalTime();
    }

    public long Sequence { get; }
    public string DocumentId { get; }
    public string DocumentRevision { get; }
    public string Kind { get; }
    public string[] ObjectIds { get; }
    public DateTimeOffset OccurredAt { get; }
}
