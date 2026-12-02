namespace JJ.JewelCad.Domain;

/// <summary>Reusable extension point for ring, pendant, earring, necklace and bracelet components.</summary>
public interface IJewelleryComponent
{
    string DesignId { get; }
    string ComponentId { get; }
    string Category { get; }
    string DisplayName { get; }
    int ParameterVersion { get; }
    ComponentRegenerationStatus RegenerationStatus { get; }
    IReadOnlyList<GeometryReference> GeometryReferences { get; }
}
