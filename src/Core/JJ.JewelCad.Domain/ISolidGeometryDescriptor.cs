namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of a Rhino solid result.</summary>
public interface ISolidGeometryDescriptor : ISurfaceGeometryDescriptor
{
    public double VolumeCubicMillimeters { get; }
    public bool IsManifold { get; }
}
