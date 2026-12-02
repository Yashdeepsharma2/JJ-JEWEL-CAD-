namespace JJ.JewelCad.Contracts;

public sealed class RhinoObjectQueryRequest
{
    public RhinoObjectQueryRequest(string? documentId, int offset = 0, int limit = 100, string? objectId = null)
    {
        DocumentId = documentId;
        Offset = offset;
        Limit = limit;
        ObjectId = objectId;
    }

    public string? DocumentId { get; }
    public int Offset { get; }
    public int Limit { get; }
    public string? ObjectId { get; }
}
