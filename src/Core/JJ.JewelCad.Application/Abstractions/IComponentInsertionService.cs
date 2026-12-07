using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>The component operations the application can ask the Rhino host to perform.</summary>
public enum ComponentInsertionOperation
{
    Insert = 0,
    Regenerate = 1,
    Remove = 2,
    Inspect = 3,

    /// <summary>Inserts several components as one structure. Carries <see cref="ComponentInsertionRequest.AssemblyNodes"/>
    /// and no single component id, which is why it is a separate member rather than a flag on <see cref="Insert"/>.</summary>
    InsertAssembly = 4
}

/// <summary>
/// One placed component inside an assembly request.
///
/// <see cref="ParentNodeId"/> is what makes nesting real: a child's offset is interpreted in its parent's frame by the
/// host, so moving a parent moves everything under it.
/// </summary>
public sealed record ComponentInsertionNode(
    string NodeId,
    string ComponentId,
    int ComponentVersion,
    double OffsetXMillimeters,
    double OffsetYMillimeters,
    double OffsetZMillimeters,
    double RotationXRadians,
    double RotationYRadians,
    double RotationZRadians,
    double Scale,
    string? ParentNodeId = null);

/// <summary>Where a component goes when it is inserted.</summary>
public enum ComponentInsertionPlacement
{
    Origin = 0,
    Point = 1,
    Plane = 2
}

/// <summary>
/// One component operation, bound to stable ids and the document revision it was built against.
///
/// The component is carried as an id and version rather than as a mesh. That is deliberate: the host resolves the
/// component from its own copy of the standard collection, so a mismatched client and plugin cannot insert different
/// geometry for the same id, and a large mesh never crosses the pipe.
/// </summary>
public sealed record ComponentInsertionRequest(
    ComponentInsertionOperation Operation,
    string DesignId,
    string ComponentId,
    int ComponentVersion,
    string ApprovalId,
    string DocumentId,
    string DocumentRevision,
    string? InstanceId = null,
    string? ComponentName = null,
    IReadOnlyDictionary<string, double>? ParameterValues = null,
    ComponentInsertionPlacement Placement = ComponentInsertionPlacement.Origin,
    double? PointX = null,
    double? PointY = null,
    double? PointZ = null,
    double? PlaneNormalX = null,
    double? PlaneNormalY = null,
    double? PlaneNormalZ = null,
    double? Scale = null,
    string? AssemblyName = null,
    IReadOnlyList<ComponentInsertionNode>? AssemblyNodes = null)
{
    /// <summary>True when the operation changes the document and needs a one-time approval.</summary>
    public static bool RequiresApproval(ComponentInsertionOperation operation) =>
        operation is ComponentInsertionOperation.Insert
            or ComponentInsertionOperation.Regenerate
            or ComponentInsertionOperation.Remove
            or ComponentInsertionOperation.InsertAssembly;

    /// <summary>
    /// Structural validation performed before anything reaches the host. A caller cannot skip this by constructing the
    /// record directly, because the transport calls it too.
    /// </summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(ComponentInsertionOperation), Operation))
            return "The component operation is unsupported.";
        if (!Enum.IsDefined(typeof(ComponentInsertionPlacement), Placement))
            return "The component placement is unsupported.";
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId))) return "A design id is required.";
        if (!(ComponentId is null || string.IsNullOrWhiteSpace(ComponentId)) && ComponentVersion < 1)
            return "A component version of at least 1 is required.";

        if (Operation == ComponentInsertionOperation.InsertAssembly)
        {
            if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId)))
                return "An assembly needs an assembly id.";
            if (AssemblyNodes is null || AssemblyNodes.Count == 0)
                return "An assembly needs at least one node.";
            if (AssemblyNodes.Count > 256) return "An assembly is limited to 256 nodes.";
            var nodeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in AssemblyNodes)
            {
                if ((node.NodeId is null || string.IsNullOrWhiteSpace(node.NodeId))) return "Every assembly node needs an id.";
                if (!nodeIds.Add(node.NodeId))
                    return $"Assembly node id '{node.NodeId}' appears more than once.";
                if ((node.ComponentId is null || string.IsNullOrWhiteSpace(node.ComponentId)))
                    return $"Assembly node '{node.NodeId}' has no component id.";
                if (node.Scale is <= 0d or > 100d)
                    return $"Assembly node '{node.NodeId}' has an unsupported scale.";
                if (node.ParentNodeId is { } parent && string.Equals(parent, node.NodeId, StringComparison.Ordinal))
                    return $"Assembly node '{node.NodeId}' cannot be its own parent.";
            }
            foreach (var node in AssemblyNodes)
            {
                if (node.ParentNodeId is { } parent && !nodeIds.Contains(parent))
                    return $"Assembly node '{node.NodeId}' names parent '{parent}', which is not in the assembly.";
            }
        }
        else if (AssemblyNodes is { Count: > 0 })
        {
            return "Only an assembly insert may carry assembly nodes.";
        }

        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId))) return "A component id is required.";
        if (ComponentVersion < 1) return "A component version of at least 1 is required.";
        if ((DocumentId is null || string.IsNullOrWhiteSpace(DocumentId))) return "A document id is required.";
        if ((DocumentRevision is null || string.IsNullOrWhiteSpace(DocumentRevision))) return "A document revision is required.";

        if (RequiresApproval(Operation))
        {
            if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)) || ApprovalId.Length != 64)
                return "A 64-character approval id is required for a component mutation.";
            foreach (var character in ApprovalId)
                if (!Uri.IsHexDigit(character)) return "The approval id must be hexadecimal.";
        }
        else if (!(ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)))
        {
            return "An inspection must not carry an approval id.";
        }

        if (Operation is ComponentInsertionOperation.Regenerate or ComponentInsertionOperation.Remove &&
            (InstanceId is null || string.IsNullOrWhiteSpace(InstanceId)))
            return "This operation needs the instance id of the component already in the document.";

        if (Placement == ComponentInsertionPlacement.Point && (PointX is null || PointY is null || PointZ is null))
            return "A point placement requires all three coordinates.";
        if (Placement == ComponentInsertionPlacement.Plane)
        {
            if (PlaneNormalX is null || PlaneNormalY is null || PlaneNormalZ is null)
                return "A plane placement requires a full normal.";
            var length = Math.Sqrt(
                PlaneNormalX.Value * PlaneNormalX.Value + PlaneNormalY.Value * PlaneNormalY.Value +
                PlaneNormalZ.Value * PlaneNormalZ.Value);
            if (double.IsNaN(length) || length < 1e-9d)
                return "The placement normal has no length.";
        }
        return null;
    }
}

