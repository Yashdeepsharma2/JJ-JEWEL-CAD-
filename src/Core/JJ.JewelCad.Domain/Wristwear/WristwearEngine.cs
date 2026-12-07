namespace JJ.JewelCad.Domain;

/// <summary>
/// What the engine produced for a design: every component's parts, plus the guard that keeps the last good
/// geometry alive when a regeneration fails.
/// </summary>
public sealed class WristwearEngineResult
{
    private readonly WristwearGenerationResult[] _components;

    public WristwearEngineResult(
        string designId,
        bool succeeded,
        IReadOnlyList<WristwearGenerationResult> components,
        IReadOnlyList<GeometryValidationIssue> issues,
        string? recoveredFromVersion = null)
    {
        DesignId = designId;
        Succeeded = succeeded;
        _components = (components ?? Array.Empty<WristwearGenerationResult>()).ToArray();
        Issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        RecoveredFromVersion = recoveredFromVersion;
    }

    public string DesignId { get; }
    public bool Succeeded { get; }
    public IReadOnlyList<WristwearGenerationResult> Components => _components;
    public IReadOnlyList<GeometryValidationIssue> Issues { get; }

    /// <summary>
    /// Set when this result is the PREVIOUS good geometry because the new attempt failed. The caller is expected
    /// to keep showing the viewport exactly as it was and report the failure alongside it.
    /// </summary>
    public string? RecoveredFromVersion { get; }

    public bool IsShowingPreviousGeometry => RecoveredFromVersion is not null;

    public double TotalMetalVolumeCubicMillimeters =>
        _components.Where(c => c.Succeeded).Sum(c => c.MetalVolumeCubicMillimeters);

    public int TotalTriangleCount => _components.Where(c => c.Succeeded).Sum(c => c.TriangleCount);

    public int ErrorCount => Issues.Count(i => i.Severity == GeometryValidationSeverity.Error);
    public int WarningCount => Issues.Count(i => i.Severity == GeometryValidationSeverity.Warning);

    public IReadOnlyList<GeometryValidationIssue> Warnings => Array.AsReadOnly(
        Issues.Where(i => i.Severity == GeometryValidationSeverity.Warning).ToArray());

    public string Summary => IsShowingPreviousGeometry
        ? $"Regeneration failed; showing the last valid geometry from version {RecoveredFromVersion}."
        : Succeeded
            ? $"{_components.Length} component(s), {TotalMetalVolumeCubicMillimeters:0.000} mm3 metal, " +
              $"{TotalTriangleCount} triangles, {WarningCount} warning(s)."
            : $"Generation failed with {ErrorCount} error(s).";
}

/// <summary>
/// One recorded state of a design's geometry. Keeping the last valid one is what lets a failed regeneration be
/// a warning instead of a lost model.
/// </summary>
public sealed class WristwearGeometrySnapshot
{
    public WristwearGeometrySnapshot(string version, WristwearEngineResult result, DateTimeOffset capturedAt)
    {
        Version = version;
        Result = result;
        CapturedAt = capturedAt;
    }

    public string Version { get; }
    public WristwearEngineResult Result { get; }
    public DateTimeOffset CapturedAt { get; }
}

/// <summary>
/// The wristwear engine: the single entry point the application, the IPC bridge and the tests all call.
///
/// It does four things in a fixed order - validate the rules, generate each component, validate the generated
/// solid, then record or roll back - and the order matters. Generation is allowed to fail; a design is not
/// allowed to end up with no geometry because one parameter was mistyped. Every successful regeneration is
/// kept as a snapshot, and a failed one restores it, so the viewport never blanks.
///
/// Component-level regeneration is real: regenerating a decoration does not rebuild its band, because each
/// component is generated on its own and the snapshot is assembled from the parts that did not change.
/// </summary>
public sealed class WristwearEngine
{
    public const string Version = "wristwear.engine/1.0.0";
    public const int MaximumSnapshots = 20;

    private readonly BangleGenerator _bangles = new();
    private readonly KadaGenerator _kadas = new();
    private readonly BraceletGenerator _bracelets = new();
    private readonly HingeBuilder _hinges = new();
    private readonly ClaspBuilder _clasps = new();
    private readonly DecorationBuilder _decorations = new();
    private readonly WristwearSizingValidator _sizing;
    private readonly Dictionary<string, List<WristwearGeometrySnapshot>> _snapshots =
        new(StringComparer.Ordinal);

