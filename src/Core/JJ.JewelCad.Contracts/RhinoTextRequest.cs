namespace JJ.JewelCad.Contracts;

/// <summary>What a text operation asks the host to do.</summary>
public enum RhinoTextOperationKind
{
    /// <summary>Creates the text as real 2D curves in the document.</summary>
    CreateCurves = 0,

    /// <summary>Creates the text as solid geometry: raised, recessed or flush.</summary>
    CreateSolid = 1,

    /// <summary>Engraves existing text into a host body by subtracting the cutter it describes.</summary>
    Engrave = 2,

    /// <summary>Embosses: adds the lettering to the host body.</summary>
    Emboss = 3,

    /// <summary>Builds a complete nameplate: plate, lettering and attachments.</summary>
    CreateNameplate = 4,

    /// <summary>Imports an SVG or DXF contour as editable curves.</summary>
    ImportLogo = 5,

    /// <summary>Rebuilds a text object from its stored parameters, leaving any manual edits behind.</summary>
    Regenerate = 6
}

/// <summary>Where the text sits relative to its host.</summary>
public enum RhinoTextPlacement
{
    Planar = 0,
    Cylindrical = 1,
    Arc = 2,
    Mapped = 3
}

/// <summary>How the lettering meets the metal.</summary>
public enum RhinoTextRelief
{
    Raised = 0,
    Recessed = 1,
    Flush = 2
}

/// <summary>
/// A request to build or modify text in the Rhino document.
///
/// The type is deliberately plain data with no geometry in it. The host rebuilds the lettering from these parameters, which
/// is what keeps text editable across a save and reopen: the document stores "Ava, Times New Roman, 5.4 mm, wrapped on a
/// 7 mm band" rather than tens of thousands of coordinates, and the geometry is derived again on demand.
///
/// The parameters are bounded here rather than only in the engine because this object crosses a process boundary. A request
/// that arrives malformed must be refused with a specific reason before any geometry is touched, or a failed operation
/// leaves the user's document half-changed.
/// </summary>
public sealed class RhinoTextRequest
{
    public const int MaximumContentLength = 240;
    public const int MaximumLines = 12;
    public const double MinimumSizeMillimeters = 0.8d;
    public const double MaximumSizeMillimeters = 120d;
    public const double MinimumDepthMillimeters = 0.02d;
    public const double MaximumDepthMillimeters = 20d;
    public const int ApprovalLength = 64;

    public RhinoTextRequest(
        RhinoTextOperationKind operation,
        string designId,
        string componentId,
        string content,
        string fontFamily,
        string? fontStyle = null,
        double sizeMillimeters = 5d,
        double trackingMillimeters = 0d,
        double wordSpacingMillimeters = 0d,
        double lineSpacingMillimeters = 0d,
        RhinoTextPlacement placement = RhinoTextPlacement.Planar,
        RhinoTextRelief relief = RhinoTextRelief.Raised,
        double depthMillimeters = 0.4d,
        double rotationDegrees = 0d,
        double originX = 0d,
        double originY = 0d,
        double originZ = 0d,
        double radiusMillimeters = 0d,
        double arcCentreAngleDegrees = 0d,
        double sweepDegrees = 0d,
        string? displayName = null,
        string? hostComponentId = null,
        string? approvalId = null,
        double flatteningToleranceMillimeters = 0.01d,
        bool isUppercase = false,
        string? languageTag = null,
        string? documentId = null)
    {
        DocumentId = documentId;
        Operation = operation;
        DesignId = designId ?? string.Empty;
        ComponentId = componentId ?? string.Empty;
        Content = content ?? string.Empty;
        FontFamily = fontFamily ?? string.Empty;
        FontStyle = fontStyle;
        SizeMillimeters = sizeMillimeters;
        TrackingMillimeters = trackingMillimeters;
        WordSpacingMillimeters = wordSpacingMillimeters;
        LineSpacingMillimeters = lineSpacingMillimeters;
        Placement = placement;
        Relief = relief;
        DepthMillimeters = depthMillimeters;
        RotationDegrees = rotationDegrees;
        OriginX = originX;
        OriginY = originY;
        OriginZ = originZ;
        RadiusMillimeters = radiusMillimeters;
        ArcCentreAngleDegrees = arcCentreAngleDegrees;
        SweepDegrees = sweepDegrees;
        DisplayName = displayName;
        HostComponentId = hostComponentId;
        ApprovalId = approvalId;
        FlatteningToleranceMillimeters = flatteningToleranceMillimeters;
        IsUppercase = isUppercase;
        LanguageTag = languageTag;
    }

