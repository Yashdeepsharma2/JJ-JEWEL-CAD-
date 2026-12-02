namespace JJ.JewelCad.Contracts;

/// <summary>Bounded metadata for one real Rhino object; geometry bytes never cross IPC.</summary>
public sealed class RhinoObjectSummary
{
    public RhinoObjectSummary(string objectId, string objectType, string? name, string? layerName, bool isSelected, RhinoBoundingBox? bounds)
    {
        ObjectId = objectId;
        ObjectType = objectType;
        Name = name;
        LayerName = layerName;
        IsSelected = isSelected;
        Bounds = bounds;
    }

    public string ObjectId { get; }
    public string ObjectType { get; }
    public string? Name { get; }
    public string? LayerName { get; }
    public bool IsSelected { get; }
    public RhinoBoundingBox? Bounds { get; }
}
