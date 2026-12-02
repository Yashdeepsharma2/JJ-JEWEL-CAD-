namespace JJ.JewelCad.Domain;

/// <summary>Versioned in-document design aggregate for stable component IDs and safe regeneration.</summary>
public sealed class JewelleryDesign
{
    private readonly Dictionary<string, JewelleryDesignComponent> _components;

    public JewelleryDesign(string designId, string name, int version, DateTimeOffset createdAt, DateTimeOffset updatedAt, JewelleryDesignMetadata metadata, IEnumerable<JewelleryDesignComponent>? components = null)
    {
        DesignId = Guard.Required(designId, nameof(designId), 80);
        Name = Guard.Required(name, nameof(name), 160);
        if (version < 1) throw new DomainValidationException("Design version must be positive.", nameof(version));
        Version = version;
        CreatedAt = createdAt.ToUniversalTime();
        UpdatedAt = updatedAt.ToUniversalTime();
        Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        var items = (components ?? Array.Empty<JewelleryDesignComponent>()).ToArray();
        if (items.Length > 1000 || items.Any(component => component is null || component.DesignId != DesignId))
            throw new DomainValidationException("Design component list is invalid or excessive.", nameof(components));
        _components = items.ToDictionary(component => component.ComponentId, StringComparer.Ordinal);
        if (_components.Count != items.Length)
            throw new DomainValidationException("Component identifiers must be unique within a design.", nameof(components));
    }

    public string DesignId { get; }
    public string Name { get; }
    public int Version { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public JewelleryDesignMetadata Metadata { get; }
    public IReadOnlyList<JewelleryDesignComponent> Components => _components.Values.OrderBy(item => item.ComponentId, StringComparer.Ordinal).ToArray();

    public bool TryGetComponent(string componentId, out JewelleryDesignComponent? component) =>
        _components.TryGetValue(componentId, out component);

    public void UpsertComponent(JewelleryDesignComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (!string.Equals(component.DesignId, DesignId, StringComparison.Ordinal))
            throw new DomainValidationException("A component cannot be linked to a different design.", nameof(component));
        _components[component.ComponentId] = component;
        Touch();
    }

    public bool RemoveComponent(string componentId)
    {
        if (!_components.Remove(componentId)) return false;
        Touch();
        return true;
    }

    private void Touch()
    {
        checked { Version++; }
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