    public RhinoTextOperationKind Operation { get; }
    public string DesignId { get; }
    public string ComponentId { get; }
    public string Content { get; }
    public string FontFamily { get; }
    public string? FontStyle { get; }
    public double SizeMillimeters { get; }
    public double TrackingMillimeters { get; }
    public double WordSpacingMillimeters { get; }
    public double LineSpacingMillimeters { get; }
    public RhinoTextPlacement Placement { get; }
    public RhinoTextRelief Relief { get; }
    public double DepthMillimeters { get; }
    public double RotationDegrees { get; }
    public double OriginX { get; }
    public double OriginY { get; }
    public double OriginZ { get; }
    public double RadiusMillimeters { get; }
    public double ArcCentreAngleDegrees { get; }
    public double SweepDegrees { get; }
    public string? DisplayName { get; }

    /// <summary>The existing body an engrave or emboss modifies, or null when the text stands alone.</summary>
    public string? HostComponentId { get; }

    public string? ApprovalId { get; }
    public double FlatteningToleranceMillimeters { get; }
    public bool IsUppercase { get; }
    public string? LanguageTag { get; }

    /// <summary>
    /// The runtime document to place the text into.
    ///
    /// Text operations were registered as requiring a document with no active-document fallback, and this member did not
    /// exist, so every text request was refused as "document unavailable" before reaching the engine. Appended last so no
    /// existing positional call changes meaning.
    /// </summary>
    public string? DocumentId { get; }

    /// <summary>
    /// Whether the operation changes existing geometry and therefore needs the user's approval before it runs.
    ///
    /// Creating a new text object does not need approval: it adds something and destroys nothing. Engraving and embossing
    /// do, because they subtract from or add to a piece the user already made, and a boolean that goes wrong is not always
    /// reversible.
    /// </summary>
    public bool RequiresApproval =>
        Operation is RhinoTextOperationKind.Engrave or RhinoTextOperationKind.Emboss or RhinoTextOperationKind.Regenerate;

    /// <summary>Whether the operation needs an existing host body to act on.</summary>
    public bool RequiresHost => Operation is RhinoTextOperationKind.Engrave or RhinoTextOperationKind.Emboss;

