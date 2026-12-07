namespace JJ.JewelCad.Domain;

public sealed class CadObjectSummary
{
    public CadObjectSummary(string objectId, string objectType, string? name, string? layerName, bool isSelected, CadBounds? bounds)
    {
        ObjectId = Guard.Required(objectId, nameof(objectId), 80);
        ObjectType = Guard.Required(objectType, nameof(objectType), 80);
        Name = (name is null || string.IsNullOrWhiteSpace(name)) ? null : Guard.Required(name, nameof(name), 240);
        LayerName = (layerName is null || string.IsNullOrWhiteSpace(layerName)) ? null : Guard.Required(layerName, nameof(layerName), 240);
        IsSelected = isSelected;
        Bounds = bounds;
    }

    public string ObjectId { get; }
    public string ObjectType { get; }
    public string? Name { get; }
    public string? LayerName { get; }
    public bool IsSelected { get; }
    public CadBounds? Bounds { get; }
}
