namespace JJ.JewelCad.Contracts;

/// <summary>One piece of text geometry the host created, updated or inspected.</summary>
public sealed class RhinoTextPart
{
    public RhinoTextPart(
        string partId,
        string rhinoObjectId,
        RhinoTextPartKind kind,
        string label,
        double volumeCubicMillimeters = 0d,
        bool isClosedSolid = false,
        int contourCount = 0,
        int counterCount = 0)
    {
        PartId = partId ?? string.Empty;
        RhinoObjectId = rhinoObjectId ?? string.Empty;
        Kind = kind;
        Label = label ?? string.Empty;
        VolumeCubicMillimeters = volumeCubicMillimeters;
        IsClosedSolid = isClosedSolid;
        ContourCount = contourCount < 0 ? 0 : contourCount;
        CounterCount = counterCount < 0 ? 0 : counterCount;
    }

    public string PartId { get; }
    public string RhinoObjectId { get; }
    public RhinoTextPartKind Kind { get; }
    public string Label { get; }
    public double VolumeCubicMillimeters { get; }
    public bool IsClosedSolid { get; }

    /// <summary>The number of closed outer contours in this part. One letter such as "o" contributes one outer contour.</summary>
    public int ContourCount { get; }

    /// <summary>
    /// The number of enclosed holes — the middle of an "o", the two counters of a "B". A letter whose counters were lost is
    /// still a solid, but it is no longer the letter the customer asked for, so the count is reported rather than assumed.
    /// </summary>
    public int CounterCount { get; }
}

/// <summary>What a text part is, so a client can find the plate, the lettering or a chain loop without parsing labels.</summary>
public enum RhinoTextPartKind
{
    /// <summary>The lettering itself: one part per glyph when built letter by letter.</summary>
    Lettering = 0,

    /// <summary>The backing plate of a nameplate.</summary>
    Plate = 1,

    /// <summary>A chain hole loop, bail or other attachment feature.</summary>
    Attachment = 2,

    /// <summary>The cutter body produced for recessed or engraved lettering.</summary>
    Cutter = 3,

    /// <summary>A single closed curve object, when the operation asked for curves rather than solids.</summary>
    Curve = 4,

    /// <summary>The host body after an engrave or emboss modified it.</summary>
    Host = 5
}

/// <summary>
/// The result of one text operation.
///
/// The shape is closed in the same way as the other results: exactly one of success or error is populated, and a failure that
/// left the document untouched says so explicitly. That last field matters more here than anywhere else, because engraving is
/// destructive — a caller must be able to distinguish "the engraving failed and your ring is fine" from "the engraving failed
/// and your ring is now in an unknown state" before it offers a retry.
/// </summary>
public sealed class RhinoTextResult
{
    public const int MaximumParts = 2000;
    public const double MaximumVolumeCubicMillimeters = 5_000_000d;

    private readonly RhinoTextPart[] _parts;
    private readonly string[] _warnings;

    public RhinoTextResult(
        string designId,
        string componentId,
        string operation,
        bool succeeded,
        IReadOnlyList<RhinoTextPart>? parts = null,
        IReadOnlyList<string>? warnings = null,
        string? errorCode = null,
        string? errorMessage = null,
        string? documentRevision = null,
        string? substitutedFont = null,
        bool previousModelPreserved = true,
        double textWidthMillimeters = 0d,
        double textHeightMillimeters = 0d,
        string[]? curveObjectIds = null)
    {
        DesignId = designId ?? string.Empty;
        ComponentId = componentId ?? string.Empty;
        Operation = operation ?? string.Empty;
        Succeeded = succeeded;
        _parts = parts is null ? Array.Empty<RhinoTextPart>() : CopyParts(parts);
        _warnings = warnings is null ? Array.Empty<string>() : CopyStrings(warnings);
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
        DocumentRevision = documentRevision;
        SubstitutedFont = substitutedFont;
        PreviousModelPreserved = previousModelPreserved;
        TextWidthMillimeters = textWidthMillimeters;
        TextHeightMillimeters = textHeightMillimeters;
        CurveObjectIds = curveObjectIds is null ? Array.Empty<string>() : (string[])curveObjectIds.Clone();
    }

    public string DesignId { get; }
    public string ComponentId { get; }

    /// <summary>The operation that produced this result, echoed back so a busy pipe cannot mismatch a reply to a request.</summary>
    public string Operation { get; }

