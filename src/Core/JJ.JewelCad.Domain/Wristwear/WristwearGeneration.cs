namespace JJ.JewelCad.Domain;

/// <summary>One generated piece of wristwear metal. Meshes are host-independent; the bridge converts them.</summary>
public sealed record WristwearPart(WristwearPartKind Kind, string Label, string ComponentId, SettingMesh Mesh)
{
    public double VolumeCubicMillimeters => Mesh.VolumeCubicMillimeters();
    public bool IsVoid => Kind == WristwearPartKind.Void;
}

/// <summary>
/// The generated geometry of one wristwear component plus its diagnostics. A hollow construction reports its
/// cavity as a <see cref="WristwearPartKind.Void"/> part, and <see cref="MetalVolumeCubicMillimeters"/> subtracts
/// it, so a hollow kada can never be mistaken for a solid one.
/// </summary>
public sealed class WristwearGenerationResult
{
    public const int MaximumParts = 1024;
    private readonly WristwearPart[] _parts;
    private readonly GeometryValidationIssue[] _issues;

    public WristwearGenerationResult(
        string componentId,
        bool succeeded,
        IReadOnlyList<WristwearPart> parts,
        IReadOnlyList<GeometryValidationIssue> issues,
        string engineVersion)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("A generation result requires a component id.", nameof(componentId));
        ComponentId = componentId;
        Succeeded = succeeded;
        _parts = (parts ?? Array.Empty<WristwearPart>()).ToArray();
        _issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        EngineVersion = (engineVersion is null || string.IsNullOrWhiteSpace(engineVersion)) ? "wristwear/1.0.0" : engineVersion;

        if (_parts.Length > MaximumParts)
            throw new DomainValidationException(
                $"A generation result holds at most {MaximumParts} parts.", nameof(parts));
        if (succeeded)
        {
            foreach (var part in _parts)
            {
                if (part is null)
                    throw new DomainValidationException("A generated part cannot be null.", nameof(parts));
                if (!part.Mesh.IsClosedManifold())
                    throw new DomainValidationException(
                        $"Generated part '{part.Label}' is not a closed manifold; it cannot become a Rhino solid.",
                        nameof(parts));
            }
            if (!_parts.Any(part => !part.IsVoid))
                throw new DomainValidationException(
                    "A successful result must contain at least one metal part.", nameof(parts));
        }
    }

    public string ComponentId { get; }
    public bool Succeeded { get; }
    public IReadOnlyList<WristwearPart> Parts => Array.AsReadOnly((WristwearPart[])_parts.Clone());
    public IReadOnlyList<GeometryValidationIssue> Issues =>
        Array.AsReadOnly((GeometryValidationIssue[])_issues.Clone());
    public string EngineVersion { get; }

    public bool IsValid
    {
        get
        {
            if (!Succeeded) return false;
            foreach (var issue in _issues)
                if (issue.Severity == GeometryValidationSeverity.Error) return false;
            return true;
        }
    }

    /// <summary>Metal only: cavities are subtracted, never added.</summary>
    public double MetalVolumeCubicMillimeters
    {
        get
        {
            var volume = 0d;
            foreach (var part in _parts)
                volume += part.IsVoid ? -part.VolumeCubicMillimeters : part.VolumeCubicMillimeters;
            return volume;
        }
    }

    public double VoidVolumeCubicMillimeters
    {
        get
        {
            var volume = 0d;
            foreach (var part in _parts)
                if (part.IsVoid) volume += part.VolumeCubicMillimeters;
            return volume;
        }
    }

    public int TriangleCount
    {
        get
        {
            var count = 0;
            foreach (var part in _parts) count += part.Mesh.TriangleCount;
            return count;
        }
    }

    public IReadOnlyList<WristwearPart> OfKind(WristwearPartKind kind) =>
        Array.AsReadOnly(_parts.Where(part => part.Kind == kind).ToArray());

    public string Summary => Succeeded
        ? $"{_parts.Count(part => !part.IsVoid)} part(s), {MetalVolumeCubicMillimeters:0.000} mm3 metal" +
          (VoidVolumeCubicMillimeters > 0d ? $", {VoidVolumeCubicMillimeters:0.000} mm3 cavity" : string.Empty) +
          $", {TriangleCount} triangles"
        : $"Generation failed: {(_issues.Length > 0 ? _issues[0].Code : "wristwear.unknown")}";

    public static WristwearGenerationResult Failure(string componentId, string code, string message) =>
        new(componentId, false, Array.Empty<WristwearPart>(),
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) },
            "wristwear/1.0.0");
}