    /// <summary>
    /// Validates the request and returns the reason it cannot run, or null when it can.
    ///
    /// The checks are ordered from structural to semantic so the message names the actual mistake: an empty content field
    /// is reported as such rather than as "the request is invalid".
    /// </summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoTextOperationKind), Operation))
            return "The text operation is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoTextPlacement), Placement))
            return "The text placement is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoTextRelief), Relief))
            return "The text relief is unsupported.";

        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId)))
            return "A text operation requires a design id.";
        if (!IsStableId(ComponentId))
            return "A component id must be a stable 32-hex or GUID identifier.";
        if (DisplayName is not null && DisplayName.Length > 120)
            return "A display name must be at most 120 characters.";

        // Content.
        if (Operation != RhinoTextOperationKind.Regenerate && (Content is null || string.IsNullOrWhiteSpace(Content)))
            return "Text content cannot be empty.";
        if (Content.Length > MaximumContentLength)
            return $"Text content cannot exceed {MaximumContentLength} characters.";
        if (Content.Count(character => character == '\n') >= MaximumLines)
            return $"Text cannot have more than {MaximumLines} lines.";
        if (Content.Any(character => char.IsControl(character) && character != '\n'))
            return "Text content cannot contain control characters.";
        if (!IsWellFormedUtf16(Content))
            return "Text content contains a malformed surrogate pair, which cannot be set.";

        // Font.
        if ((FontFamily is null || string.IsNullOrWhiteSpace(FontFamily)))
            return "A text operation requires a font family.";
        if (FontFamily.Length > 120 || (FontStyle is not null && FontStyle.Length > 120))
            return "A font family or style name is too long.";

        // Size and spacing.
        if (double.IsNaN(SizeMillimeters) || double.IsInfinity(SizeMillimeters) ||
            SizeMillimeters < MinimumSizeMillimeters || SizeMillimeters > MaximumSizeMillimeters)
            return $"A text size must be within [{MinimumSizeMillimeters}, {MaximumSizeMillimeters}] mm.";
        if (Math.Abs(TrackingMillimeters) > SizeMillimeters)
            return "Character spacing must be within one em of the text size.";
        if (double.IsNaN(DepthMillimeters) || double.IsInfinity(DepthMillimeters) ||
            DepthMillimeters < MinimumDepthMillimeters || DepthMillimeters > MaximumDepthMillimeters)
            return $"A relief depth must be within [{MinimumDepthMillimeters}, {MaximumDepthMillimeters}] mm.";
        if (double.IsNaN(FlatteningToleranceMillimeters) || double.IsInfinity(FlatteningToleranceMillimeters) ||
            FlatteningToleranceMillimeters < 0.0005d || FlatteningToleranceMillimeters > 0.5d)
            return "A flattening tolerance must be within [0.0005, 0.5] mm.";
        if (Math.Abs(RotationDegrees) > 360d)
            return "Rotation must be within +/-360 degrees.";
        if (!IsFinite(OriginX) || !IsFinite(OriginY) || !IsFinite(OriginZ))
            return "The text origin must be finite.";

        // Placement.
        if (Placement is RhinoTextPlacement.Cylindrical or RhinoTextPlacement.Arc)
        {
            if (!IsFinite(RadiusMillimeters) || RadiusMillimeters < 2d)
                return "Curved text placement requires a radius of at least 2 mm.";
            if (Math.Abs(ArcCentreAngleDegrees) > 360d)
                return "The arc centre angle must be within +/-360 degrees.";
            if (Math.Abs(SweepDegrees) > 360d)
                return "An arc sweep must be within +/-360 degrees.";
            if (Placement == RhinoTextPlacement.Arc && Math.Abs(SweepDegrees) < 1e-9d)
                return "Arc placement requires a non-zero sweep.";
        }

        // Host and approval.
        if (RequiresHost)
        {
            if ((HostComponentId is null || string.IsNullOrWhiteSpace(HostComponentId)))
                return "Engraving and embossing require a host component to act on.";
            if (!IsStableId(HostComponentId))
                return "A host component id must be a stable 32-hex or GUID identifier.";
            if (string.Equals(HostComponentId, ComponentId, StringComparison.OrdinalIgnoreCase))
                return "A text operation cannot engrave a component into itself.";
        }

        if (RequiresApproval)
        {
            if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)) || ApprovalId.Length != ApprovalLength)
                return "This operation changes existing geometry and requires a one-time approval id.";
            if (!ApprovalId.All(character => char.IsLetterOrDigit(character) || character is '-' or '_'))
                return "An approval id may contain only letters, digits, hyphens and underscores.";
        }

        if (LanguageTag is not null && LanguageTag.Length > 35)
            return "A language tag must be at most 35 characters.";

        // An imported logo is contour data, not text: it has no content, no font and no size. Accepting it here would mean
        // silently importing nothing, so the operation is routed by its own payload instead.
        if (Operation == RhinoTextOperationKind.ImportLogo)
            return "Use the logo import operation to bring in SVG or DXF contours; it carries the contour data this " +
                   "request does not.";

        return null;
    }

    /// <summary>Describes the request in one line, for the audit trail a privileged operation deserves.</summary>
    public override string ToString() =>
        $"{Operation} \"{Content}\" in {FontFamily} at {SizeMillimeters:0.##} mm, {Placement}/{Relief}";

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>Accepts a 32-hex id or a GUID, the two stable forms the rest of the IPC surface uses.</summary>
    private static bool IsStableId(string value)
    {
        if ((value is null || string.IsNullOrWhiteSpace(value)) || value.Length > 80) return false;
        if (Guid.TryParse(value, out _)) return true;
        return value.Length == 32 && value.All(Uri.IsHexDigit);
    }

    /// <summary>Rejects half a surrogate pair, which would otherwise reach the font lookup as half a character.</summary>
    private static bool IsWellFormedUtf16(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (char.IsHighSurrogate(value[index]))
            {
                if (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1])) return false;
                index++;
            }
            else if (char.IsLowSurrogate(value[index]))
            {
                return false;
            }
        }
        return true;
    }
}
