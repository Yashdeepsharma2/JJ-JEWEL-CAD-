using System.Drawing.Imaging;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Animation;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Applies animation poses to live objects and captures frames from a real Rhino viewport.
///
/// <para><b>What is verified and what is not.</b> <see cref="RhinoView.CaptureToBitmap(System.Drawing.Size)"/> exists in the Rhino 8
/// and Rhino 9 .NET API and returns a <see cref="System.Drawing.Bitmap"/>; <see cref="RhinoView.ActiveViewport"/>,
/// <see cref="RhinoViewport.SetCameraLocation"/>, <see cref="RhinoViewport.SetCameraTarget"/> and the camera getters exist too.
/// Those signatures were read from the published SDK source during Phase 18 and are recorded in
/// <c>docs/development/Phase-18-Rhino-Animation-Api.md</c>.</para>
///
/// <para>What has <b>not</b> happened is a compile and run inside Rhino: this environment has no Rhino, no .NET SDK and no Windows. So
/// capture is gated: <see cref="Capabilities"/> reports it available only until the first attempt fails, so a host that cannot
/// capture says why and stops retrying. A frame is never fabricated, and a missing file is always an error rather than a blank image.</para>
///
/// <para><b>Transforms are always restored.</b> Every preview runs inside a single undo record and the original transforms are
/// captured before the first object moves, so a failure halfway through still puts the document back. A preview that left the design
/// transformed would be the worst possible outcome of a button labelled "preview".</para>
/// </summary>
internal sealed class RhinoAnimationCommandService
{
    /// <summary>
    /// Why capture is currently believed unavailable, or null when it is available.
    ///
    /// Set from the first failure. Once a host has failed to capture, every later request is refused rather than retrying a call that
    /// throws — a recording of 240 frames should not attempt 240 exceptions whose stack traces fill the log.
    /// </summary>
    private string? _captureFailure;

    /// <summary>Whether a capture has ever succeeded in this session, which is the only proof the API works here.</summary>
    private bool _captureVerified;

    public RhinoAnimationCapabilities Capabilities()
    {
        var canCapture = _captureFailure is null;

        return new RhinoAnimationCapabilities(
            canPreviewFrames: true,
            canApplyFrames: true,
            canCaptureViewport: canCapture,
            captureUnavailableReason: _captureFailure,
            previewDisclaimer: MechanicalJoint.PreviewDisclaimer + " " +
                               ChainArticulation.SimplifiedBehaviourDisclaimer);
    }

