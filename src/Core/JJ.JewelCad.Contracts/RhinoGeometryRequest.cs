namespace JJ.JewelCad.Contracts;

/// <summary>Typed, bounded geometry mutation arguments. RhinoCommon types never cross IPC.</summary>
public sealed class RhinoGeometryRequest
{
    public RhinoGeometryRequest(
        string? documentId,
        string? approvalId,
        RhinoGeometryKind geometryKind,
        double x,
        double y,
        double z,
        double radius = 0,
        double endX = 0,
        double endY = 0,
        double endZ = 0)
    {
        DocumentId = documentId;
        ApprovalId = approvalId;
        GeometryKind = geometryKind;
        X = x;
        Y = y;
        Z = z;
        Radius = radius;
        EndX = endX;
        EndY = endY;
        EndZ = endZ;
    }

    public string? DocumentId { get; }
    public string? ApprovalId { get; }
    public RhinoGeometryKind GeometryKind { get; }
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double Radius { get; }
    public double EndX { get; }
    public double EndY { get; }
    public double EndZ { get; }
}
