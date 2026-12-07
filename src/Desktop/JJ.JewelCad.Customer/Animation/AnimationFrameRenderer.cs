using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Animation;

namespace JJ.JewelCad.Customer.Animation;

/// <summary>How far a render has got.</summary>
public sealed record AnimationRenderProgress(
    int CompletedFrames,
    int TotalFrames,
    string CurrentTarget,
    string? LastFileWritten)
{
    public double Fraction => TotalFrames <= 0 ? 0d : Math.Min(1d, CompletedFrames / (double)TotalFrames);

    public int Percent => (int)Math.Round(Fraction * 100d, MidpointRounding.AwayFromZero);
}

/// <summary>The shape of a render failure, kept separate so a caller can show the reason and the frames that did get written.</summary>
public sealed record AnimationRenderFailure(string Reason, IReadOnlyList<string> FilesWritten);

/// <summary>The outcome of a render.</summary>
public sealed record AnimationRenderResult
{
    private AnimationRenderResult(bool succeeded, IReadOnlyList<string> files, string? failureReason)
    {
        Succeeded = succeeded;
        Files = files;
        FailureReason = failureReason;
    }

    public bool Succeeded { get; }
    public IReadOnlyList<string> Files { get; }

    /// <summary>Why the render did not finish, or null when it did.</summary>
    public string? FailureReason { get; }

    /// <summary>Whether the render produced files and then stopped, as distinct from producing nothing at all.</summary>
    public bool IsPartial => !Succeeded && Files.Count > 0;

    public static AnimationRenderResult Complete(IReadOnlyList<string> files) => new(true, files, null);

    public static AnimationRenderResult Failed(string reason, IReadOnlyList<string> files) =>
        new(false, files, reason);
}

/// <summary>
/// Renders a timeline to an image sequence by asking the host to capture each frame.
///
/// <para><b>What this produces.</b> A numbered sequence of PNG files, one per exported frame, written to a directory the user
/// chooses. That is the deliverable the brief asks for under "image sequence".</para>
///
/// <para><b>What this does not do, and will not claim to.</b> It does not write video. Phase 18 investigated the Rhino SDK for a video
/// API and found none: there is viewport capture, which produces images, and there is no frame-encoder or container writer in
/// RhinoCommon. Producing an MP4 would mean shipping a video encoder as an external dependency and proving it works, and that has
/// neither been added nor tested. So there is no video button. An image sequence plus a documented way to turn it into video with a
/// tool the user already has is honest; a button that writes a broken MP4 is not.</para>
///
/// <para><b>Frame numbering.</b> Files are numbered from the first exported frame's index, zero-padded to the width of the last index,
/// so a directory listing sorts into playback order without a natural-sort tool.</para>
/// </summary>
public sealed class AnimationFrameRenderer
{
    private readonly IRhinoAnimationGateway _gateway;

    public AnimationFrameRenderer(IRhinoAnimationGateway gateway)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
    }

    /// <summary>
    /// Renders the frames the timeline says to export.
    ///
    /// <para>Cancellation is cooperative and checked before every frame, so a cancel mid-render leaves the frames already written
    /// and reports exactly how many. Those files are real frames from the same sequence, not a corrupt partial file, so keeping them
    /// is correct — deleting a user's finished frames because they stopped early would be hostile.</para>
    ///
    /// <para><b>A missing frame stops the render.</b> A sequence with a hole in it would play as a stutter that looks like a
    /// performance problem rather than a missing file, so the first failure ends the render and reports which frame failed and
    /// which files survived.</para>
    /// </summary>
    public async Task<AnimationRenderResult> RenderAsync(
        AnimationTimeline timeline,
        string outputDirectory,
        int widthPixels,
        int heightPixels,
        IProgress<AnimationRenderProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));

        if (string.IsNullOrWhiteSpace(outputDirectory))
            return AnimationRenderResult.Failed("No output directory was chosen, so no frame could be written.", Array.Empty<string>());

        var preview = AnimationPlayback.ExportFrames(timeline);
        if (preview.Count == 0)
            return AnimationRenderResult.Failed(
                "The sequence has no frames to export. Add keyframes, or check that the timeline is not empty.", Array.Empty<string>());

        var capabilities = await _gateway.GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false);
        if (!capabilities.CanCaptureViewport)
            return AnimationRenderResult.Failed(
                "This Rhino session cannot capture viewport frames, so no image sequence can be produced. " +
                (capabilities.CaptureUnavailableReason ?? "The host did not say why."),
                Array.Empty<string>());

        Directory.CreateDirectory(outputDirectory);

        var digits = preview[^1].ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        var written = new List<string>(preview.Count);

        for (var index = 0; index < preview.Count; index++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return AnimationRenderResult.Failed(
                    $"The render was cancelled after {written.Count} of {preview.Count} frames. Those frames are complete and were " +
                    "kept; rendering again from the same frame continues the sequence.",
                    written);
            }

            var frame = preview[index];
            var target = Path.Combine(
                outputDirectory,
                "frame-" + frame.ToString("D" + digits.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    System.Globalization.CultureInfo.InvariantCulture) + ".png");

            progress?.Report(new AnimationRenderProgress(written.Count, preview.Count, target, written.Count > 0 ? written[^1] : null));

            var capture = new RhinoAnimationCapture(widthPixels, heightPixels, frame);

            RhinoAnimationResult result;
            try
            {
                result = await _gateway.CaptureFrameAsync(capture, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                return AnimationRenderResult.Failed(
                    $"Frame {frame} could not be captured: {exception.Message} The {written.Count} frames written before it are " +
                    "complete.",
                    written);
            }

            if (!result.IsComplete || result.CapturedFilePath is null)
            {
                var reason = result.Refusals.Count > 0
                    ? string.Join(" ", result.Refusals)
                    : "the host reported success but named no file";

                return AnimationRenderResult.Failed(
                    $"Frame {frame} was not written ({reason}). The sequence is incomplete, so the render stopped rather than " +
                    $"leaving a gap: {written.Count} frames were written.",
                    written);
            }

            // The host writes to its own temporary location; the sequence belongs where the user asked for it.
            try
            {
                File.Copy(result.CapturedFilePath, target, overwrite: true);
                written.Add(target);
            }
            catch (Exception exception)
            {
                return AnimationRenderResult.Failed(
                    $"The captured frame for frame {frame} could not be copied to '{target}': {exception.Message}. " +
                    $"{written.Count} frames were written.",
                    written);
            }

            progress?.Report(new AnimationRenderProgress(written.Count, preview.Count, target, written[^1]));
        }

        return AnimationRenderResult.Complete(written);
    }

    /// <summary>
    /// A note to show beside the export button, stating what will be produced and what will not.
    ///
    /// A constant so the wording cannot drift between the screen and the documentation, and so no screen can offer video without this
    /// being visibly contradicted.
    /// </summary>
    public const string ExportDescription =
        "Renders the sequence to numbered PNG files in the directory you choose, at the resolution you choose. " +
        "Video export is not available: Rhino's SDK captures images and has no video encoder, and this build has no tested encoder " +
        "of its own. To make a video, use any tool that reads a numbered image sequence.";
}

/// <summary>
/// The gateway the renderer needs, kept narrow so the renderer can be tested against a fake and so nothing in it can reach a
/// document directly.
/// </summary>
public interface IRhinoAnimationGateway
{
    public Task<RhinoAnimationCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken);

    public Task<RhinoAnimationResult> CaptureFrameAsync(RhinoAnimationCapture capture, CancellationToken cancellationToken);
}
