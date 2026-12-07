namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of an editable mesh result.</summary>
public interface IMeshGeometryDescriptor
{
    public string GeometryId { get; }
    public LengthUnit Units { get; }
    public int VertexCount { get; }
    public int FaceCount { get; }
    public bool IsValid { get; }
    public CadBounds Bounds { get; }
}
