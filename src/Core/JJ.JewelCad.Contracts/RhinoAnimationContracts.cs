namespace JJ.JewelCad.Contracts;

/// <summary>What an animation request asks the host to do.</summary>
public enum RhinoAnimationOperationKind
{
    /// <summary>
    /// Pose the document at a frame and leave it there, so the user can see one instant.
    ///
    /// Restorable: the host records the transforms it applied and can undo them as one step.
    /// </summary>
    PreviewFrame = 0,

    /// <summary>
    /// Apply a frame's transforms and keep them, as an explicit user action.
    ///
    /// Distinct from a preview because a preview is expected to be undone and an apply is not.
    /// </summary>
    ApplyFrame = 1,

    /// <summary>Put every animated object back where the design has it.</summary>
    Reset = 2,

    /// <summary>Capture one frame from the viewport to a file.</summary>
    CaptureFrame = 3,

    /// <summary>Report what this host can do, so the desktop can disable what it cannot.</summary>
    Capabilities = 4
}

/// <summary>
/// One object's pose at a frame.
///
/// <para>The desktop evaluates the timeline and sends resolved numbers; the host does not interpret a timeline. That keeps the
/// evaluator in one place — the side that also drives the preview — so the frame the host shows is the frame the export writes.</para>
/// </summary>
public sealed record RhinoAnimationPose
{
    public const int MaximumTargets = 2000;

    /// <summary>The design component this pose is for, which is how the host finds the objects.</summary>
    public string TargetId { get; }

    /// <summary>A translation offset in millimetres, or null when the timeline does not animate position.</summary>
    public double? OffsetX { get; }
    public double? OffsetY { get; }
    public double? OffsetZ { get; }

    /// <summary>A joint rotation in degrees about the joint's own axis, or null when this pose is not a joint.</summary>
    public double? JointAngleDegrees { get; }

    /// <summary>The joint's pivot in the document's coordinates, or null when this pose is not a joint.</summary>
    public double? PivotX { get; }
    public double? PivotY { get; }
    public double? PivotZ { get; }

    /// <summary>The joint's rotation axis, or null when this pose is not a joint.</summary>
    public double? AxisX { get; }
    public double? AxisY { get; }
    public double? AxisZ { get; }

    /// <summary>Whether the object should be visible, or null when visibility is not animated.</summary>
    public bool? Visible { get; }

    public RhinoAnimationPose(
        string targetId,
        double? offsetX = null,
        double? offsetY = null,
        double? offsetZ = null,
        double? jointAngleDegrees = null,
        double? pivotX = null,
        double? pivotY = null,
        double? pivotZ = null,
        double? axisX = null,
        double? axisY = null,
        double? axisZ = null,
        bool? visible = null)
    {
        if ((targetId is null || string.IsNullOrWhiteSpace(targetId)))
            throw new ArgumentException("An animation pose needs a target id.", nameof(targetId));

        TargetId = targetId.Trim();
        OffsetX = offsetX;
        OffsetY = offsetY;
        OffsetZ = offsetZ;
        JointAngleDegrees = jointAngleDegrees;
        PivotX = pivotX;
        PivotY = pivotY;
        PivotZ = pivotZ;
        AxisX = axisX;
        AxisY = axisY;
        AxisZ = axisZ;
        Visible = visible;

        Validate();
    }

    /// <summary>Whether this pose carries a translation.</summary>
    public bool HasOffset => OffsetX.HasValue || OffsetY.HasValue || OffsetZ.HasValue;

    /// <summary>Whether this pose carries a joint rotation.</summary>
    public bool HasJointRotation => JointAngleDegrees.HasValue;

    /// <summary>Whether this pose changes anything at all.</summary>
    public bool IsMeaningful => HasOffset || HasJointRotation || Visible.HasValue;

