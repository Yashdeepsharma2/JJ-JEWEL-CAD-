namespace JJ.JewelCad.Domain;

/// <summary>One generated piece of metal belonging to a component. Meshes are host-independent; Rhino converts them.</summary>
public sealed record OrnamentPart(OrnamentPartKind Kind, string Label, string ComponentId, SettingMesh Mesh)
{
    public double VolumeCubicMillimeters => Mesh.VolumeCubicMillimeters();
}

/// <summary>
/// The complete generated geometry of one component, together with every diagnostic produced while building it.
/// A failed result never carries replacement geometry — the caller's last valid model is left untouched.
/// </summary>
public sealed class OrnamentGenerationResult
{
    private readonly OrnamentPart[] _parts;
    private readonly GeometryValidationIssue[] _issues;

    public OrnamentGenerationResult(
        string componentId,
        bool succeeded,
        IReadOnlyList<OrnamentPart> parts,
        IReadOnlyList<GeometryValidationIssue> issues,
        string engineVersion)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("A generation result requires a component id.", nameof(componentId));
        ComponentId = componentId;
        Succeeded = succeeded;
        _parts = parts?.ToArray() ?? Array.Empty<OrnamentPart>();
        _issues = issues?.ToArray() ?? Array.Empty<GeometryValidationIssue>();
        EngineVersion = (engineVersion is null || string.IsNullOrWhiteSpace(engineVersion)) ? "ornament/1.0.0" : engineVersion;
        if (succeeded)
        {
            foreach (var part in _parts)
            {
                if (part is null)
                    throw new DomainValidationException("A generated part cannot be null.", nameof(parts));
                if (!part.Mesh.IsClosedManifold())
                    throw new DomainValidationException(
                        $"Generated part '{part.Label}' is not a closed manifold; it cannot become a Rhino solid.", nameof(parts));
            }
        }
    }

    public string ComponentId { get; }
    public bool Succeeded { get; }
    public IReadOnlyList<OrnamentPart> Parts => Array.AsReadOnly((OrnamentPart[])_parts.Clone());
    public IReadOnlyList<GeometryValidationIssue> Issues => Array.AsReadOnly((GeometryValidationIssue[])_issues.Clone());
    public string EngineVersion { get; }

    public bool IsValid
    {
        get
        {
            foreach (var issue in _issues)
                if (issue.Severity == GeometryValidationSeverity.Error) return false;
            return Succeeded;
        }
    }

    public double MetalVolumeCubicMillimeters
    {
        get
        {
            double total = 0d;
            foreach (var part in _parts) total += part.VolumeCubicMillimeters;
            return total;
        }
    }

    public int TriangleCount
    {
        get
        {
            var total = 0;
            foreach (var part in _parts) total += part.Mesh.TriangleCount;
            return total;
        }
    }

    /// <summary>Parts of one kind, e.g. every chain link, so the host can instance them.</summary>
    public IReadOnlyList<OrnamentPart> OfKind(OrnamentPartKind kind) =>
        Array.AsReadOnly(_parts.Where(p => p.Kind == kind).ToArray());

    public string Summary =>
        Succeeded
            ? $"{_parts.Length} part(s), {MetalVolumeCubicMillimeters:0.000} mm3 metal, {TriangleCount} triangles"
            : $"Generation failed: {(_issues.Length > 0 ? _issues[0].Code : "ornament.unknown")}";

    public static OrnamentGenerationResult Failure(string componentId, string code, string message) =>
        new(componentId, false, Array.Empty<OrnamentPart>(),
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) },
            "ornament/1.0.0");
}

/// <summary>Builds the geometry for one configuration. Implementations are pure: no document, no I/O.</summary>
public interface IOrnamentGenerator
{
    public OrnamentCategory Category { get; }

    /// <summary>Optional narrower dispatch key (the style enum) so one family can hold many generators.</summary>
    public string VariantKey { get; }

    public OrnamentGenerationResult Generate(OrnamentComponent component);
}

/// <summary>Dispatches to generators, keeps the last valid result per component, and exposes regeneration.</summary>
public interface IOrnamentEngine
{
    public IReadOnlyList<IOrnamentGenerator> Generators { get; }

    /// <summary>Generates one component. On failure the previous valid geometry is returned via the outcome.</summary>
    public OrnamentRegenerationOutcome Generate(OrnamentComponent component);

    /// <summary>True when the component has a usable last-valid model that regeneration would preserve.</summary>
    public bool HasValidModel(string componentId);

    public OrnamentGenerationResult? LastValid(string componentId);

    public IReadOnlyList<OrnamentGenerationResult> LastValidAll();
}

/// <summary>
/// Result of a generate/regenerate call. <see cref="PreviousModelPreserved"/> is true only when the new attempt failed
/// and a previously valid model still stands, which is the guarantee the brief calls "failed regeneration must not
/// destroy valid geometry".
/// </summary>
public sealed record OrnamentRegenerationOutcome(
    bool Succeeded,
    OrnamentComponent Component,
    OrnamentGenerationResult Result,
    bool PreviousModelPreserved,
    OrnamentComponent LastValidComponent,
    string? FailureCode)
{
    public IReadOnlyList<GeometryValidationIssue> Issues => Result.Issues;

    public static OrnamentRegenerationOutcome Ok(OrnamentComponent component, OrnamentGenerationResult result) =>
        new(true, component, result, false, component, null);

    public static OrnamentRegenerationOutcome Failed(
        OrnamentComponent component, OrnamentGenerationResult failure, OrnamentComponent? lastValid, string code) =>
        new(false, component, failure, lastValid is not null, lastValid ?? component, code);
}

/// <summary>
/// The repetition/symmetry engine's output: where each repeated instance goes. Instances reference the source
/// component instead of duplicating geometry, which is what keeps long chains inside the document budget.
/// </summary>
public sealed record OrnamentPlacement(
    string SourceComponentId,
    int InstanceIndex,
    double XMillimeters,
    double YMillimeters,
    double ZMillimeters,
    double RotationRadians,
    bool Mirrored);

/// <summary>One generated <em>instance</em> of a source component's parts, placed in design space.</summary>
public sealed record OrnamentInstance(
    string SourceComponentId,
    int InstanceIndex,
    bool Mirrored,
    IReadOnlyList<OrnamentPart> Parts);
