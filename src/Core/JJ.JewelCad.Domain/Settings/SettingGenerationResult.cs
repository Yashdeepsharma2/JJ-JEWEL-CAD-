namespace JJ.JewelCad.Domain;

/// <summary>The geometry produced for one setting, with the checks that were run against it.</summary>
public sealed class SettingGenerationResult
{
    private readonly SettingPart[] _parts;

    public SettingGenerationResult(
        string settingId,
        int revision,
        IReadOnlyList<SettingPart> parts,
        IReadOnlyList<GeometryValidationIssue> issues,
        IReadOnlyList<GeometryValidationIssue> diagnostics,
        double stoneClearanceMillimeters,
        double metalVolumeCubicMillimeters,
        bool isTensionModel,
        string engineVersion)
    {
        if ((settingId is null || string.IsNullOrWhiteSpace(settingId))) throw new DomainValidationException("A generation result requires a setting id.", nameof(settingId));
        SettingId = settingId;
        Revision = revision;
        _parts = parts?.ToArray() ?? throw new ArgumentNullException(nameof(parts));
        Issues = issues?.ToArray() ?? Array.Empty<GeometryValidationIssue>();
        Diagnostics = diagnostics?.ToArray() ?? Array.Empty<GeometryValidationIssue>();
        StoneClearanceMillimeters = stoneClearanceMillimeters;
        MetalVolumeCubicMillimeters = metalVolumeCubicMillimeters;
        IsTensionModel = isTensionModel;
        EngineVersion = engineVersion;
    }

    public string SettingId { get; }
    public int Revision { get; }
    public IReadOnlyList<SettingPart> Parts => Array.AsReadOnly((SettingPart[])_parts.Clone());

    /// <summary>Errors and warnings raised while generating (an error means the geometry must not be committed).</summary>
    public IReadOnlyList<GeometryValidationIssue> Issues { get; }

    /// <summary>Informational notes (material limits, tension disclaimers, meshing notes).</summary>
    public IReadOnlyList<GeometryValidationIssue> Diagnostics { get; }

    /// <summary>Minimum measured stone-to-metal clearance in millimetres (negative means interpenetration).</summary>
    public double StoneClearanceMillimeters { get; }

    public double MetalVolumeCubicMillimeters { get; }
    public bool IsTensionModel { get; }
    public string EngineVersion { get; }

    public bool IsValid
    {
        get
        {
            foreach (var issue in Issues) if (issue.Severity == GeometryValidationSeverity.Error) return false;
            return true;
        }
    }

    public GeometryValidationResult Validation => new(Issues);

    /// <summary>One-line structural summary used by reports and the Rhino command response.</summary>
    public string Summary
    {
        get
        {
            var errors = 0;
            foreach (var issue in Issues) if (issue.Severity == GeometryValidationSeverity.Error) errors++;
            return $"{_parts.Length} part(s), {MetalVolumeCubicMillimeters:0.000} mm³, clearance {StoneClearanceMillimeters:0.000} mm, "
                 + (errors == 0 ? "valid" : $"{errors} error(s)");
        }
    }
}

/// <summary>Outcome of a regeneration request: the new result plus whether the previous model was preserved.</summary>
public sealed record SettingRegenerationOutcome(
    bool Succeeded,
    bool PreviousModelPreserved,
    SettingDefinition Setting,
    SettingGenerationResult? Result,
    IReadOnlyList<GeometryValidationIssue> Issues)
{
    /// <summary>True when this attempt failed and the previously generated geometry is still the stored model.</summary>
    public bool IsRecoverableFailure => !Succeeded && PreviousModelPreserved;

    public static SettingRegenerationOutcome Failed(SettingDefinition setting, IReadOnlyList<GeometryValidationIssue> issues) =>
        new(false, true, setting, null, issues);

    public static SettingRegenerationOutcome Success(SettingDefinition setting, SettingGenerationResult result) =>
        new(true, false, setting.MarkGenerated(), result, result.Issues);
}
