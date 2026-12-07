using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Text;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>
/// Executes validated, explicitly approved typed text operations against a live Rhino document.
///
/// Text is the only modelling surface where the customer supplies arbitrary content, so the boundary is stricter than for
/// the parametric generators: the font is resolved before anything is sent, the content is bounded, and the destructive
/// operations carry an approval id the host can refuse without.
/// </summary>
public interface ITextModellingService
{
    public Task<TextModellingResult> ExecuteAsync(TextModellingRequest request, CancellationToken cancellationToken);
}

/// <summary>What the application asks the host to do with text.</summary>
public enum TextModellingOperation
{
    /// <summary>Creates the lettering as closed, editable 2D curves.</summary>
    CreateCurves = 0,

    /// <summary>Creates the lettering as a solid, standing proud of the host or sunk into it.</summary>
    CreateSolid = 1,

    /// <summary>Cuts the lettering into an existing body. Destructive: needs approval.</summary>
    Engrave = 2,

    /// <summary>Adds the lettering to an existing body. Destructive: needs approval.</summary>
    Emboss = 3,

    /// <summary>Builds a complete nameplate: plate, lettering and attachments.</summary>
    CreateNameplate = 4,

    /// <summary>Imports an SVG or DXF contour as editable curves.</summary>
    ImportLogo = 5
}

/// <summary>
/// A single text operation request.
///
/// The geometry-bearing types are the domain's own — <see cref="JewelleryText"/>, <see cref="TextPlacement"/>,
/// <see cref="NameplateSpecification"/> — rather than a parallel set of transport records. Text parameters are exactly the
/// design parameters, so a second representation would be a place for the two to disagree.
/// </summary>
public sealed record TextModellingRequest(
    TextModellingOperation Operation,
    JewelleryText Text,
    TextPlacement Placement,
    double DepthMillimeters,
    string DocumentId,
    string DesignId,
    string ComponentId,
    string DocumentRevision,
    string? HostComponentId = null,
    string? ApprovalId = null,
    NameplateSpecification? Nameplate = null,
    double FlatteningToleranceMillimeters = 0.01d)
{
    /// <summary>The largest relief this will send. Deeper than this is outside what the engine certifies as castable.</summary>
    public const double MaximumDepthMillimeters = 20d;

    /// <summary>Builds a request bound to stable ids, the current revision, and the approval the operation needs.</summary>
    public static TextModellingRequest For(
        TextModellingOperation operation,
        JewelleryText text,
        TextPlacement placement,
        double depthMillimeters,
        string documentId,
        string designId,
        string componentId,
        string documentRevision,
        string? hostComponentId = null,
        string? approvalId = null,
        NameplateSpecification? nameplate = null,
        double flatteningToleranceMillimeters = 0.01d) =>
        new(operation, text, placement, depthMillimeters, documentId, designId, componentId, documentRevision,
            hostComponentId, approvalId, nameplate, flatteningToleranceMillimeters);

    /// <summary>
    /// Whether this operation changes geometry the user already has.
    ///
    /// Engraving and embossing are destructive; creating something new is not. The distinction decides whether a request is
    /// allowed to leave the application at all without an approval id, so it is a property rather than a caller's opinion.
    /// </summary>
    public bool RequiresApproval => Operation is TextModellingOperation.Engrave or TextModellingOperation.Emboss;

    /// <summary>Whether the operation acts on an existing body rather than creating a new one.</summary>
    public bool RequiresHost => RequiresApproval;

    /// <summary>Cheap structural validation performed before the payload reaches the host.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(TextModellingOperation), Operation))
            return "The text operation is unsupported.";
        if (Text is null) return "A text operation requires text to set.";
        if (Placement is null) return "A text operation requires a placement.";
        if ((DocumentId is null || string.IsNullOrWhiteSpace(DocumentId))) return "A document id is required.";
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId))) return "A design id is required.";
        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId))) return "A component id is required.";

        if (double.IsNaN(DepthMillimeters) || double.IsInfinity(DepthMillimeters) ||
            DepthMillimeters < TextSolidBuilder.MinimumReliefMillimeters || DepthMillimeters > MaximumDepthMillimeters)
            return $"A relief depth must be within [{TextSolidBuilder.MinimumReliefMillimeters}, {MaximumDepthMillimeters}] mm.";
        if (double.IsNaN(FlatteningToleranceMillimeters) || double.IsInfinity(FlatteningToleranceMillimeters) ||
            FlatteningToleranceMillimeters < 0.0005d || FlatteningToleranceMillimeters > 0.5d)
            return "A flattening tolerance must be within [0.0005, 0.5] mm.";

        if (RequiresHost)
        {
            if ((HostComponentId is null || string.IsNullOrWhiteSpace(HostComponentId)))
                return "Engraving and embossing require the component they act on.";
            if (string.Equals(HostComponentId, ComponentId, StringComparison.OrdinalIgnoreCase))
                return "A text operation cannot engrave a component into itself.";
        }

        // 64 hex characters, the same approval shape the other privileged operations use.
        if (RequiresApproval)
        {
            if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)) || ApprovalId.Length != 64)
                return "This operation changes existing geometry and requires a 64-character approval id.";
            foreach (var character in ApprovalId)
                if (!Uri.IsHexDigit(character)) return "The approval id must be hexadecimal.";
        }

        if (Operation == TextModellingOperation.CreateNameplate && Nameplate is null)
            return "A nameplate operation requires a nameplate specification.";

        return null;
    }
}

/// <summary>
/// One created Rhino object, keyed by the stable text part id so a link survives a rebuild.
///
/// The object id is a real Rhino id, not a name: the workspace selects and highlights by it, so a user clicking a letter in
/// the list highlights that letter in the model.
/// </summary>
public sealed record TextHostObject(
    string UserStringKey,
    Guid ObjectId,
    string PartLabel,
    bool IsClosedSolid,
    double VolumeCubicMillimeters);

/// <summary>
/// Result of a text operation: the host's object ids, the diagnostics, and whether the model survived a failure.
///
/// <see cref="PreviousModelPreserved"/> is the field that makes a failed engraving safe to reason about. When it is false the
/// caller must not offer a retry until a human has looked at the document.
/// </summary>
public sealed record TextModellingResult(
    bool Succeeded,
    string ComponentId,
    int Revision,
    IReadOnlyList<TextHostObject> Objects,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string? FailureCode,
    string? SubstitutedFont = null,
    bool PreviousModelPreserved = true,
    TextLayout? Layout = null)
{
    public static TextModellingResult Failure(string componentId, int revision, string code, string message,
        bool previousModelPreserved = true) =>
        new(false, componentId, revision, Array.Empty<TextHostObject>(), null,
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) }, code,
            null, previousModelPreserved, null);

    /// <summary>True when the host could not confirm whether the operation landed — never retried automatically.</summary>
    public bool OutcomeUncertain =>
        !Succeeded && string.Equals(FailureCode, "ipc.transport.uncertain", StringComparison.Ordinal);

    /// <summary>
    /// True when the operator must be told the lettering is not in the typeface they chose. A design set in a substitute is
    /// a different design, so this is surfaced rather than logged.
    /// </summary>
    public bool WasFontSubstituted => !(SubstitutedFont is null || string.IsNullOrWhiteSpace(SubstitutedFont));
}
