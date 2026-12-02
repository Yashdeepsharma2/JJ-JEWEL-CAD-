namespace JJ.JewelCad.Contracts;

public sealed class RhinoSelectionRequest
{
    public RhinoSelectionRequest(string? documentId, RhinoSelectionMode mode, string[]? objectIds = null)
    {
        DocumentId = documentId;
        Mode = mode;
        ObjectIds = objectIds is null ? Array.Empty<string>() : (string[])objectIds.Clone();
    }

    public string? DocumentId { get; }
    public RhinoSelectionMode Mode { get; }
    public string[] ObjectIds { get; }
}
