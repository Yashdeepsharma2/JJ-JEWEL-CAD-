using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Materials;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// The Phase 17 render job service: validates a <see cref="RenderJob"/> and refuses it.
///
/// <para><b>Correction (Phase 19).</b> This type's original premise — that no part of Rhino's rendering configuration was inspectable —
/// was superseded. <c>RhinoDoc.RenderSettings</c>, <c>RhinoDoc.Lights</c> and <c>ViewCapture</c> are all verified and are used by
/// <see cref="RhinoRenderSceneService"/>, which applies a studio scene and writes a real image. This type is retained because its job
/// validation is still correct and its refusal is still accurate for the one thing it names: a full render-engine job.</para>
///
/// <para><b>What it refuses, precisely.</b> Not "rendering". It refuses a <see cref="RenderJob"/> — a request for sample-counted engine
/// output with progress and cancellation — because no callable job-completion member exists in the inspected <c>Rhino.Render</c> surface.
/// What Phase 19 delivers instead is a viewport capture: the same geometry, materials and lights, rendered by the display pipeline at a
/// chosen resolution. The distinction is recorded rather than blurred, because a user told "render" and handed a viewport capture should be
/// told which one they have.</para>
///
/// <para><b>Why it still refuses rather than calling the capture path.</b> A <see cref="RenderJob"/> carries a sample count and a quality tier
/// that describe engine work. Silently satisfying it with a viewport capture would return an image that does not match the request it answered.
/// The capture path has its own request type, <c>RhinoRenderRequest</c>, which says what it will do.</para>
/// </summary>
internal sealed class RhinoRenderCommandService
{
    private readonly ILogger<RhinoRenderCommandService> _logger;

    public RhinoRenderCommandService(ILogger<RhinoRenderCommandService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// What this installation reports about rendering, which is the truth: no verified engine interface.
    ///
    /// Returned as a capability record rather than a boolean so the UI can disable the render button, show why, and enable it
    /// automatically when a host reports real capabilities.
    /// </summary>
    public static RenderingCapabilities Capabilities() => RenderingCapabilities.Unverified(
        "No verified Rhino render engine interface is available to this build. Rhino's render engine API (Rhino.Render, the " +
        "RDK content pipeline and RenderWindow) is compiled only into RhinoCommon and was not inspectable from this " +
        "environment, and RenderParams does not appear in McNeel's published source at all. Materials can be applied and will " +
        "display in a viewport; a render cannot be started until a plugin build against the real Rhino 8 SDK provides the " +
        "engine interface.");

    /// <summary>
    /// Attempts a render.
    ///
    /// Returns a refusal carrying every reason the job could not run. It never returns a successful result, and it never
    /// writes a file. A caller that receives a job from here has not been given a picture.
    /// </summary>
    public (RenderJob? Job, string? Error) Execute(RenderJob job, RenderingCapabilities capabilities)
    {
        if (job is null) throw new ArgumentNullException(nameof(job));
        if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));

        // Validation first, so a job that is impossible for any engine is reported as such rather than being blamed on the
        // missing engine interface.
        var problems = job.IncompatibilitiesWith(capabilities);

        var reason =
            "This build cannot start a render-engine job: no callable job-completion member exists in the inspected Rhino.Render " +
            "surface, so engine output cannot be driven and none is claimed. A viewport capture is available instead, through the " +
            "rendering workspace." +
            (problems.Count == 0
                ? string.Empty
                : " The requested job also has these problems: " + string.Join(" ", problems));

        _logger.LogWarning(new EventId(4502, "RenderUnavailable"),
            "A render of scene {SceneId} at {Width}x{Height} was refused: no verified engine interface.", job.SceneId,
            job.WidthPixels, job.HeightPixels);

        return (job.FailedBecause(reason), reason);
    }

    /// <summary>
    /// Describes what a verified engine would need to be able to do for this job to run, in the user's terms.
    ///
    /// This is shown in the UI beside a disabled Render button. It is the difference between "not implemented" and "here is
    /// precisely what is missing", and only the second is useful to someone deciding what to do next.
    /// </summary>
    public static string DescribeMissingCapability(RenderJob job)
    {
        if (job is null) throw new ArgumentNullException(nameof(job));

        var needs = new List<string>
        {
            "a way to start a render job and receive its completion",
            "progress reporting so the interface is not frozen"
        };

        if (job.SampleCount > RenderJob.SamplesFor(RenderQuality.Draft))
            needs.Add($"cancellation, because {job.SampleCount} samples cannot be abandoned otherwise");

        if (job.TransparentBackground)
            needs.Add("an alpha-capable output path");

        return "Rendering this job needs: " + string.Join("; ", needs) + ".";
    }
}
