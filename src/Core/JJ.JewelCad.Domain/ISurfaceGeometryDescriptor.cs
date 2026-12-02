namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of a Rhino surface result.</summary>
public interface ISurfaceGeometryDescriptor
{
    string GeometryId { get; }
    LengthUnit Units { get; }
    bool IsValid { get; }
    bool IsClosed { get; }
    CadBounds Bounds { get; }
}
