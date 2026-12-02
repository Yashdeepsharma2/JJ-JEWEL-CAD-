namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of an actual Rhino curve object.</summary>
public interface ICurveGeometryDescriptor
{
    string GeometryId { get; }
    LengthUnit Units { get; }
    bool IsClosed { get; }
    int Degree { get; }
    Length Length { get; }
    CadBounds Bounds { get; }
}
