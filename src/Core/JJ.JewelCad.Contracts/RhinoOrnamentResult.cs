namespace JJ.JewelCad.Contracts;

/// <summary>One created Rhino object belonging to an ornament, keyed by the stable ornament id.</summary>
public sealed class RhinoOrnamentPartSummary
{
    public RhinoOrnamentPartSummary(string label, string category, string objectId, double volumeCubicMillimeters, bool isValidSolid)
    {
        Label = label;
        Category = category;
        ObjectId = objectId;
        VolumeCubicMillimeters = volumeCubicMillimeters;
        IsValidSolid = isValidSolid;
    }

    public string Label { get; }
    public string Category { get; }
    public string ObjectId { get; }
    public double VolumeCubicMillimeters { get; }
    public bool IsValidSolid { get; }
}

/// <summary>
/// Result of one ornament operation. A failure must carry a code; a success must not carry errors. Tension and
/// structural limits are not relevant here, but the same "no false success" contract applies.
/// </summary>
public sealed class RhinoOrnamentResult
{
    public const int MaximumParts = 512;
    public const double MaximumVolumeCubicMillimeters = 1_000_000d;

    public RhinoOrnamentResult(
        bool succeeded,
        string ornamentId,
        int revision,
        string? failureCode,
        IReadOnlyList<RhinoOrnamentPartSummary> parts,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings,
        IReadOnlyList<string> diagnostics,
        int instanceCount,
        double metalVolumeCubicMillimeters,
        string engineVersion)
    {
        Succeeded = succeeded;
        OrnamentId = ornamentId;
        Revision = revision;
        FailureCode = failureCode;
        Parts = parts ?? Array.Empty<RhinoOrnamentPartSummary>();
        Errors = errors ?? Array.Empty<string>();
        Warnings = warnings ?? Array.Empty<string>();
        Diagnostics = diagnostics ?? Array.Empty<string>();
        InstanceCount = instanceCount;
        MetalVolumeCubicMillimeters = metalVolumeCubicMillimeters;
        EngineVersion = engineVersion;
    }

    public bool Succeeded { get; }
    public string OrnamentId { get; }
    public int Revision { get; }
    public string? FailureCode { get; }
    public IReadOnlyList<RhinoOrnamentPartSummary> Parts { get; }

    /// <summary>How many repeated instances the ornament resolved to (chain links, fringe drops, halo satellites).</summary>
    public int InstanceCount { get; }
    public IReadOnlyList<string> Errors { get; }
    public IReadOnlyList<string> Warnings { get; }
    public IReadOnlyList<string> Diagnostics { get; }
    public double MetalVolumeCubicMillimeters { get; }
    public string EngineVersion { get; }

    /// <summary>Validates a host result before the client trusts it.</summary>
    public string? Validate()
    {
        if (OrnamentId.Length == 0) return "An ornament result requires an ornament id.";
        if (Revision < 0) return "An ornament result revision cannot be negative.";
        if (!double.IsNaN(MetalVolumeCubicMillimeters) && !double.IsInfinity(MetalVolumeCubicMillimeters))
        {
            if (MetalVolumeCubicMillimeters < 0d) return "An ornament metal volume cannot be negative.";
            if (MetalVolumeCubicMillimeters > MaximumVolumeCubicMillimeters)
                return $"An ornament metal volume above {MaximumVolumeCubicMillimeters:0} mm3 is not credible.";
        }
        else
        {
            return "An ornament metal volume must be a real number.";
        }
        if (InstanceCount < 0) return "An ornament instance count cannot be negative.";
        if (Parts.Count > MaximumParts) return $"An ornament may report at most {MaximumParts} parts.";
        if (Succeeded)
        {
            if (Errors.Count > 0) return "A successful ornament result must not carry errors.";
            if (FailureCode is not null) return "A successful ornament result must not carry a failure code.";
        }
        else
        {
            if ((FailureCode is null || string.IsNullOrWhiteSpace(FailureCode))) return "A failed ornament result must carry a failure code.";
        }
        return null;
    }
}
