using System.Collections.ObjectModel;
namespace JJ.JewelCad.Domain;

/// <summary>Versioned descriptive adapter over an EXISTING allowlisted builder, never executable persisted code.</summary>
public sealed class SmartJewelleryComponent
{
    public const int CurrentSchemaVersion = 1;
    private readonly JewelleryComponentDefinition _source;
    public SmartJewelleryComponent(JewelleryComponentDefinition source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        if (source.Metadata.Unit != ComponentDimensionUnit.Millimeter) throw new DomainValidationException("This adapter requires canonical millimetre definitions; no silent unit conversion.");
        if (source.Dependencies.Count > 32 || source.Parameters.Count > 32) throw new DomainValidationException("Smart component schema budget exceeded.");
    }
    public int SchemaVersion => CurrentSchemaVersion;
    public string ComponentId => _source.Metadata.ComponentId;
    public int Version => _source.Metadata.Version;
    public string Name => _source.Metadata.Name;
    public ComponentCategory Category => _source.Metadata.Category;
    public ComponentKind ComponentType => _source.Metadata.Kind;
    public string Description => _source.Metadata.Description;
    public string GenerationDefinition => "StandardComponentLibrary/" + ComponentId;
    public bool CanMateAt(string anchor, SmartJewelleryComponent other, string otherAnchor) =>
        _source.CanMateAt(anchor, other._source, otherAnchor);
    public string Unit => "mm";
    public string? RequestedMaterial => _source.Metadata.Material;
    public string MaterialDisclaimer => "Requested material is metadata, not assigned appearance, certified alloy or density.";
    public string PreviewDisclaimer => "Generated domain mesh; real Rhino solid validation occurs before insertion. Not manufacturing certification.";
    public IReadOnlyList<string> Dependencies => _source.Dependencies;
    public IReadOnlyList<ComponentAnchor> Compatibility => _source.Anchors;
    public IReadOnlyList<ComponentDimension> Dimensions => _source.Dimensions;
    public IReadOnlyList<ParametricParameterDefinition> ParameterSchema => _source.Parameters;
    public bool SupportsNumericEditing => ParameterSchema.All(p => !p.IsDerived && (p.Kind == ParametricParameterKind.Length || p.Kind == ParametricParameterKind.Number));
    public IReadOnlyDictionary<string, double> DefaultValues => new ReadOnlyDictionary<string, double>(ParameterSchema.ToDictionary(p => p.Name, p => p.DefaultValue.Number, StringComparer.Ordinal));
    public SettingMesh Generate(IReadOnlyDictionary<string, double> values)
    {
        if (!SupportsNumericEditing) throw new DomainValidationException("This adapter does not expose nonnumeric/derived schema editing.");
        if (values is null || values.Count != ParameterSchema.Count || values.Keys.Any(k => ParameterSchema.All(p => p.Name != k)))
            throw new DomainValidationException("Every exact schema parameter must be supplied; no unknown or missing values.");
        var typed = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        foreach (var field in ParameterSchema)
        {
            if (!values.TryGetValue(field.Name, out var n) || double.IsNaN(n) || double.IsInfinity(n)) throw new DomainValidationException("Finite explicit parameters required.");
            var value = field.Kind == ParametricParameterKind.Length ? ParametricParameterValue.FromLength(Length.From(n, LengthUnit.Millimeters)) : ParametricParameterValue.FromNumber(n);
            var error = field.ValidateValue(value); if (error is not null) throw new DomainValidationException(error);
            typed.Add(field.Name, value);
        }
        var mesh = _source.IsParametric ? _source.BuildAt(typed) : _source.BuildMesh();
        if (!mesh.IsClosedManifold() || !mesh.HasNoDegenerateTriangles() || mesh.VolumeCubicMillimeters() <= 0) throw new DomainValidationException("Builder did not generate a valid positive-volume mesh.");
        return mesh;
    }
}

public sealed class SmartComponentCatalogue
{
    private readonly Dictionary<string, SmartJewelleryComponent> _index;
    public SmartComponentCatalogue(IEnumerable<SmartJewelleryComponent> components)
    {
        _index = new Dictionary<string, SmartJewelleryComponent>(StringComparer.Ordinal);
        foreach (var component in components)
        {
            if (_index.Count >= 2000 || _index.ContainsKey(component.ComponentId)) throw new DomainValidationException("Duplicate component ID or catalogue budget exceeded.");
            _index.Add(component.ComponentId, component);
        }
        foreach (var c in _index.Values) if (c.Dependencies.Any(d => !_index.ContainsKey(d))) throw new DomainValidationException("Missing component definition dependency.");
        foreach (var c in _index.Values) Visit(c.ComponentId, new HashSet<string>(StringComparer.Ordinal));
    }
    private void Visit(string id, HashSet<string> path)
    {
        if (!path.Add(id)) throw new DomainValidationException("Cyclic component dependency.");
        foreach (var dep in _index[id].Dependencies) Visit(dep, path);
        path.Remove(id);
    }
    public IReadOnlyList<SmartJewelleryComponent> Components => _index.Values.OrderBy(c => c.Category).ThenBy(c => c.Name, StringComparer.Ordinal).ToArray();
    public SmartJewelleryComponent Resolve(string id, int version) => _index.TryGetValue(id, out var c) && c.Version == version ? c : throw new DomainValidationException("Unknown exact component ID/version; no substitution.");
    public IReadOnlyList<SmartJewelleryComponent> Search(string? query, ComponentCategory? category = null) => Components.Where(c =>
        (!category.HasValue || c.Category == category) && (c.Name + " " + c.Description + " " + c.ComponentId).IndexOf(query ?? string.Empty, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
    private static readonly Lazy<SmartComponentCatalogue> StandardCache = new(() => new SmartComponentCatalogue(StandardComponentLibrary.CreateAll().Select(c => new SmartJewelleryComponent(c))));
    public static SmartComponentCatalogue Standard() => StandardCache.Value;
}

/// <summary>Only canonical exact definition references and bounded data, never delegates or code. Pose is absolute world XYZ/Z rotation.</summary>
public sealed record SmartComponentConfiguration(int SchemaVersion, Guid InstanceId, string DefinitionId, int DefinitionVersion,
    Dictionary<string, double> Values, double Xmm, double Ymm, double Zmm, double RotationDegrees, Guid[] Dependencies)
{
    public SmartJewelleryComponent Validate(SmartComponentCatalogue catalogue)
    {
        if (SchemaVersion != 1 || InstanceId == Guid.Empty || Values is null || Dependencies is null || Dependencies.Length > 32 ||
            Dependencies.Any(d => d == Guid.Empty || d == InstanceId) || Dependencies.Distinct().Count() != Dependencies.Length ||
            new[] {Xmm,Ymm,Zmm,RotationDegrees}.Any(v => double.IsNaN(v) || double.IsInfinity(v)) ||
            Math.Abs(Xmm)>1000 || Math.Abs(Ymm)>1000 || Math.Abs(Zmm)>1000 || Math.Abs(RotationDegrees)>360)
            throw new DomainValidationException("Invalid smart component identity, pose or dependency graph.");
        var definition = catalogue.Resolve(DefinitionId, DefinitionVersion);
        _ = definition.Generate(Values); // pure original engine validation, NOT Rhino/runtime evidence
        return definition;
    }
}
