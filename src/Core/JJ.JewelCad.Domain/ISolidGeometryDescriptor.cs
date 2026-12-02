namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of a Rhino solid result.</summary>
public interface ISolidGeometryDescriptor : ISurfaceGeometryDescriptor
{
    double VolumeCubicMillimeters { get; }
    bool IsManifold { get; }
}
