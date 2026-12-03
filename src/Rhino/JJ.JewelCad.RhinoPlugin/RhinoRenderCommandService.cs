using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Materials;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// The render service: what Phase 17 can and cannot honestly do about producing an image.
///
/// <para><b>This service does not render.</b> That is the whole of its design, and it is deliberate rather than unfinished.</para>
///
/// <para>Task 8 asks for photorealistic rendering with progress, cancellation, transparent backgrounds and PNG/JPEG output. Those
/// need Rhino's render engine interface — <c>Rhino.Render</c>, the RDK content pipeline, <c>RenderWindow</c>, or the rendering
/// plug-in's own job control. Every one of those is compiled only when <c>RHINO_SDK</c> is defined, and the published binding
/// this environment can inspect defines <c>RHINO3DM_BUILD</c> instead. <c>RenderParams</c> does not appear in the published
/// source at all. The verification document §5 records each of these with the evidence.</para>
///
/// <para>So the choice is between two bad outcomes and one honest one. A fabricated renderer would produce an image that is not
/// from Rhino, attached to a design version, which is exactly the "mock success message" the brief forbids. A silent failure
/// would leave a user waiting for a picture that never arrives. This service takes the third option: it validates the job
/// fully, states precisely what it would need in order to run it, and refuses.</para>
///
/// <para><b>What is real here.</b> The job validation is complete and is worth having: an impossible job — a transparent JPEG,
/// a resolution beyond the engine's ceiling, a JPEG quality on a PNG — is refused with a reason before any rendering is
/// attempted. When a verified engine interface is available, <see cref="Execute"/> is the single method that changes.</para>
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
            "This build cannot start a render. Rhino's render engine interface was not verifiable from the environment this " +
            "was built in, so no image can be produced and none is claimed." +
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
