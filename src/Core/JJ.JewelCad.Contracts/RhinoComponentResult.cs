namespace JJ.JewelCad.Contracts;

/// <summary>
/// One object the host created or found for a component.
///
/// <see cref="UserStringKey"/> is the whole point: it is the only stable link between a design's component id and a
/// Rhino object id that survives a save and reopen. Without it, "regenerate this component" is a guess.
/// </summary>
public sealed record RhinoComponentObject(
    string UserStringKey,
    string InstanceId,
    string ComponentId,
    Guid ObjectId,
    string PartLabel,
    string GeometryKind,
    double VolumeCubicMillimeters,
    bool IsClosedSolid);

/// <summary>
/// The result of a component-library operation.
///
/// Three invariants are enforced here rather than in the host, so a host bug becomes a rejected payload rather than a
/// misleading UI:
///
///  * A refused result may not claim objects. Otherwise a failure could show a list of objects that were never made.
///  * A created result must have at least one object, because "created nothing" is not a creation.
///  * A result that says it is showing previous geometry must name the version still on screen, and a result that is
///    not showing previous geometry must not claim to.
/// </summary>
public sealed record RhinoComponentResult(
    string DesignId,
    string ComponentId,
    string? InstanceId,
    bool Succeeded,
    RhinoComponentResultKind Kind,
    IReadOnlyList<RhinoComponentObject>? Objects = null,
    IReadOnlyList<RhinoValidationIssueDto>? Warnings = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    string? DocumentRevision = null,
    int? RecoveredFromVersion = null,
    bool IsShowingPreviousGeometry = false,
    double TotalVolumeCubicMillimeters = 0d,
    int AssemblyNodeCount = 0)
{
    public const int MaximumObjects = 256;

    /// <summary>The result of an operation that could not even be attempted.</summary>
    public static RhinoComponentResult Refused(string designId, string componentId, string? instanceId, string code,
        string message) =>
        new(designId, componentId, instanceId, false, RhinoComponentResultKind.Refused,
            Array.Empty<RhinoComponentObject>(),
            new[] { new RhinoValidationIssueDto(code, message, RhinoValidationSeverity.Error) },
            code, message, null, null, false, 0d, 0);

    /// <summary>True when the host could not confirm whether the operation landed. Never retried automatically.</summary>
    public bool OutcomeUncertain =>
        !Succeeded && string.Equals(ErrorCode, "component.operation.state_uncertain", StringComparison.Ordinal);

    public int ErrorCount =>
        (Warnings ?? Array.Empty<RhinoValidationIssueDto>())
        .Count(issue => issue.Severity == RhinoValidationSeverity.Error);

    public int WarningCount =>
        (Warnings ?? Array.Empty<RhinoValidationIssueDto>())
        .Count(issue => issue.Severity == RhinoValidationSeverity.Warning);

    /// <summary>
    /// Checks the result is self-consistent. The host calls this before returning, and the client calls it after
    /// receiving, so a host that misrepresents what it did is caught on both sides.
    /// </summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoComponentResultKind), Kind))
            return "The component result kind is unsupported.";
        if ((DesignId is null || string.IsNullOrWhiteSpace(DesignId))) return "A component result requires a design id.";
        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId))) return "A component result requires a component id.";

        var objects = Objects ?? Array.Empty<RhinoComponentObject>();
        if (objects.Count > MaximumObjects)
            return $"A component result may carry at most {MaximumObjects} objects.";

        if (Kind == RhinoComponentResultKind.Refused && objects.Count > 0)
            return "A refused component result must not claim any objects.";
        if (Kind == RhinoComponentResultKind.Created && objects.Count == 0)
            return "A created component result must carry at least one object.";
        if (Succeeded && Kind == RhinoComponentResultKind.Refused)
            return "A refused component result cannot be a success.";
        if (!Succeeded && (ErrorCode is null || string.IsNullOrWhiteSpace(ErrorCode)))
            return "A failed component result must carry an error code.";

        if (IsShowingPreviousGeometry)
        {
            if (RecoveredFromVersion is null)
                return "A result showing previous geometry must name the version still in the document.";
            if (Succeeded)
                return "A result showing previous geometry cannot claim success; the edit did not land.";
        }
        else if (RecoveredFromVersion is not null)
        {
            return "A result naming a recovered version must say it is showing previous geometry.";
        }

        foreach (var item in objects)
        {
            if (item is null) return "A component result contains a null object.";
            if (item.ObjectId == Guid.Empty) return $"Component object '{item.InstanceId}' has an empty id.";
            if ((item.UserStringKey is null || string.IsNullOrWhiteSpace(item.UserStringKey)))
                return $"Component object '{item.InstanceId}' has no user-string key, so it could not be relinked.";
            if (double.IsNaN(item.VolumeCubicMillimeters) || double.IsInfinity(item.VolumeCubicMillimeters))
                return $"Component object '{item.InstanceId}' reports a non-finite volume.";
            if (item.VolumeCubicMillimeters < 0d)
                return $"Component object '{item.InstanceId}' reports a negative volume.";
        }

        if (TotalVolumeCubicMillimeters < 0d || double.IsNaN(TotalVolumeCubicMillimeters) ||
            double.IsInfinity(TotalVolumeCubicMillimeters))
            return "A component result reports an invalid total volume.";

        // The total must be the sum of the parts. A host that computes one differently from the other is measuring
        // different geometry, and the UI showing a mismatch is worse than a refusal.
        var summed = objects.Sum(item => item.VolumeCubicMillimeters);
        if (Math.Abs(summed - TotalVolumeCubicMillimeters) > Math.Max(1e-3d, summed * 1e-6d))
            return $"The total volume {TotalVolumeCubicMillimeters:0.###} mm3 does not match the sum of the " +
                   $"objects ({summed:0.###} mm3).";

        return null;
    }
}