    /// <summary>
    /// Refuses a half-specified joint.
    ///
    /// A rotation with a pivot but no axis (or the reverse) is not a rotation. Catching it here means the host never has to guess,
    /// and a caller gets a message naming the missing part of the tuple.
    /// </summary>
    private void Validate()
    {
        var pivotParts = new[] { PivotX, PivotY, PivotZ };
        var axisParts = new[] { AxisX, AxisY, AxisZ };

        var pivotCount = pivotParts.Count(value => value.HasValue);
        var axisCount = axisParts.Count(value => value.HasValue);

        if (pivotCount > 0 && pivotCount < 3)
            throw new ArgumentException("A joint pivot needs all three coordinates.", nameof(PivotX));
        if (axisCount > 0 && axisCount < 3)
            throw new ArgumentException("A joint axis needs all three components.", nameof(AxisX));

        if (JointAngleDegrees.HasValue)
        {
            if (pivotCount != 3 || axisCount != 3)
                throw new ArgumentException(
                    "A joint rotation needs the angle, the pivot and the axis. Two of the three does not describe a rotation.",
                    nameof(JointAngleDegrees));

            if (double.IsNaN(JointAngleDegrees.Value) || double.IsInfinity(JointAngleDegrees.Value) ||
                JointAngleDegrees.Value < -360d || JointAngleDegrees.Value > 360d)
                throw new ArgumentOutOfRangeException(nameof(JointAngleDegrees),
                    "A joint angle must be finite and within [-360, 360] degrees.");

            var axisLength = Math.Sqrt((AxisX!.Value * AxisX.Value) + (AxisY!.Value * AxisY.Value) + (AxisZ!.Value * AxisZ.Value));
            if (axisLength < 1e-9)
                throw new ArgumentException("A joint axis needs a length; a zero vector has no direction.", nameof(AxisX));
        }

        foreach (var (name, value) in new[]
        {
            (nameof(OffsetX), OffsetX), (nameof(OffsetY), OffsetY), (nameof(OffsetZ), OffsetZ),
            (nameof(PivotX), PivotX), (nameof(PivotY), PivotY), (nameof(PivotZ), PivotZ),
            (nameof(AxisX), AxisX), (nameof(AxisY), AxisY), (nameof(AxisZ), AxisZ)
        })
        {
            if (value is { } number && (double.IsNaN(number) || double.IsInfinity(number)))
                throw new ArgumentException("An animation value must be finite.", name);
        }
    }
}

/// <summary>Where a captured frame goes and in what format.</summary>
public sealed record RhinoAnimationCapture
{
    public const int MinimumDimensionPixels = 16;
    public const int MaximumDimensionPixels = 16384;

    public int WidthPixels { get; }
    public int HeightPixels { get; }

    /// <summary>The frame index being captured, so a file name can be ordered and a sequence reasoned about.</summary>
    public int FrameIndex { get; }

    public RhinoAnimationCapture(int widthPixels, int heightPixels, int frameIndex)
    {
        if (widthPixels < MinimumDimensionPixels || widthPixels > MaximumDimensionPixels)
            throw new ArgumentOutOfRangeException(nameof(widthPixels),
                $"A capture width must be within [{MinimumDimensionPixels}, {MaximumDimensionPixels}] pixels.");
        if (heightPixels < MinimumDimensionPixels || heightPixels > MaximumDimensionPixels)
            throw new ArgumentOutOfRangeException(nameof(heightPixels),
                $"A capture height must be within [{MinimumDimensionPixels}, {MaximumDimensionPixels}] pixels.");
        if (frameIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(frameIndex), "A frame index cannot be negative.");

        WidthPixels = widthPixels;
        HeightPixels = heightPixels;
        FrameIndex = frameIndex;
    }
}

/// <summary>An animation request to the host.</summary>
public sealed record RhinoAnimationRequest
{
    public RhinoAnimationOperationKind Operation { get; }

    /// <summary>The document to act on. Required, for the same reason every other mutating operation requires it.</summary>
    public string? DocumentId { get; }

    /// <summary>The poses to apply, for a preview or an apply.</summary>
    public IReadOnlyList<RhinoAnimationPose> Poses { get; }

