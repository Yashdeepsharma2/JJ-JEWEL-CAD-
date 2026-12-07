namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of a Rhino surface result.</summary>
public interface ISurfaceGeometryDescriptor
{
    public string GeometryId { get; }
    public LengthUnit Units { get; }
    public bool IsValid { get; }
    public bool IsClosed { get; }
    public CadBounds Bounds { get; }
}
