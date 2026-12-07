using System.Collections.ObjectModel;

namespace JJ.JewelCad.Domain;

/// <summary>Serializable parameter state; derived values are recomputed and checked during restore.</summary>
public sealed class ParametricModelSnapshot
{
    public ParametricModelSnapshot(string designId, string componentId, int schemaVersion, int revision, DateTimeOffset updatedAt, IDictionary<string, ParametricParameterValue> values)
    {
        DesignId = Guard.Required(designId, nameof(designId), 80);
        ComponentId = Guard.Required(componentId, nameof(componentId), 80);
        if (schemaVersion < 1) throw new DomainValidationException("Parameter schema version must be positive.", nameof(schemaVersion));
        if (revision < 0) throw new DomainValidationException("Parameter revision cannot be negative.", nameof(revision));
        SchemaVersion = schemaVersion;
        Revision = revision;
        UpdatedAt = updatedAt.ToUniversalTime();
        var state = new Dictionary<string, ParametricParameterValue>(values ?? throw new ArgumentNullException(nameof(values)), StringComparer.Ordinal);
        if (state.Count > 256 || state.Any(pair => (pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || pair.Value is null))
            throw new DomainValidationException("Parameter snapshot contains invalid or excessive values.", nameof(values));
        Values = new ReadOnlyDictionary<string, ParametricParameterValue>(state);
    }

    public string DesignId { get; }
    public string ComponentId { get; }
    public int SchemaVersion { get; }
    public int Revision { get; }
    public DateTimeOffset UpdatedAt { get; }
    public IReadOnlyDictionary<string, ParametricParameterValue> Values { get; }
}
