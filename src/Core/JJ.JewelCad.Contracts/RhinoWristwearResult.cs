namespace JJ.JewelCad.Contracts;

/// <summary>One created Rhino object belonging to a wristwear component.</summary>
public sealed class RhinoWristwearPartSummary
{
    public RhinoWristwearPartSummary(string label, string kind, string objectId,
        double volumeCubicMillimeters, bool isValidSolid, bool isCavity)
    {
        Label = label;
        Kind = kind;
        ObjectId = objectId;
        VolumeCubicMillimeters = volumeCubicMillimeters;
        IsValidSolid = isValidSolid;
        IsCavity = isCavity;
    }

    public string Label { get; }
    public string Kind { get; }
    public string ObjectId { get; }
    public double VolumeCubicMillimeters { get; }
    public bool IsValidSolid { get; }

    /// <summary>
    /// True when this part is a cavity, not metal. A hollow kada reports its cavity separately so a client can
    /// subtract it; counting it as metal would double the reported weight.
    /// </summary>
    public bool IsCavity { get; }
}

/// <summary>
/// The result of one wristwear operation.
///
/// The invariant is the same one every phase has used: a success must not carry errors or a failure code, and a
/// failure must carry a code. A wristwear result adds one more field the others do not have -
/// <see cref="RecoveredFromVersion"/> - because a failed regeneration deliberately leaves the previous geometry
/// in the document, and the client has to be told that the objects it can see are the old ones.
/// </summary>
public sealed class RhinoWristwearResult
{
    public const int MaximumParts = 1024;
    public const double MaximumVolumeCubicMillimeters = 2_000_000d;

    public RhinoWristwearResult(
        bool succeeded,
        string designId,
        string componentId,
        int revision,
        string? failureCode,
        IReadOnlyList<RhinoWristwearPartSummary> parts,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings,
        IReadOnlyList<string> diagnostics,
        int instanceCount,
        double metalVolumeCubicMillimeters,
        double cavityVolumeCubicMillimeters,
        string engineVersion,
        string? recoveredFromVersion = null)
    {
        Succeeded = succeeded;
        DesignId = designId;
        ComponentId = componentId;
        Revision = revision;
        FailureCode = failureCode;
        Parts = parts ?? Array.Empty<RhinoWristwearPartSummary>();
        Errors = errors ?? Array.Empty<string>();
        Warnings = warnings ?? Array.Empty<string>();
        Diagnostics = diagnostics ?? Array.Empty<string>();
        InstanceCount = instanceCount;
        MetalVolumeCubicMillimeters = metalVolumeCubicMillimeters;
        CavityVolumeCubicMillimeters = cavityVolumeCubicMillimeters;
        EngineVersion = engineVersion;
        RecoveredFromVersion = recoveredFromVersion;
    }

    public bool Succeeded { get; }
    public string DesignId { get; }
    public string ComponentId { get; }
    public int Revision { get; }
    public string? FailureCode { get; }
    public IReadOnlyList<RhinoWristwearPartSummary> Parts { get; }

    /// <summary>How many repeated units the component resolved to (links, beads, motifs).</summary>
    public int InstanceCount { get; }
    public IReadOnlyList<string> Errors { get; }
    public IReadOnlyList<string> Warnings { get; }
    public IReadOnlyList<string> Diagnostics { get; }
    public double MetalVolumeCubicMillimeters { get; }

    /// <summary>Metal removed by a hollow cavity. Zero for a solid piece.</summary>
    public double CavityVolumeCubicMillimeters { get; }
    public string EngineVersion { get; }

    /// <summary>
    /// Set when the new geometry failed and the previous version is still in the document. A client that sees
    /// this must show the failure AND leave the old objects visible; it must not delete them.
    /// </summary>
    public string? RecoveredFromVersion { get; }

    public bool IsShowingPreviousGeometry => RecoveredFromVersion is not null;

    public string? Validate()
    {
        if (DesignId.Length == 0) return "A wristwear result requires a design id.";
        if (ComponentId.Length == 0) return "A wristwear result requires a component id.";
        if (Revision < 0) return "A wristwear revision cannot be negative.";
        if (!IsReal(MetalVolumeCubicMillimeters))
            return "A wristwear metal volume must be a real number.";
        if (MetalVolumeCubicMillimeters < 0d) return "A wristwear metal volume cannot be negative.";
        if (MetalVolumeCubicMillimeters > MaximumVolumeCubicMillimeters)
            return $"A wristwear metal volume above {MaximumVolumeCubicMillimeters:0} mm3 is not credible.";
        if (!IsReal(CavityVolumeCubicMillimeters) || CavityVolumeCubicMillimeters < 0d)
            return "A wristwear cavity volume must be a non-negative real number.";
        if (InstanceCount < 0) return "A wristwear instance count cannot be negative.";
        if (Parts.Count > MaximumParts) return $"A wristwear component may report at most {MaximumParts} parts.";
        if (Parts.Count(p => !p.IsCavity) == 0 && Succeeded)
            return "A successful wristwear result must contain at least one metal part.";
        if (Succeeded)
        {
            if (Errors.Count > 0) return "A successful wristwear result must not carry errors.";
            if (FailureCode is not null) return "A successful wristwear result must not carry a failure code.";
            if (RecoveredFromVersion is not null && Errors.Count == 0)
                return "A successful wristwear result cannot be a recovery from a previous version.";
        }
        else
        {
            if ((FailureCode is null || string.IsNullOrWhiteSpace(FailureCode)))
                return "A failed wristwear result must carry a failure code.";
        }
        if (RecoveredFromVersion is not null && RecoveredFromVersion.Length > 80)
            return "A recovery version label must be at most 80 characters.";
        return null;
    }

    /// <summary>
    /// True when the result is honest about its own limits: every warning that the geometry is not a mechanical
    /// certification must have survived the round trip. A host that strips these has made a claim it cannot
    /// support, so the client refuses the result.
    /// </summary>
    public bool CarriesMechanicalLimitationDisclosure
    {
        get
        {
            foreach (var warning in Warnings)
            {
                if (warning.IndexOf("not a mechanical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    warning.IndexOf("not certified", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    warning.IndexOf("geometric", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }

    private static bool IsReal(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
