namespace JJ.JewelCad.Contracts;

/// <summary>A document lookup. A null ID means the currently active document where allowed.</summary>
public sealed class RhinoDocumentRequest
{
    public RhinoDocumentRequest(string? documentId = null) => DocumentId = documentId;

    public string? DocumentId { get; }
}
