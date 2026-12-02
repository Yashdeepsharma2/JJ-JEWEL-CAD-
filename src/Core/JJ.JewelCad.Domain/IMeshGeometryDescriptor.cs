namespace JJ.JewelCad.Domain;

/// <summary>Framework-neutral description of an editable mesh result.</summary>
public interface IMeshGeometryDescriptor
{
    string GeometryId { get; }
    LengthUnit Units { get; }
    int VertexCount { get; }
    int FaceCount { get; }
    bool IsValid { get; }
    CadBounds Bounds { get; }
}
