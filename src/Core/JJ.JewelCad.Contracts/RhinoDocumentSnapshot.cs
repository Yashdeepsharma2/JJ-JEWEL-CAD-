namespace JJ.JewelCad.Contracts;

/// <summary>Plain-value document metadata; no RhinoCommon object or file path crosses the pipe.</summary>
public sealed class RhinoDocumentSnapshot
{
    public RhinoDocumentSnapshot(
        string documentId,
        string documentName,
        string documentRevision,
        string? fileName,
        string rhinoVersion,
        string units,
        double absoluteTolerance,
        bool isModified,
        bool isActive)
    {
        DocumentId = documentId;
        DocumentName = documentName;
        DocumentRevision = documentRevision;
        FileName = fileName;
        RhinoVersion = rhinoVersion;
        Units = units;
        AbsoluteTolerance = absoluteTolerance;
        IsModified = isModified;
        IsActive = isActive;
    }

    public string DocumentId { get; }
    public string DocumentName { get; }
    public string DocumentRevision { get; }
    public string? FileName { get; }
    public string RhinoVersion { get; }
    public string Units { get; }
    public double AbsoluteTolerance { get; }
    public bool IsModified { get; }
    public bool IsActive { get; }
}
