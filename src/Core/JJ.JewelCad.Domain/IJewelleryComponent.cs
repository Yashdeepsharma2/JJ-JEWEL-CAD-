namespace JJ.JewelCad.Domain;

/// <summary>Reusable extension point for ring, pendant, earring, necklace and bracelet components.</summary>
public interface IJewelleryComponent
{
    public string DesignId { get; }
    public string ComponentId { get; }
    public string Category { get; }
    public string DisplayName { get; }
    public int ParameterVersion { get; }
    public ComponentRegenerationStatus RegenerationStatus { get; }
    public IReadOnlyList<GeometryReference> GeometryReferences { get; }
}