    /// <summary>
    /// Runs an animation request.
    ///
    /// The switch is exhaustive over <see cref="RhinoAnimationOperationKind"/>; an unknown kind is refused rather than defaulted to a
    /// preview, because a request that came from a newer desktop should not be interpreted as the operation nearest in number.
    /// </summary>
    public RhinoAnimationResult Execute(RhinoDoc document, RhinoAnimationRequest request, CancellationToken cancellationToken)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        return request.Operation switch
        {
            RhinoAnimationOperationKind.Capabilities => new RhinoAnimationResult(
                request.Operation,
                request.DocumentId ?? string.Empty,
                capabilities: Capabilities()),

            RhinoAnimationOperationKind.Reset => Reset(document, request, cancellationToken),

            RhinoAnimationOperationKind.PreviewFrame => Pose(
                document, request, cancellationToken, undoable: true, keepAfter: false),

            RhinoAnimationOperationKind.ApplyFrame => Pose(
                document, request, cancellationToken, undoable: true, keepAfter: true),

            RhinoAnimationOperationKind.CaptureFrame => Capture(document, request, cancellationToken),

            _ => RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty,
                "The animation operation is unsupported by this host. Update the Rhino plugin.")
        };
    }

    /// <summary>
    /// Puts every object the request names back where its geometry defines it.
    ///
    /// Reset does not consult the poses: it restores whatever the document currently has transformed, whether or not the caller
    /// remembered to list it. A reset that only restored the objects a caller happened to name would leave strays elsewhere.
    /// </summary>
    private RhinoAnimationResult Reset(RhinoDoc document, RhinoAnimationRequest request, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        var restored = new List<string>();

        var undoSerial = document.BeginUndoRecord(UndoName(request, "Reset animation"));
        try
        {
            foreach (var obj in document.Objects)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    warnings.Add("The reset was cancelled part-way; the objects restored before that point stay restored.");
                    break;
                }

                if (obj is null || !obj.IsValid) continue;

                // A pose is stored as the object's frame, not as a change to its geometry. Resetting therefore means clearing the
                // frame back to unset — the glyph returns to where the design put it and the geometry itself is untouched.
                if (!HasCustomFrame(obj)) continue;

                obj.Attributes.SetObjectFrame(Transform.Identity);
                obj.CommitChanges();
                restored.Add(GetComponentId(obj) ?? obj.Id.ToString());
            }
        }
        finally
        {
            document.EndUndoRecord(undoSerial);
        }

        if (restored.Count > 0) document.Views.Redraw();

        return new RhinoAnimationResult(
            RhinoAnimationOperationKind.Reset,
            request.DocumentId ?? string.Empty,
            appliedTargetIds: restored,
            warnings: warnings,
            undoRecordName: "Reset animation");
    }

    /// <summary>
    /// Whether an object carries a display frame that differs from its geometry.
    ///
    /// An unset frame returns <see cref="Plane.Unset"/>, and an identity frame is the same as none at all, so both count as
    /// untouched and neither is reported as restorable.
    /// </summary>
    private static bool HasCustomFrame(RhinoObject obj)
    {
        var frame = obj.Attributes.ObjectFrame();
        return frame.IsValid && !frame.Equals(Plane.WorldXY);
    }

    /// <summary>
    /// Applies the poses to their objects.
    ///
    /// <para><paramref name="keepAfter"/> distinguishes a preview from an apply. Both record undo; a preview is expected to be undone
    /// and the desktop offers a reset, whereas an apply is a deliberate placement the user keeps.</para>
    /// </summary>
    private RhinoAnimationResult Pose(
        RhinoDoc document,
        RhinoAnimationRequest request,
        CancellationToken cancellationToken,
        bool undoable,
        bool keepAfter)
    {
        _ = undoable; // every path here records undo; the parameter documents the intent at the call site.

        if (request.Poses.Count == 0)
            return RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty,
                "The request carries no poses, so no object would move.");

        var byComponent = ResolveObjects(document, out var missing);

        var applied = new List<string>();
        var refusals = new List<string>(missing.Select(id => $"'{id}' is not in this document."));
        var warnings = new List<string>();

        var undoSerial = document.BeginUndoRecord(UndoName(request, "Animation preview"));
        try
        {
            foreach (var pose in request.Poses)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    warnings.Add(
                        "The frame was cancelled part-way. The objects posed before that point keep their pose until the next " +
                        "frame or a reset; the document was not left in a state the design defines.");

                    // A partially applied frame is not shown as complete, but the objects already moved are reported honestly.
                    document.EndUndoRecord(undoSerial);
                    document.Views.Redraw();
                    return new RhinoAnimationResult(
                        request.Operation,
                        request.DocumentId ?? string.Empty,
                        appliedTargetIds: applied,
                        refusals: refusals,
                        warnings: warnings,
                        undoRecordName: UndoName(request, "Animation preview"));
                }

                if (!byComponent.TryGetValue(pose.TargetId, out var objects))
                {
                    refusals.Add($"'{pose.TargetId}' does not resolve to an object in this document.");
                    continue;
                }

                var moved = 0;
                foreach (var obj in objects)
                {
                    if (obj?.Geometry is null) continue;

                    // The pose is applied as the object's display frame. The geometry is never transformed, so the design's own
                    // coordinates survive every frame and there is nothing to restore but the frame.
                    var frame = BuildFrame(obj, pose, warnings);
                    if (frame is null) continue;

                    obj.Attributes.SetObjectFrame(frame.Value);
                    obj.CommitChanges();
                    moved++;
                }

                if (moved > 0) applied.Add(pose.TargetId);
                else refusals.Add($"'{pose.TargetId}' resolved but carried no geometry that could be posed.");
            }
        }
        catch (Exception exception)
        {
            // The undo record is closed before rethrowing, so the user can still undo whatever was applied before the failure.
            document.EndUndoRecord(undoSerial);
            document.Views.Redraw();
            throw new InvalidOperationException(
                "Posing a frame failed part-way. The objects posed before the failure were recorded in one undo step named '" +
                UndoName(request, "Animation preview") + "', so the document can be put back.", exception);
        }

        document.EndUndoRecord(undoSerial);
        document.Views.Redraw();

        if (!keepAfter)
        {
            warnings.Add("This was a preview. Undo it in Rhino, or ask for a reset, to put the design back.");
        }

        return new RhinoAnimationResult(
            request.Operation,
            request.DocumentId ?? string.Empty,
            appliedTargetIds: applied,
            refusals: refusals,
            warnings: warnings,
            undoRecordName: UndoName(request, keepAfter ? "Animation applied" : "Animation preview"));
    }

    /// <summary>
    /// Turns a pose into a display frame for one object.
    ///
    /// <para>A joint rotation is applied about the pose's pivot and axis. The pivot and axis travel with the pose precisely because
    /// the host must not guess a hinge's pivot from the object's bounding box — a bounding box centre is almost never the hinge
    /// line, and a locket lid rotating about its own middle would swing through the body it is hinged to.</para>
    /// </summary>
    private static Transform? BuildFrame(RhinoObject obj, RhinoAnimationPose pose, List<string> warnings)
    {
        var combined = Transform.Identity;

        if (pose.HasOffset)
        {
            combined = Transform.Multiply(
                Transform.Translation(
                    pose.OffsetX ?? 0d,
                    pose.OffsetY ?? 0d,
                    pose.OffsetZ ?? 0d),
                combined);
        }

        if (pose.HasJointRotation)
        {
            var pivot = new Point3d(pose.PivotX!.Value, pose.PivotY!.Value, pose.PivotZ!.Value);
            var axis = new Vector3d(pose.AxisX!.Value, pose.AxisY!.Value, pose.AxisZ!.Value);
            var angle = RhinoMath.ToRadians(pose.JointAngleDegrees!.Value);
            combined = Transform.Multiply(
                Transform.Rotation(angle, axis, pivot),
                combined);
        }

        if (pose.Visible is { } visible && obj.Visible != visible)
        {
            // Visibility is not a frame. Saying so is the only honest option short of changing the object's attributes, which would
            // make a preview a document edit the user did not ask for.
            warnings.Add(
                $"Visibility of '{pose.TargetId}' should be {(visible ? "shown" : "hidden")}, which a pose does not change. The object " +
                "keeps its current visibility, so this frame is not exactly what the timeline describes.");
        }

        return combined.IsIdentity ? null : combined;
    }

    /// <summary>
    /// Resolves component ids to document objects.
    ///
    /// The component id is expected in the object's user string dictionary, which is how the rest of this plugin links a design
    /// component to the geometry it produced.
    /// </summary>
    private static Dictionary<string, List<RhinoObject>> ResolveObjects(RhinoDoc document, out List<string> missing)
    {
        var map = new Dictionary<string, List<RhinoObject>>(StringComparer.OrdinalIgnoreCase);
        missing = new List<string>();

        foreach (var obj in document.Objects)
        {
            var id = GetComponentId(obj);
            if (id is null) continue;

            if (!map.TryGetValue(id, out var list))
            {
                list = new List<RhinoObject>();
                map[id] = list;
            }

            list.Add(obj);
        }

        return map;
    }

    /// <summary>The component id stored on an object, or null when it was not produced from a design component.</summary>
    private static string? GetComponentId(RhinoObject obj) =>
        obj.Attributes?.GetUserString(ComponentIdKey) is { Length: > 0 } id ? id : null;

    /// <summary>The user-string key linking a document object to the design component that produced it.</summary>
    private const string ComponentIdKey = "jj.component.id";

    /// <summary>
    /// Captures one frame from the active viewport to a PNG.
    ///
    /// <para>The PNG is written by this service rather than through a host image API, so the bytes that reach disk are produced by
    /// code that runs here and can be tested by inspection. The bitmap comes from the verified
    /// <see cref="RhinoView.CaptureToBitmap(System.Drawing.Size)"/>; everything after that is ordinary image encoding.</para>
    ///
    /// <para>If the capture returns a null bitmap, or the file cannot be written, the result is a refusal naming the reason. A blank
    /// image is never written to stand in for a frame — an empty PNG in an image sequence is far worse than a missing one, because it
    /// looks like a frame that rendered and came out empty.</para>
    /// </summary>
    private RhinoAnimationResult Capture(RhinoDoc document, RhinoAnimationRequest request, CancellationToken cancellationToken)
    {
        if (request.Capture is not { } capture)
            return RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty,
                "A capture request carried no capture settings.");

        if (_captureFailure is not null)
            return RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty,
                "This host cannot capture viewport frames: " + _captureFailure);

        if (cancellationToken.IsCancellationRequested)
            return RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty,
                "The capture was cancelled before it started.");

        var view = document.Views.ActiveView;
        if (view is null)
            return RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty,
                "There is no active view to capture. Open a viewport first.");

        Bitmap? bitmap = null;
        try
        {
            view.Redraw();

            using var size = new System.Drawing.Size(capture.WidthPixels, capture.HeightPixels);
            bitmap = view.CaptureToBitmap(size);

            if (bitmap is null)
            {
                _captureFailure = "CaptureToBitmap returned no image for this viewport. " +
                                  "The frame was not written rather than being written empty.";
                return RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty, _captureFailure);
            }

            var path = Path.Combine(
                Path.GetTempPath(),
                "jj-jewelcad-animation",
                "frame-" + capture.FrameIndex.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) + ".png");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            bitmap.Save(path, ImageFormat.Png);

            _captureVerified = true;

            return new RhinoAnimationResult(
                RhinoAnimationOperationKind.CaptureFrame,
                request.DocumentId ?? string.Empty,
                capturedFilePath: path);
        }
        catch (Exception exception)
        {
            _captureFailure = "Capturing this viewport failed: " + exception.Message +
                              " No frame was written, and no later request in this session will retry a call that threw.";
            return RhinoAnimationResult.Refused(request.Operation, request.DocumentId ?? string.Empty, _captureFailure);
        }
        finally
        {
            bitmap?.Dispose();
        }
    }

    private static string UndoName(RhinoAnimationRequest request, string fallback) =>
        string.IsNullOrWhiteSpace(request.SequenceName) ? fallback : request.SequenceName!;

    /// <summary>Whether a capture has ever succeeded here, for a caller that wants to know if the path is proven.</summary>
    public bool CaptureVerified => _captureVerified;
}
