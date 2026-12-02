namespace JJ.JewelCad.Contracts;

public sealed class RhinoChangeFeed
{
    public RhinoChangeFeed(RhinoDocumentChange[]? changes, long cursor, bool historyTruncated, bool hasMore)
    {
        Changes = changes is null ? Array.Empty<RhinoDocumentChange>() : (RhinoDocumentChange[])changes.Clone();
        Cursor = cursor;
        HistoryTruncated = historyTruncated;
        HasMore = hasMore;
    }

    public RhinoDocumentChange[] Changes { get; }
    public long Cursor { get; }
    public bool HistoryTruncated { get; }
    public bool HasMore { get; }
}