/// <summary>One placement of a repeated unit along a band.</summary>
public sealed record WristwearPlacement(
    string SourceComponentId,
    int InstanceIndex,
    double XMillimeters,
    double YMillimeters,
    double ZMillimeters,
    double RotationRadians,
    double TiltRadians,
    bool Mirrored);

/// <summary>
/// A repeated-link generation: one source mesh plus a placement table. A 600-link bracelet that materialised
/// every mesh would be 576,000 triangles; instancing keeps one source part and 600 transforms.
/// </summary>
public sealed class InstancedWristwearResult
{
    private readonly WristwearPart[] _sourceParts;
    private readonly WristwearPlacement[] _placements;
    private readonly GeometryValidationIssue[] _issues;

    public InstancedWristwearResult(
        string componentId,
        bool succeeded,
        IReadOnlyList<WristwearPart> sourceParts,
        IReadOnlyList<WristwearPlacement> placements,
        IReadOnlyList<GeometryValidationIssue> issues,
        string engineVersion)
    {
        ComponentId = componentId;
        Succeeded = succeeded;
        _sourceParts = (sourceParts ?? Array.Empty<WristwearPart>()).ToArray();
        _placements = (placements ?? Array.Empty<WristwearPlacement>()).ToArray();
        _issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        EngineVersion = engineVersion;
        if (succeeded)
        {
            foreach (var part in _sourceParts)
                if (!part.Mesh.IsClosedManifold())
                    throw new DomainValidationException(
                        $"Instance source '{part.Label}' is not a closed manifold.", nameof(sourceParts));
        }
    }

    public string ComponentId { get; }
    public bool Succeeded { get; }
    public IReadOnlyList<WristwearPart> SourceParts =>
        Array.AsReadOnly((WristwearPart[])_sourceParts.Clone());
    public IReadOnlyList<WristwearPlacement> Placements =>
        Array.AsReadOnly((WristwearPlacement[])_placements.Clone());
    public IReadOnlyList<GeometryValidationIssue> Issues =>
        Array.AsReadOnly((GeometryValidationIssue[])_issues.Clone());
    public string EngineVersion { get; }

    public int SourceTriangleCount
    {
        get
        {
            var count = 0;
            foreach (var part in _sourceParts) count += part.Mesh.TriangleCount;
            return count;
        }
    }

    public int MaterialisedTriangleCount => SourceTriangleCount * _placements.Length;

    public double InstancingSavingPercent => MaterialisedTriangleCount == 0
        ? 0d
        : (1d - (double)SourceTriangleCount / MaterialisedTriangleCount) * 100d;

    /// <summary>The single source volume, not the total; the placement table carries the rest.</summary>
    public double SourceMetalVolumeCubicMillimeters
    {
        get
        {
            var volume = 0d;
            foreach (var part in _sourceParts)
                volume += part.IsVoid ? -part.VolumeCubicMillimeters : part.VolumeCubicMillimeters;
            return volume;
        }
    }
}

/// <summary>Every wristwear generator: validate, generate, and name the styles it owns.</summary>
public interface IWristwearGenerator
{
    public WristwearCategory Category { get; }
    public string StyleName(IWristwearConfiguration configuration);
    public IReadOnlyList<string> SupportedStyles { get; }
    public WristwearGenerationResult Generate(WristwearComponent component);
}
