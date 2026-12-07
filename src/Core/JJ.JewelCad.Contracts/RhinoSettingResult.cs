namespace JJ.JewelCad.Contracts;

/// <summary>One generated metal part as reported back by the host.</summary>
public sealed class RhinoSettingPartSummary
{
    public RhinoSettingPartSummary(string label, string kind, string objectId, double volumeCubicMillimeters, bool isClosedSolid)
    {
        Label = label;
        Kind = kind;
        ObjectId = objectId;
        VolumeCubicMillimeters = volumeCubicMillimeters;
        IsClosedSolid = isClosedSolid;
    }

    public string Label { get; }
    public string Kind { get; }
    public string ObjectId { get; }
    public double VolumeCubicMillimeters { get; }
    public bool IsClosedSolid { get; }
}

/// <summary>Typed result of a setting operation, including the validation and diagnostic reports.</summary>
public sealed class RhinoSettingResult
{
    public const int MaximumParts = 512;
    public const double MaximumVolumeCubicMillimeters = 1_000_000d;

    public RhinoSettingResult(
        bool succeeded,
        string settingId,
        int revision,
        string? failureCode,
        IReadOnlyList<RhinoSettingPartSummary> parts,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings,
        IReadOnlyList<string> diagnostics,
        double stoneClearanceMillimeters,
        double metalVolumeCubicMillimeters,
        bool isTensionModel,
        string engineVersion)
    {
        Succeeded = succeeded;
        SettingId = settingId;
        Revision = revision;
        FailureCode = failureCode;
        Parts = parts ?? Array.Empty<RhinoSettingPartSummary>();
        Errors = errors ?? Array.Empty<string>();
        Warnings = warnings ?? Array.Empty<string>();
        Diagnostics = diagnostics ?? Array.Empty<string>();
        StoneClearanceMillimeters = stoneClearanceMillimeters;
        MetalVolumeCubicMillimeters = metalVolumeCubicMillimeters;
        IsTensionModel = isTensionModel;
        EngineVersion = engineVersion;
    }

    public bool Succeeded { get; }
    public string SettingId { get; }
    public int Revision { get; }
    public string? FailureCode { get; }
    public IReadOnlyList<RhinoSettingPartSummary> Parts { get; }
    public IReadOnlyList<string> Errors { get; }
    public IReadOnlyList<string> Warnings { get; }
    public IReadOnlyList<string> Diagnostics { get; }
    public double StoneClearanceMillimeters { get; }
    public double MetalVolumeCubicMillimeters { get; }
    public bool IsTensionModel { get; }
    public string EngineVersion { get; }

    /// <summary>Validates a host result before the client trusts it.</summary>
    public string? Validate()
    {
        if ((SettingId is null || string.IsNullOrWhiteSpace(SettingId)) || SettingId.Length > 80) return "A setting result requires a bounded setting id.";
        if (Revision < 0) return "A setting result revision cannot be negative.";
        if (Parts.Count > MaximumParts) return $"A setting result may not report more than {MaximumParts} parts.";
        if (Errors.Count > 200 || Warnings.Count > 200 || Diagnostics.Count > 200) return "A setting result may not exceed 200 entries per report list.";
        if (double.IsNaN(StoneClearanceMillimeters) || double.IsInfinity(StoneClearanceMillimeters) ||
            StoneClearanceMillimeters < -100d || StoneClearanceMillimeters > 100d)
            return "The reported stone clearance is outside the supported range.";
        if (double.IsNaN(MetalVolumeCubicMillimeters) || MetalVolumeCubicMillimeters < 0d ||
            MetalVolumeCubicMillimeters > MaximumVolumeCubicMillimeters)
            return "The reported metal volume is outside the supported range.";
        foreach (var part in Parts)
        {
            if ((part.Label is null || string.IsNullOrWhiteSpace(part.Label)) || part.Label.Length > 120) return "A setting part requires a bounded label.";
            if ((part.ObjectId is null || string.IsNullOrWhiteSpace(part.ObjectId)) || part.ObjectId.Length > 80) return "A setting part requires a host object id.";
            if (double.IsNaN(part.VolumeCubicMillimeters) || part.VolumeCubicMillimeters < 0d ||
                part.VolumeCubicMillimeters > MaximumVolumeCubicMillimeters)
                return "A setting part reports an out-of-range volume.";
        }
        if (Succeeded && Errors.Count > 0) return "A successful setting result may not carry errors.";
        if (!Succeeded && (FailureCode is null || string.IsNullOrWhiteSpace(FailureCode))) return "A failed setting result must carry a failure code.";
        if (IsTensionModel && !ContainsTensionNotice(Diagnostics))
            return "A tension setting result must carry its structural-limits notice.";
        return null;
    }

    private static bool ContainsTensionNotice(IReadOnlyList<string> diagnostics)
    {
        foreach (var entry in diagnostics)
            if (entry.IndexOf("no structural", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    public static RhinoSettingResult Failure(string settingId, int revision, string code, string message) =>
        new(false, settingId, revision, code, Array.Empty<RhinoSettingPartSummary>(), new[] { message },
            Array.Empty<string>(), Array.Empty<string>(), 0d, 0d, false, "n/a");
}
