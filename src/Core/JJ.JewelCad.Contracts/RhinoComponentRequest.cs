namespace JJ.JewelCad.Contracts;

/// <summary>One placed node of an assembly, as the wire sees it.</summary>
public sealed record RhinoAssemblyNode(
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
    IReadOnlyDictionary<string, double>? ParameterValues,
    string? ParentNodeId)
{
    public string? Validate()
    {
        if ((NodeId is null || string.IsNullOrWhiteSpace(NodeId))) return "An assembly node needs an id.";
        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId))) return $"Assembly node '{NodeId}' needs a component id.";
        if (ComponentVersion < 1) return $"Assembly node '{NodeId}' has an invalid component version.";
        if (!Finite(OffsetXMillimeters) || !Finite(OffsetYMillimeters) || !Finite(OffsetZMillimeters))
            return $"Assembly node '{NodeId}' has a non-finite offset.";
        if (!Finite(RotationXRadians) || !Finite(RotationYRadians) || !Finite(RotationZRadians))
            return $"Assembly node '{NodeId}' has a non-finite rotation.";
        if (!Finite(Scale) || Scale is < 0.01d or > 100d)
            return $"Assembly node '{NodeId}' has an unsupported scale.";
        if (ParameterValues is { Count: > 32 })
            return $"Assembly node '{NodeId}' declares too many parameter values.";
        return null;
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>
/// One component-library request, bound to stable ids, the document revision it was built against, and a one-time
/// approval where it mutates anything.
///
/// The shape mirrors the other typed operation families deliberately. The same three guards apply, for the same
/// reasons: a mutation needs a 64-hex one-time approval id, an inspection must not carry one, and the ids are validated
/// as hexadecimal here rather than trusted to the dispatcher.
/// </summary>
public sealed record RhinoComponentRequest(
    RhinoComponentOperationKind Operation,
    string DesignId,
    string ComponentId,
    string? InstanceId = null,
    string? ComponentName = null,
    int ComponentVersion = 1,
    string? LibraryComponentId = null,
    IReadOnlyDictionary<string, double>? ParameterValues = null,
    RhinoComponentPlacement Placement = RhinoComponentPlacement.Origin,
    double? PointX = null,
    double? PointY = null,
    double? PointZ = null,
    double? PlaneNormalX = null,
    double? PlaneNormalY = null,
    double? PlaneNormalZ = null,
    double? RotationZRadians = null,
    double? Scale = null,
    IReadOnlyList<RhinoAssemblyNode>? AssemblyNodes = null,
    string? AssemblyName = null,
    string? ApprovalId = null)
{
    /// <summary>True when the operation changes the document and therefore needs an approval id.</summary>
    public static bool RequiresApproval(RhinoComponentOperationKind operation) =>
        operation is RhinoComponentOperationKind.InsertComponent
            or RhinoComponentOperationKind.RegenerateComponent
            or RhinoComponentOperationKind.RemoveComponent
            or RhinoComponentOperationKind.InsertAssembly;

    /// <summary>Structural validation performed before the payload is accepted by the host.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoComponentOperationKind), Operation))
            return "The component operation is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoComponentPlacement), Placement))
            return "The component placement mode is unsupported.";
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId)) || DesignId.Length > 80)
            return "A design id of at most 80 characters is required.";
        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId)) || ComponentId.Length > 80)
            return "A component id of at most 80 characters is required.";
        if (ComponentVersion < 1 || ComponentVersion > 100_000)
            return "The component version is out of range.";

        if (RequiresApproval(Operation))
        {
            if ((ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)) || ApprovalId.Length != 64)
                return "A 64-character approval id is required for a component mutation.";
            foreach (var character in ApprovalId)
                if (!Uri.IsHexDigit(character))
                    return "The approval id must be hexadecimal.";
        }
        else if (!(ApprovalId is null || string.IsNullOrWhiteSpace(ApprovalId)))
        {
            // The mirror of the mutation rule. An inspection that carries an approval is either a bug or an attempt to
            // get a rejection approved, and both are worth refusing explicitly.
            return "An inspection request must not carry an approval id.";
        }

        if (ParameterValues is { Count: > 32 })
            return "A component may carry at most 32 parameter values.";
        if (ParameterValues is not null)
        {
            foreach (var pair in ParameterValues)
            {
                if ((pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || pair.Key.Length > 100)
                    return "A component parameter name is invalid.";
                if (double.IsNaN(pair.Value) || double.IsInfinity(pair.Value))
                    return $"Parameter '{pair.Key}' is not a finite number.";
            }
        }

        if (Scale is { } scale && (double.IsNaN(scale) || double.IsInfinity(scale) || scale is < 0.01d or > 100d))
            return "A component scale must be between 0.01 and 100.";

        if (Placement == RhinoComponentPlacement.Point &&
            (PointX is null || PointY is null || PointZ is null))
            return "A point placement requires all three coordinates.";
        if (PointX is { } px && (double.IsNaN(px) || double.IsInfinity(px)))
            return "The placement point is not finite.";
        if (PointY is { } py && (double.IsNaN(py) || double.IsInfinity(py)))
            return "The placement point is not finite.";
        if (PointZ is { } pz && (double.IsNaN(pz) || double.IsInfinity(pz)))
            return "The placement point is not finite.";

        if (Placement == RhinoComponentPlacement.Plane)
        {
            if (PlaneNormalX is null || PlaneNormalY is null || PlaneNormalZ is null)
                return "A plane placement requires a full normal.";
            var length = Math.Sqrt(
                PlaneNormalX.Value * PlaneNormalX.Value + PlaneNormalY.Value * PlaneNormalY.Value +
                PlaneNormalZ.Value * PlaneNormalZ.Value);
            if (double.IsNaN(length) || double.IsInfinity(length) || length < 1e-9d)
                return "The placement plane normal has no length.";
        }

        if (Operation == RhinoComponentOperationKind.InsertAssembly)
        {
            if (AssemblyNodes is null || AssemblyNodes.Count == 0)
                return "An assembly insert requires at least one node.";
            if (AssemblyNodes.Count > 256)
                return "An assembly may contain at most 256 nodes.";
            foreach (var node in AssemblyNodes)
            {
                var nodeError = node?.Validate();
                if (nodeError is not null) return nodeError;
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in AssemblyNodes)
                if (!ids.Add(node.NodeId)) return $"Assembly node id '{node.NodeId}' appears twice.";
        }
        else if (AssemblyNodes is { Count: > 0 })
        {
            return "Only an assembly insert may carry assembly nodes.";
        }

        if (Operation == RhinoComponentOperationKind.RegenerateComponent &&
            (InstanceId is null || string.IsNullOrWhiteSpace(InstanceId)))
            return "A regeneration requires the instance id of the component to rebuild.";

        if (Operation == RhinoComponentOperationKind.RemoveComponent && (InstanceId is null || string.IsNullOrWhiteSpace(InstanceId)))
            return "A removal requires the instance id of the component to remove.";

        return null;
    }
}
