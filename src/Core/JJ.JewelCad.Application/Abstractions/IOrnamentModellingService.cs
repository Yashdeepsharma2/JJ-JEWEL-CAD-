using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>Executes validated, explicitly approved typed ornament operations against a live Rhino document.</summary>
public interface IOrnamentModellingService
{
    public Task<OrnamentModellingResult> ExecuteAsync(OrnamentModellingRequest request, CancellationToken cancellationToken);
}

/// <summary>What the application asks the host to do with an ornament.</summary>
public enum OrnamentModellingOperation
{
    Generate = 0,
    Regenerate = 1,
    Remove = 2
}

/// <summary>
/// A single ornament operation request. Carries the design and component identity plus the current document revision,
/// so the host can refuse a stale request instead of overwriting newer geometry.
/// </summary>
public sealed record OrnamentModellingRequest(
    OrnamentModellingOperation Operation,
    OrnamentComponent Component,
    string OrnamentId,
    string ApprovalId,
    string DocumentId,
    string DesignId,
    string ComponentId,
    string DocumentRevision,
    IReadOnlyList<OrnamentConnection> Connections)
{
    /// <summary>Builds a request bound to stable ids and the current document revision.</summary>
    public static OrnamentModellingRequest For(
        OrnamentModellingOperation operation,
        OrnamentComponent component,
        string approvalId,
        string documentId,
        string designId,
        string componentId,
        string documentRevision,
        IReadOnlyList<OrnamentConnection>? connections = null)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        return new OrnamentModellingRequest(operation, component, component.ComponentId, approvalId,
            documentId, designId, componentId, documentRevision, connections ?? Array.Empty<OrnamentConnection>());
    }

    /// <summary>Cheap structural validation performed before the payload reaches the host.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(OrnamentModellingOperation), Operation)) return "The ornament operation is unsupported.";
        if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)) || ApprovalId.Length != 64) return "A 64-character approval id is required.";
        foreach (var character in ApprovalId)
            if (!Uri.IsHexDigit(character)) return "The approval id must be hexadecimal.";
        if ((DocumentId is null || string.IsNullOrWhiteSpace(DocumentId))) return "A document id is required.";
        if ((OrnamentId is null || string.IsNullOrWhiteSpace(OrnamentId))) return "An ornament id is required.";
        if (Component is null) return "An ornament operation requires a component.";
        if (Operation != OrnamentModellingOperation.Remove && Component.Configuration is null)
            return "An ornament operation requires a configuration.";
        return null;
    }
}

/// <summary>One created Rhino object, keyed by the stable ornament id so links survive regeneration.</summary>
public sealed record OrnamentHostObject(string UserStringKey, Guid ObjectId, string PartLabel, double VolumeCubicMillimeters);

/// <summary>Result of an ornament operation: the geometry plus the host's object ids and diagnostics.</summary>
public sealed record OrnamentModellingResult(
    bool Succeeded,
    string OrnamentId,
    int Revision,
    IReadOnlyList<OrnamentHostObject> Objects,
    OrnamentGenerationResult? Geometry,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string? FailureCode)
{
    public static OrnamentModellingResult Failure(string ornamentId, int revision, string code, string message) =>
        new(false, ornamentId, revision, Array.Empty<OrnamentHostObject>(), null,
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) }, code);

    /// <summary>True when the host could not confirm whether the operation landed — never retried automatically.</summary>
    public bool OutcomeUncertain =>
        !Succeeded && string.Equals(FailureCode, "ornament.operation.state_uncertain", StringComparison.Ordinal);
}