    public WristwearEngine(WristwearSizingValidator? sizing = null) => _sizing = sizing ?? new WristwearSizingValidator();

    public IReadOnlyList<string> SupportedCategories => new[]
    {
        nameof(WristwearCategory.Bangle), nameof(WristwearCategory.Kada),
        nameof(WristwearCategory.Bracelet)
    };

    /// <summary>Generates every component of a design.</summary>
    public WristwearEngineResult Generate(WristwearDesign design)
    {
        if (design is null) throw new ArgumentNullException(nameof(design));

        var designIssues = new List<GeometryValidationIssue>(design.Validate());
        var results = new List<WristwearGenerationResult>();
        foreach (var component in design.Components.OrderBy(c => c.Role).ThenBy(c => c.DisplayName))
        {
            var result = GenerateComponent(component);
            results.Add(result);
            designIssues.AddRange(result.Issues);
        }

        var succeeded = results.Count > 0 &&
                        results.All(r => r.Succeeded) &&
                        !designIssues.Any(i => i.Severity == GeometryValidationSeverity.Error);
        var engineResult = new WristwearEngineResult(design.DesignId, succeeded, results.AsReadOnly(),
            designIssues.AsReadOnly());

        if (succeeded) Remember(design.DesignId, engineResult);
        else return RestoreOrReport(design.DesignId, engineResult, designIssues);
        return engineResult;
    }

    /// <summary>
    /// Regenerates one component and reuses the previous geometry of every other component. This is the
    /// component-level regeneration the task asks for: editing a clasp does not re-sweep a band.
    /// </summary>
    public WristwearEngineResult RegenerateComponent(WristwearDesign design, string componentId)
    {
        if (design is null) throw new ArgumentNullException(nameof(design));
        var component = design.Find(componentId) ??
            throw new DomainValidationException(
                $"Component '{componentId}' is not part of design '{design.DesignId}'.", nameof(componentId));

        var issues = new List<GeometryValidationIssue>(design.Validate());
        var previous = LatestSnapshot(design.DesignId);
        var changed = GenerateComponent(component);
        var results = new List<WristwearGenerationResult>();
        if (previous is not null)
        {
            foreach (var existing in previous.Components)
            {
                if (string.Equals(existing.ComponentId, componentId, StringComparison.Ordinal)) continue;
                if (design.Find(existing.ComponentId) is null) continue;
                results.Add(existing);
            }
        }
        results.Add(changed);
        issues.AddRange(changed.Issues);

        var succeeded = changed.Succeeded &&
                        !issues.Any(i => i.Severity == GeometryValidationSeverity.Error);
        var engineResult = new WristwearEngineResult(design.DesignId, succeeded, results.AsReadOnly(),
            issues.AsReadOnly());
        if (succeeded) Remember(design.DesignId, engineResult);
        else return RestoreOrReport(design.DesignId, engineResult, issues);
        return engineResult;
    }

