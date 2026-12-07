namespace JJ.JewelCad.Contracts;

/// <summary>One piece of advanced geometry the host created or inspected.</summary>
public sealed class RhinoSurfacePart
{
    public RhinoSurfacePart(
        string partId,
        string rhinoObjectId,
        RhinoSurfaceGeometryKind kind,
        string label,
        double volumeCubicMillimeters = 0d,
        double areaSquareMillimeters = 0d,
        bool isClosedSolid = false)
    {
        PartId = partId ?? string.Empty;
        RhinoObjectId = rhinoObjectId ?? string.Empty;
        Kind = kind;
        Label = label ?? string.Empty;
        VolumeCubicMillimeters = volumeCubicMillimeters;
        AreaSquareMillimeters = areaSquareMillimeters;
        IsClosedSolid = isClosedSolid;
    }

    public string PartId { get; }
    public string RhinoObjectId { get; }
    public RhinoSurfaceGeometryKind Kind { get; }
    public string Label { get; }
    public double VolumeCubicMillimeters { get; }
    public double AreaSquareMillimeters { get; }
    public bool IsClosedSolid { get; }
}

/// <summary>
/// The result of one advanced-surface operation.
///
/// The shape is deliberately closed: exactly one of success/error is populated, a recovered result states which
/// version it came from, and the limitation flag is explicit. A client that wants to hide an external limitation has
/// to notice this field and choose to ignore it, rather than never seeing it.
/// </summary>
public sealed class RhinoSurfaceResult
{
    public const int MaximumParts = 512;
    public const double MaximumVolumeCubicMillimeters = 5_000_000d;

    private readonly RhinoSurfacePart[] _parts;
    private readonly string[] _warnings;

    public RhinoSurfaceResult(
        string designId,
        string componentId,
        bool succeeded,
        IReadOnlyList<RhinoSurfacePart>? parts = null,
        IReadOnlyList<string>? warnings = null,
        string? errorCode = null,
        string? errorMessage = null,
        string? documentRevision = null,
        string? recoveredFromVersion = null,
        bool isShowingPreviousGeometry = false,
        RhinoContinuityReport? continuity = null,
        bool carriesGeometryLimitationDisclosure = false)
    {
        DesignId = designId ?? string.Empty;
        ComponentId = componentId ?? string.Empty;
        Succeeded = succeeded;
        _parts = parts is null ? Array.Empty<RhinoSurfacePart>() : CopyParts(parts);
        _warnings = warnings is null ? Array.Empty<string>() : CopyStrings(warnings);
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
        DocumentRevision = documentRevision;
        RecoveredFromVersion = recoveredFromVersion;
        IsShowingPreviousGeometry = isShowingPreviousGeometry;
        Continuity = continuity;
        CarriesGeometryLimitationDisclosure = carriesGeometryLimitationDisclosure;
    }

    private static RhinoSurfacePart[] CopyParts(IReadOnlyList<RhinoSurfacePart> parts)
    {
        var copy = new RhinoSurfacePart[parts.Count];
        for (var index = 0; index < parts.Count; index++)
            copy[index] = parts[index] ?? throw new ArgumentException("A surface part cannot be null.", nameof(parts));
        return copy;
    }

    private static string[] CopyStrings(IReadOnlyList<string> values)
    {
        var copy = new string[values.Count];
        for (var index = 0; index < values.Count; index++) copy[index] = values[index] ?? string.Empty;
        return copy;
    }

    public string DesignId { get; }
    public string ComponentId { get; }
    public bool Succeeded { get; }
    public IReadOnlyList<RhinoSurfacePart> Parts => Array.AsReadOnly((RhinoSurfacePart[])_parts.Clone());
    public IReadOnlyList<string> Warnings => Array.AsReadOnly((string[])_warnings.Clone());
    public string? ErrorCode { get; }
    public string? ErrorMessage { get; }
    public string? DocumentRevision { get; }
    public string? RecoveredFromVersion { get; }
    public bool IsShowingPreviousGeometry { get; }
    public RhinoContinuityReport? Continuity { get; }

    /// <summary>
    /// True when the result carries a statement of what this geometry cannot be claimed to do (for example that a
    /// swept surface is not a certified castable form, or that a SubD-to-NURBS conversion is lossy).
    /// </summary>
    public bool CarriesGeometryLimitationDisclosure { get; }

    public double TotalVolumeCubicMillimeters
    {
        get
        {
            var total = 0d;
            foreach (var part in _parts) total += part.VolumeCubicMillimeters;
            return total;
        }
    }

    public int ClosedSolidCount
    {
        get
        {
            var count = 0;
            foreach (var part in _parts)
                if (part.IsClosedSolid) count++;
            return count;
        }
    }

    /// <summary>
    /// The result must be self-consistent: a success has no error, a failure has one, a recovered result states the
    /// version, and a continuity report is validated. Returns the first violation or null.
    /// </summary>
    public string? Validate()
    {
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId)))
            return "A surface result requires a design id.";
        if (_parts.Length > MaximumParts)
            return $"A surface result holds at most {MaximumParts} parts.";

        if (Succeeded)
        {
            if (!(ErrorCode is null || string.IsNullOrWhiteSpace(ErrorCode)) || !(ErrorMessage is null || string.IsNullOrWhiteSpace(ErrorMessage)))
                return "A successful result must not carry an error.";
            if (IsShowingPreviousGeometry && (RecoveredFromVersion is null || string.IsNullOrWhiteSpace(RecoveredFromVersion)))
                return "A result showing previous geometry must state the version it recovered from.";
        }
        else
        {
            if ((ErrorCode is null || string.IsNullOrWhiteSpace(ErrorCode)) || string.IsNullOrWhiteSpace(ErrorMessage))
                return "A failed result must carry an error code and message.";
        }

        if (TotalVolumeCubicMillimeters > MaximumVolumeCubicMillimeters)
            return $"A surface result reports more than {MaximumVolumeCubicMillimeters} mm3, which indicates a units error.";

        if (Continuity is not null)
        {
            var continuityError = Continuity.Validate();
            if (continuityError is not null) return continuityError;
        }

        return null;
    }
}
