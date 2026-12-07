using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace JJ.JewelCad.Domain;

/// <summary>Immutable component state whose persisted parameters can regenerate linked Rhino objects.</summary>
public sealed class JewelleryDesignComponent : IParametricComponent
{
    private readonly IReadOnlyDictionary<string, ParametricParameterValue> _parameterValues;
    private readonly GeometryReference[] _geometryReferences;

    public JewelleryDesignComponent(
        string designId,
        string componentId,
        string category,
        string displayName,
        int parameterVersion,
        ComponentRegenerationStatus regenerationStatus,
        IDictionary<string, ParametricParameterValue> parameterValues,
        IEnumerable<GeometryReference>? geometryReferences = null,
        string? parameterFingerprint = null)
    {
        DesignId = Guard.Required(designId, nameof(designId), 80);
        ComponentId = Guard.Required(componentId, nameof(componentId), 80);
        Category = Guard.Required(category, nameof(category), 80);
        DisplayName = Guard.Required(displayName, nameof(displayName), 160);
        if (parameterVersion < 1) throw new DomainValidationException("Parameter version must be positive.", nameof(parameterVersion));
        ParameterVersion = parameterVersion;
        if (!Enum.IsDefined(typeof(ComponentRegenerationStatus), regenerationStatus))
            throw new DomainValidationException("Component regeneration state is unsupported.", nameof(regenerationStatus));
        RegenerationStatus = regenerationStatus;

        var values = (parameterValues ?? throw new ArgumentNullException(nameof(parameterValues))).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (values.Count > 256 || values.Any(pair => (pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || pair.Value is null))
            throw new DomainValidationException("Component parameter state is invalid or excessive.", nameof(parameterValues));
        _parameterValues = new ReadOnlyDictionary<string, ParametricParameterValue>(values);
        _geometryReferences = (geometryReferences ?? Array.Empty<GeometryReference>()).ToArray();
        if (_geometryReferences.Length > 256 || _geometryReferences.Any(reference => reference is null || reference.ComponentId != ComponentId))
            throw new DomainValidationException("Component geometry references are invalid or excessive.", nameof(geometryReferences));
        ParameterFingerprint = (parameterFingerprint is null || string.IsNullOrWhiteSpace(parameterFingerprint))
            ? ComputeFingerprint(values)
            : Guard.Required(parameterFingerprint, nameof(parameterFingerprint), 64);
    }

    public string DesignId { get; }
    public string ComponentId { get; }
    public string Category { get; }
    public string DisplayName { get; }
    public int ParameterVersion { get; }
    public ComponentRegenerationStatus RegenerationStatus { get; }
    public IReadOnlyList<GeometryReference> GeometryReferences => Array.AsReadOnly((GeometryReference[])_geometryReferences.Clone());
    public IReadOnlyDictionary<string, ParametricParameterValue> ParameterValues => _parameterValues;
    public string ParameterFingerprint { get; }

    public JewelleryDesignComponent WithStatus(ComponentRegenerationStatus status) =>
        new(DesignId, ComponentId, Category, DisplayName, ParameterVersion, status,
            _parameterValues.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal), _geometryReferences, ParameterFingerprint);

    public JewelleryDesignComponent WithGeometryReferences(IEnumerable<GeometryReference> references, ComponentRegenerationStatus status = ComponentRegenerationStatus.Current) =>
        new(DesignId, ComponentId, Category, DisplayName, ParameterVersion, status,
            _parameterValues.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal), references, ParameterFingerprint);

    public JewelleryDesignComponent WithParameters(IDictionary<string, ParametricParameterValue> parameters, int version) =>
        new(DesignId, ComponentId, Category, DisplayName, version, ComponentRegenerationStatus.Dirty,
            parameters, _geometryReferences);

    private static string ComputeFingerprint(IReadOnlyDictionary<string, ParametricParameterValue> values)
    {
        var canonical = new StringBuilder();
        foreach (var pair in values.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            canonical.Append(pair.Key).Append('|').Append((int)pair.Value.Kind).Append('|');
            switch (pair.Value.Kind)
            {
                case ParametricParameterKind.Number:
                case ParametricParameterKind.Length:
                    canonical.Append(pair.Value.Number.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case ParametricParameterKind.Boolean:
                    canonical.Append(pair.Value.Boolean ? '1' : '0');
                    break;
                default:
                    canonical.Append(pair.Value.Text);
                    break;
            }
            canonical.Append('\n');
        }
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString()));
        try { return BitConverter.ToString(bytes).Replace("-", string.Empty).ToLowerInvariant(); }
        finally { Array.Clear(bytes, 0, bytes.Length); }
    }
}
