namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of an actual Rhino curve object.</summary>
public interface ICurveGeometryDescriptor
{
    public string GeometryId { get; }
    public LengthUnit Units { get; }
    public bool IsClosed { get; }
    public int Degree { get; }
    public Length Length { get; }
    public CadBounds Bounds { get; }
}