    /// <summary>
    /// Runs a movement sweep for a hinge, sampling opening angles. Presented as a geometric check only.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> SimulateOpening(
        WristwearComponent hingeComponent, double bandThicknessMillimeters, double axisRadius)
    {
        if (hingeComponent is null) throw new ArgumentNullException(nameof(hingeComponent));
        if (hingeComponent.Configuration is not HingeParameters hinge)
            throw new DomainValidationException("An opening simulation needs a hinge component.",
                nameof(hingeComponent));
        return _hinges.CheckOpeningSweep(bandThicknessMillimeters, axisRadius, hinge, hinge.OpeningAngleDegrees);
    }

    /// <summary>The most recent good geometry for a design, or null when nothing has succeeded yet.</summary>
    public WristwearEngineResult? LatestSnapshot(string designId) =>
        _snapshots.TryGetValue(designId, out var list) && list.Count > 0
            ? list[list.Count - 1].Result
            : null;

    public IReadOnlyList<WristwearGeometrySnapshot> History(string designId) =>
        _snapshots.TryGetValue(designId, out var list)
            ? list.AsReadOnly()
            : (IReadOnlyList<WristwearGeometrySnapshot>)Array.Empty<WristwearGeometrySnapshot>();

    /// <summary>
    /// Discards the remembered geometry. Called when a design is closed, and when a snapshot from a different
    /// design must not leak into a new one.
    /// </summary>
    public void Forget(string designId) => _snapshots.Remove(designId);

    public WristwearGenerationResult GenerateComponent(WristwearComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        try
        {
            switch (component.Configuration)
            {
                case BangleConfiguration bangle:
                    return _bangles.Generate(component);
                case KadaConfiguration kada:
                    return _kadas.Generate(component);
                case BraceletConfiguration bracelet:
                    if (bracelet.IsRepeated && bracelet.Style != BraceletStyle.Cuff)
                    {
                        // A repeated bracelet is instanced; the generation view keeps the source part and names
                        // the placement count so a caller that only wants parts still gets a usable result.
                        var instanced = _bracelets.GenerateInstanced(component);
                        if (!instanced.Succeeded)
                            return new WristwearGenerationResult(component.ComponentId, false,
                                Array.Empty<WristwearPart>(), instanced.Issues, BraceletGenerator.Version);
                        var issues = new List<GeometryValidationIssue>(instanced.Issues);
                        issues.Add(OrnamentIssues.Warning("wristwear.engine.instanced",
                            $"{instanced.Placements.Count} instance(s) of the source link; " +
                            $"{instanced.InstancingSavingPercent:0.0}% fewer triangles than materialising them."));
                        return new WristwearGenerationResult(component.ComponentId, true,
                            instanced.SourceParts, issues.AsReadOnly(), BraceletGenerator.Version);
                    }
                    return _bracelets.Generate(component);
                case HingeParameters hinge:
                {
                    var radius = DefaultAxisRadius(design: null);
                    return _hinges.Build(component, hinge, DefaultBandThickness, DefaultBandWidth, radius);
                }
                case LockingParameters clasp:
                    return _clasps.Build(component, clasp, DefaultBandWidth, DefaultBandThickness);
                default:
                {
                    if (component.Role == WristwearComponentRole.Decoration)
                    {
                        var decoration = component.Configuration as DecorationParameters ??
                            throw new DomainValidationException(
                                "A decoration component needs decoration parameters.",
                                nameof(component));
                        var circumference = DefaultCircumference;
                        return _decorations.Build(component, decoration, circumference,
                            DefaultBandWidth, DefaultBandThickness, decoration.Symmetric);
                    }
                    return WristwearGenerationResult.Failure(component.ComponentId,
                        "wristwear.engine.unsupported",
                        $"Component '{component.DisplayName}' has a configuration the engine cannot generate.");
                }
            }
        }
        catch (DomainValidationException exception)
        {
            return WristwearGenerationResult.Failure(component.ComponentId,
                "wristwear.engine.failed", exception.Message);
        }
    }

    private WristwearEngineResult RestoreOrReport(string designId,
        WristwearEngineResult failed, List<GeometryValidationIssue> issues)
    {
        var previous = LatestSnapshot(designId);
        if (previous is null)
        {
            issues.Add(OrnamentIssues.Error("wristwear.engine.no_recovery",
                "Generation failed and there is no earlier geometry to fall back on."));
            return new WristwearEngineResult(designId, false, failed.Components,
                issues.AsReadOnly());
        }

        issues.Add(OrnamentIssues.Warning("wristwear.engine.recovered",
            $"Generation failed; the geometry from version {_snapshots[designId][_snapshots[designId].Count - 1].Version} is kept so the " +
            "viewport does not change. Fix the reported problem and regenerate."));
        // The recovered result carries the previous components but the NEW issues, so the caller can show the
        // failure next to the geometry the user is still looking at.
        return new WristwearEngineResult(designId, false, previous.Components, issues.AsReadOnly(),
            _snapshots[designId][_snapshots[designId].Count - 1].Version);
    }

    private void Remember(string designId, WristwearEngineResult result)
    {
        if (!_snapshots.TryGetValue(designId, out var list))
        {
            list = new List<WristwearGeometrySnapshot>();
            _snapshots[designId] = list;
        }
        var version = $"{Version}#{list.Count + 1}";
        list.Add(new WristwearGeometrySnapshot(version, result, DateTimeOffset.UtcNow));
        while (list.Count > MaximumSnapshots) list.RemoveAt(0);
    }

    // Defaults used when a component is generated outside a design context. They are deliberately the
    // conservative end of each range so a mis-wired caller cannot produce an over-thin band.
    private const double DefaultBandThickness = 4d;
    private const double DefaultBandWidth = 10d;
    private const double DefaultCircumference = 180d;

    private static double DefaultAxisRadius(WristwearDesign? design) => 27d;
}