    /// <summary>The capture settings, for a capture request.</summary>
    public RhinoAnimationCapture? Capture { get; }

    /// <summary>A name for a sequence, recorded on the undo record so a user can find it in Rhino's undo list.</summary>
    public string? SequenceName { get; }

    public RhinoAnimationRequest(
        RhinoAnimationOperationKind operation,
        string? documentId = null,
        IReadOnlyList<RhinoAnimationPose>? poses = null,
        RhinoAnimationCapture? capture = null,
        string? sequenceName = null)
    {
        Operation = operation;
        DocumentId = (documentId is null || string.IsNullOrWhiteSpace(documentId)) ? null : documentId.Trim();
        Poses = poses ?? Array.Empty<RhinoAnimationPose>();
        Capture = capture;
        SequenceName = (sequenceName is null || string.IsNullOrWhiteSpace(sequenceName)) ? null : sequenceName.Trim();

        Validate();
    }

    /// <summary>Whether this operation changes the document and therefore needs one.</summary>
    public bool RequiresDocument => Operation != RhinoAnimationOperationKind.Capabilities;

    /// <summary>Whether this operation changes the document's transforms.</summary>
    public bool ChangesTransforms =>
        Operation is RhinoAnimationOperationKind.PreviewFrame or RhinoAnimationOperationKind.ApplyFrame
            or RhinoAnimationOperationKind.Reset;

    private void Validate()
    {
        if (RequiresDocument && DocumentId is null)
            throw new ArgumentException(
                "This animation operation needs a document id. Without one the host cannot know which document to act on.",
                nameof(DocumentId));

        if (Poses.Count > RhinoAnimationPose.MaximumTargets)
            throw new ArgumentException(
                $"An animation request carries at most {RhinoAnimationPose.MaximumTargets} poses.",
                nameof(Poses));

        var duplicate = Poses.GroupBy(pose => pose.TargetId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException(
                $"Two poses target '{duplicate.Key}'. The object would take whichever the host applied last.",
                nameof(Poses));

        switch (Operation)
        {
            case RhinoAnimationOperationKind.PreviewFrame:
            case RhinoAnimationOperationKind.ApplyFrame:
                if (Poses.Count == 0)
                    throw new ArgumentException(
                        "A frame operation needs at least one pose. With none there is nothing to show and the user would see " +
                        "nothing change.",
                        nameof(Poses));
                if (Capture is not null)
                    throw new ArgumentException("A frame operation does not capture; use a capture request.", nameof(Capture));
                break;

            case RhinoAnimationOperationKind.Reset:
                // Reset intentionally ignores poses: it restores everything the design defines, whether or not the caller listed it.
                break;

            case RhinoAnimationOperationKind.CaptureFrame:
                if (Capture is null)
                    throw new ArgumentException(
                        "A capture request needs capture settings; without them there is no resolution to capture at.",
                        nameof(Capture));
                break;

            case RhinoAnimationOperationKind.Capabilities:
                if (Poses.Count > 0 || Capture is not null)
                    throw new ArgumentException(
                        "A capabilities request carries no poses and no capture; it only asks what the host can do.",
                        nameof(Poses));
                break;

            default:
                throw new ArgumentException("The animation operation is unsupported.", nameof(Operation));
        }
    }
}

/// <summary>
/// What a host reports it can do.
///
/// <para>Every animation operation is gated on this. The API is signature-verified and has never been executed here, so a host is
/// asked what it supports rather than assumed to support everything. A build that cannot capture says so, and the export path
/// disables itself instead of failing per frame.</para>
/// </summary>
public sealed record RhinoAnimationCapabilities
{
    public bool CanPreviewFrames { get; }
    public bool CanApplyFrames { get; }
    public bool CanCaptureViewport { get; }

    /// <summary>Why capture is unavailable, when it is. Never null when <see cref="CanCaptureViewport"/> is false.</summary>
    public string? CaptureUnavailableReason { get; }

