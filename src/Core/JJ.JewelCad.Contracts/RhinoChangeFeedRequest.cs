namespace JJ.JewelCad.Contracts;

public sealed class RhinoChangeFeedRequest
{
    public RhinoChangeFeedRequest(string? documentId, long afterSequence, int limit = 100)
    {
        DocumentId = documentId;
        AfterSequence = afterSequence;
        Limit = limit;
    }

    public string? DocumentId { get; }
    public long AfterSequence { get; }
    public int Limit { get; }
}
