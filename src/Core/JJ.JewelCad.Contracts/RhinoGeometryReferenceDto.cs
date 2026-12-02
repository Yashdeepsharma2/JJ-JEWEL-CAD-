namespace JJ.JewelCad.Contracts;

public sealed class RhinoGeometryReferenceDto
{
    public RhinoGeometryReferenceDto(string objectId, string geometryKind, RhinoLengthUnit unit, string layerPath)
    {
        ObjectId = objectId;
        GeometryKind = geometryKind;
        Unit = unit;
        LayerPath = layerPath;
    }

    public string ObjectId { get; }
    public string GeometryKind { get; }
    public RhinoLengthUnit Unit { get; }
    public string LayerPath { get; }

    public string? Validate()
    {
        if (!Guid.TryParse(ObjectId, out _) ||
            GeometryKind is not ("Curve" or "Surface" or "Solid" or "Mesh") ||
            !Enum.IsDefined(typeof(RhinoLengthUnit), Unit) ||
            LayerPath is null || LayerPath.Length > 256 || LayerPath.Any(char.IsControl))
            return "Geometry reference contains an unsupported identifier, kind, unit, or layer path.";
        return null;
    }
}