    public bool Succeeded { get; }
    public IReadOnlyList<RhinoTextPart> Parts => Array.AsReadOnly((RhinoTextPart[])_parts.Clone());
    public IReadOnlyList<string> Warnings => Array.AsReadOnly((string[])_warnings.Clone());
    public string? ErrorCode { get; }
    public string? ErrorMessage { get; }
    public string? DocumentRevision { get; }

    /// <summary>The font actually used when the requested one was missing, or null when the request was honoured exactly.</summary>
    public string? SubstitutedFont { get; }

    /// <summary>
    /// True when the document was left as it was found. A caller may retry only when this is true; when it is false the
    /// design needs a human look at it before anything else is attempted.
    /// </summary>
    public bool PreviousModelPreserved { get; }

    /// <summary>The measured width of the laid-out text, so a client does not have to re-measure to size a neighbouring part.</summary>
    public double TextWidthMillimeters { get; }

    public double TextHeightMillimeters { get; }

    /// <summary>Every curve object the host created, for the curve and import operations.</summary>
    public string[] CurveObjectIds { get; }

    /// <summary>True when a font was substituted, which changes the design and must be shown to the user.</summary>
    public bool WasFontSubstituted => !(SubstitutedFont is null || string.IsNullOrWhiteSpace(SubstitutedFont));

    public int ContourCount
    {
        get
        {
            var total = 0;
            foreach (var part in _parts) total += part.ContourCount;
            return total;
        }
    }

    public int CounterCount
    {
        get
        {
            var total = 0;
            foreach (var part in _parts) total += part.CounterCount;
            return total;
        }
    }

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
    /// The result must be self-consistent: a success has no error, a failure has one, and a failure must state whether it
    /// damaged anything. Returns the first violation or null.
    ///
    /// <see cref="PreviousModelPreserved"/> is forced to false on a failure that cannot prove otherwise, because the safe
    /// default for a destructive operation is to assume the document needs attention.
    /// </summary>
    public string? Validate()
    {
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId)))
            return "A text result requires a design id.";
        if ((Operation is null || string.IsNullOrWhiteSpace(Operation)))
            return "A text result must state the operation it came from.";
        if (_parts.Length > MaximumParts)
            return $"A text result holds at most {MaximumParts} parts.";

        if (Succeeded)
        {
            if (!(ErrorCode is null || string.IsNullOrWhiteSpace(ErrorCode)) || !(ErrorMessage is null || string.IsNullOrWhiteSpace(ErrorMessage)))
                return "A successful result must not carry an error.";
            if (PreviousModelPreserved == false && _parts.Length > 0)
                return "A successful result that changed the document cannot claim the previous model was preserved.";
        }
        else
        {
            if ((ErrorCode is null || string.IsNullOrWhiteSpace(ErrorCode)) || string.IsNullOrWhiteSpace(ErrorMessage))
                return "A failed result must carry an error code and message.";
            if (_parts.Length > 0)
                return "A failed result cannot report parts; a partially created text is not a valid state.";
        }

        if (TotalVolumeCubicMillimeters > MaximumVolumeCubicMillimeters)
            return $"A text result reports more than {MaximumVolumeCubicMillimeters} mm3, which indicates a units error.";

        foreach (var part in _parts)
        {
            if ((part.PartId is null || string.IsNullOrWhiteSpace(part.PartId)))
                return "A text part requires an id.";
            if (part.CounterCount > part.ContourCount)
                return "A text part cannot have more counters than contours.";
        }

        return null;
    }

    /// <summary>A result that refused the operation without touching the document.</summary>
    public static RhinoTextResult Refused(
        string designId, string componentId, string operation, string errorCode, string errorMessage) =>
        new(designId, componentId, operation, succeeded: false, errorCode: errorCode, errorMessage: errorMessage,
            previousModelPreserved: true);

    private static RhinoTextPart[] CopyParts(IReadOnlyList<RhinoTextPart> parts)
    {
        var copy = new RhinoTextPart[parts.Count];
        for (var index = 0; index < parts.Count; index++)
            copy[index] = parts[index] ?? throw new ArgumentException("A text part cannot be null.", nameof(parts));
        return copy;
    }

    private static string[] CopyStrings(IReadOnlyList<string> values)
    {
        var copy = new string[values.Count];
        for (var index = 0; index < values.Count; index++)
            copy[index] = values[index] ?? string.Empty;
        return copy;
    }
}
