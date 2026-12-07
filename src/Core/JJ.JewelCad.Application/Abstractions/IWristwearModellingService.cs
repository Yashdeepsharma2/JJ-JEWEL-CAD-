using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>The wristwear operations the application can ask the Rhino host to perform.</summary>
public enum WristwearModellingOperation
{
    Generate = 0,
    Regenerate = 1,
    Remove = 2,
    Inspect = 3,

    /// <summary>A geometric opening sweep. Does not change the document.</summary>
    SimulateOpening = 4
}

/// <summary>
/// A single wristwear operation, bound to stable ids and the document revision it was built against.
///
/// The component is carried whole rather than as a parameter bag because the domain configuration is the only
/// thing the host is allowed to build from; a bag would let the UI and the host disagree about a default.
/// </summary>
public sealed record WristwearModellingRequest(
    WristwearModellingOperation Operation,
    WristwearComponent Component,
    string ApprovalId,
    string DocumentId,
    string DesignId,
    string DocumentRevision)
{
    public static WristwearModellingRequest For(
        WristwearModellingOperation operation,
        WristwearComponent component,
        string approvalId,
        string documentId,
        string designId,
        string documentRevision)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        return new WristwearModellingRequest(operation, component, approvalId, documentId, designId,
            documentRevision);
    }

    public string ComponentId => Component.ComponentId;

    /// <summary>Cheap structural validation performed before the payload reaches the host.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(WristwearModellingOperation), Operation))
            return "The wristwear operation is unsupported.";
        if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)) || ApprovalId.Length != 64)
            return "A 64-character approval id is required.";
        foreach (var character in ApprovalId)
            if (!Uri.IsHexDigit(character)) return "The approval id must be hexadecimal.";
        if ((DocumentId is null || string.IsNullOrWhiteSpace(DocumentId))) return "A document id is required.";
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId))) return "A design id is required.";
        if (Component is null) return "A wristwear operation requires a component.";
        if (Component.Configuration is null) return "A wristwear operation requires a configuration.";
        if (Operation == WristwearModellingOperation.SimulateOpening &&
            Component.Configuration is not HingeParameters)
            return "An opening simulation requires a hinge component.";
        return null;
    }
}

/// <summary>One created Rhino object, keyed by the stable component id so links survive regeneration.</summary>
public sealed record WristwearHostObject(
    string UserStringKey,
    Guid ObjectId,
    string PartLabel,
    string PartKind,
    double VolumeCubicMillimeters,
    bool IsCavity);

/// <summary>
/// Result of a wristwear operation: the host's object ids, the volumes and the diagnostics.
///
/// <see cref="RecoveredFromVersion"/> matters most. A failed regeneration leaves the previous solids in the
/// document on purpose; a result that says nothing would let the UI imply the geometry changed when it did not.
/// </summary>
public sealed record WristwearModellingResult(
    bool Succeeded,
    string DesignId,
    string ComponentId,
    int Revision,
    IReadOnlyList<WristwearHostObject> Objects,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string? FailureCode,
    double MetalVolumeCubicMillimeters,
    double CavityVolumeCubicMillimeters,
    int InstanceCount,
    string? RecoveredFromVersion)
{
    public static WristwearModellingResult Failure(string designId, string componentId, int revision,
        string code, string message) =>
        new(false, designId, componentId, revision, Array.Empty<WristwearHostObject>(),
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) }, code,
            0d, 0d, 0, null);

    /// <summary>True when the host could not confirm whether the operation landed - never retried automatically.</summary>
    public bool OutcomeUncertain =>
        !Succeeded && string.Equals(FailureCode, "wristwear.operation.state_uncertain", StringComparison.Ordinal);

    /// <summary>True when the objects in the document are the previous version, not a new one.</summary>
    public bool IsShowingPreviousGeometry => RecoveredFromVersion is not null;

    public int ErrorCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error);
    public int WarningCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Warning);

    /// <summary>
    /// True when the host passed through at least one of the limitation warnings. A result that quietly dropped
    /// "this is not a mechanical certification" has lost the disclaimer that makes the geometry honest, so the UI
    /// shows it regardless.
    /// </summary>
    public bool CarriesMechanicalLimitationDisclosure =>
        Issues.Any(issue => issue.Message.IndexOf("not a mechanical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            issue.Message.IndexOf("geometric", StringComparison.OrdinalIgnoreCase) >= 0);
}

/// <summary>The transport the application uses to place wristwear geometry in Rhino.</summary>
public interface IWristwearModellingService
{
    public Task<WristwearModellingResult> ExecuteAsync(WristwearModellingRequest request,
        CancellationToken cancellationToken);
}