/// <summary>One object the host created, keyed by component instance so links survive regeneration.</summary>
public sealed record ComponentHostObject(
    string UserStringKey,
    string InstanceId,
    string ComponentId,
    Guid ObjectId,
    string PartLabel,
    string GeometryKind,
    double VolumeCubicMillimeters,
    bool IsClosedSolid);

/// <summary>
/// The result of a component operation.
///
/// <see cref="RecoveredFromVersion"/> is the field that matters most. A failed regeneration leaves the previous objects
/// in the document on purpose, and a result that did not say so would let the UI imply the geometry changed when it did
/// not.
/// </summary>
public sealed record ComponentInsertionResult(
    bool Succeeded,
    string DesignId,
    string ComponentId,
    string? InstanceId,
    IReadOnlyList<ComponentHostObject> Objects,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string? FailureCode,
    double TotalVolumeCubicMillimeters,
    string? RecoveredFromVersion)
{
    public static ComponentInsertionResult Failure(string designId, string componentId, string? instanceId,
        string code, string message) =>
        new(false, designId, componentId, instanceId, Array.Empty<ComponentHostObject>(),
            new[] { new GeometryValidationIssue(code, Shorten(message), GeometryValidationSeverity.Error) },
            code, 0d, null);

    /// <summary>True when the host could not confirm whether the operation landed. Never retried automatically.</summary>
    public bool OutcomeUncertain => !Succeeded &&
                                    string.Equals(FailureCode, "component.operation.state_uncertain",
                                        StringComparison.Ordinal);

    /// <summary>True when the document still shows the previous version because the edit was refused.</summary>
    public bool IsShowingPreviousGeometry => RecoveredFromVersion is not null;

    public int ErrorCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error);

    public int WarningCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Warning);

    /// <summary>True when the host reported that its own Rhino refused the geometry the domain certified.</summary>
    public bool CarriesHostRejection => Issues.Any(issue =>
        issue.Code.StartsWith("component.geometry", StringComparison.Ordinal));

    private static string Shorten(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";
}

/// <summary>The transport the application uses to place library components in Rhino.</summary>
public interface IComponentInsertionService
{
    public Task<ComponentInsertionResult> ExecuteAsync(ComponentInsertionRequest request,
        CancellationToken cancellationToken);
}