    /// <summary>
    /// The disclaimer the desktop must show for any mechanical or chain sequence.
    ///
    /// Carried on the response rather than hard-coded in the UI so a host that has better information can say so, and so no screen
    /// can show an animation without the caveat that belongs with it.
    /// </summary>
    public string? PreviewDisclaimer { get; }

    public RhinoAnimationCapabilities(
        bool canPreviewFrames,
        bool canApplyFrames,
        bool canCaptureViewport,
        string? captureUnavailableReason = null,
        string? previewDisclaimer = null)
    {
        CanPreviewFrames = canPreviewFrames;
        CanApplyFrames = canApplyFrames;
        CanCaptureViewport = canCaptureViewport;
        CaptureUnavailableReason = (captureUnavailableReason is null || string.IsNullOrWhiteSpace(captureUnavailableReason))
            ? null
            : captureUnavailableReason.Trim();
        PreviewDisclaimer = (previewDisclaimer is null || string.IsNullOrWhiteSpace(previewDisclaimer)) ? null : previewDisclaimer.Trim();
    }

    /// <summary>
    /// Everything is unavailable, with the reason.
    ///
    /// Used by a host that has not verified its capture path. Refusing everything is a legitimate answer; silently pretending is not.
    /// </summary>
    public static RhinoAnimationCapabilities Unverified(string reason) =>
        new(false, false, false, reason);
}

/// <summary>
/// The result of an animation operation.
///
/// <para>Carries refusals per target rather than a single boolean, so a caller can report exactly what did not move and why. A
/// partial application is reported as partial: an animation that moved nine of ten objects is not a success.</para>
/// </summary>
public sealed record RhinoAnimationResult
{
    public RhinoAnimationOperationKind Operation { get; }
    public string DocumentId { get; }

    /// <summary>The targets the host actually moved, which is what the desktop shows as applied.</summary>
    public IReadOnlyList<string> AppliedTargetIds { get; }

    /// <summary>Targets that could not be resolved, with the reason.</summary>
    public IReadOnlyList<string> Refusals { get; }

    /// <summary>Non-fatal problems: a missing component, a restore that could not find an object.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The capabilities report, for a capabilities request.</summary>
    public RhinoAnimationCapabilities? Capabilities { get; }

    /// <summary>The file written, for a capture request, or null when nothing was written.</summary>
    public string? CapturedFilePath { get; }

    /// <summary>The undo record's name, so a user can find the preview in Rhino's undo list.</summary>
    public string? UndoRecordName { get; }

    public int AppliedCount => AppliedTargetIds.Count;

    /// <summary>Whether the operation did everything asked. A partial application is not complete.</summary>
    public bool IsComplete => Refusals.Count == 0;

    public RhinoAnimationResult(
        RhinoAnimationOperationKind operation,
        string documentId,
        IReadOnlyList<string>? appliedTargetIds = null,
        IReadOnlyList<string>? refusals = null,
        IReadOnlyList<string>? warnings = null,
        RhinoAnimationCapabilities? capabilities = null,
        string? capturedFilePath = null,
        string? undoRecordName = null)
    {
        Operation = operation;
        DocumentId = documentId ?? string.Empty;
        AppliedTargetIds = appliedTargetIds ?? Array.Empty<string>();
        Refusals = refusals ?? Array.Empty<string>();
        Warnings = warnings ?? Array.Empty<string>();
        Capabilities = capabilities;
        CapturedFilePath = (capturedFilePath is null || string.IsNullOrWhiteSpace(capturedFilePath)) ? null : capturedFilePath.Trim();
        UndoRecordName = (undoRecordName is null || string.IsNullOrWhiteSpace(undoRecordName)) ? null : undoRecordName.Trim();
    }

    /// <summary>
    /// A refusal that changed nothing.
    ///
    /// The only shape a failed operation takes, so a caller can never mistake an empty success for a refusal.
    /// </summary>
    public static RhinoAnimationResult Refused(
        RhinoAnimationOperationKind operation, string documentId, string reason) =>
        new(operation, documentId, refusals: new[] { reason });
}
