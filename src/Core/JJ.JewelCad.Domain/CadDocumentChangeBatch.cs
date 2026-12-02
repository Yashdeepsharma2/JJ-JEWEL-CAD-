namespace JJ.JewelCad.Domain;

public sealed class CadDocumentChangeBatch
{
    public CadDocumentChangeBatch(IEnumerable<CadDocumentChange> changes, long cursor, bool historyTruncated, bool hasMore)
    {
        Changes = (changes ?? throw new ArgumentNullException(nameof(changes))).Take(200).ToArray();
        if (cursor < 0) throw new DomainValidationException("Change cursor cannot be negative.", nameof(cursor));
        Cursor = cursor;
        HistoryTruncated = historyTruncated;
        HasMore = hasMore;
    }

    public IReadOnlyList<CadDocumentChange> Changes { get; }
    public long Cursor { get; }
    public bool HistoryTruncated { get; }
    public bool HasMore { get; }
}
