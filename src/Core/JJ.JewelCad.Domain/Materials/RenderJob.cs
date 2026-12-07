using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// A render quality preset.
///
/// <para>The presets are named for what a user wants — a fast look, a catalogue image, a final — rather than for engine
/// internals. What each preset sets is a sample count and a resolution multiplier, and those numbers are
/// <b>interpretations</b>: the renderer decides how to spend them. A preset called "Final" does not promise a finished
/// image, it promises more samples than "Draft".</para>
/// </summary>
public enum RenderQuality
{
    Draft = 0,
    Standard = 1,
    High = 2,
    Final = 3
}

/// <summary>The image format a render is written as.</summary>
public enum RenderImageFormat
{
    Png = 0,
    Jpeg = 1
}

/// <summary>Where a render job is in its life.</summary>
public enum RenderJobState
{
    /// <summary>Created and validated, not started.</summary>
    Queued = 0,

    /// <summary>Submitted to the engine.</summary>
    Running = 1,

    /// <summary>Completed with an image.</summary>
    Succeeded = 2,

    /// <summary>Cancelled by the user. A cancellation is not a failure and must not be reported as one.</summary>
    Cancelled = 3,

    /// <summary>Failed. The failure reason is in the job.</summary>
    Failed = 4
}

/// <summary>
/// One render request: what to draw, how well, and where to put the result.
///
/// <para><b>What this type does not claim.</b> It describes a job. Whether a job can actually be executed depends on a render
/// engine whose API is not verifiable in this environment (see <c>Phase-17-RenderingApiVerification.md</c>). The domain models
/// the job so the UI, the persistence and the AI assistant can all reason about renders; the host adapter decides whether it
/// can honour one and refuses honestly when it cannot.</para>
/// </summary>
public sealed record RenderJob
{
    public const int MinimumDimensionPixels = 16;

    /// <summary>Above this the image is larger than any print this application serves and the memory cost is unbounded.</summary>
    public const int MaximumDimensionPixels = 16384;

    public const int MaximumSampleCount = 100_000;

    private RenderJob(
        string id,
        RenderQuality quality,
        int widthPixels,
        int heightPixels,
        int sampleCount,
        RenderImageFormat format,
        bool transparentBackground,
        int jpegQualityPercent,
        string sceneId,
        string? designVersion,
        RenderJobState state,
        string? failureReason,
        string? outputPath,
        DateTimeOffset createdAt)
    {
        Id = id;
        Quality = quality;
        WidthPixels = widthPixels;
        HeightPixels = heightPixels;
        SampleCount = sampleCount;
        Format = format;
        TransparentBackground = transparentBackground;
        JpegQualityPercent = jpegQualityPercent;
        SceneId = sceneId;
        DesignVersion = designVersion;
        State = state;
        FailureReason = failureReason;
        OutputPath = outputPath;
        CreatedAt = createdAt;
    }

    public string Id { get; private init; }
    public RenderQuality Quality { get; private init; }
    public int WidthPixels { get; private init; }
    public int HeightPixels { get; private init; }
    public int SampleCount { get; private init; }
    public RenderImageFormat Format { get; private init; }

    /// <summary>Whether the background is written as transparent alpha rather than a colour.</summary>
    public bool TransparentBackground { get; private init; }

    /// <summary>The JPEG compression quality, 1–100. Ignored for PNG, which is lossless.</summary>
    public int JpegQualityPercent { get; private init; }

    /// <summary>The presentation scene this job renders, which fixes camera, lighting and materials together.</summary>
    public string SceneId { get; private init; }

    /// <summary>
    /// The design version being rendered, so a produced image can be tied to the geometry that produced it.
    ///
    /// A render with no design version cannot be used as evidence of anything, because there is no way to know which model
    /// it depicts.
    /// </summary>
    public string? DesignVersion { get; private init; }

    public RenderJobState State { get; private init; }

    /// <summary>Why the job failed, when it did. Null for a successful or cancelled job.</summary>
    public string? FailureReason { get; private init; }

    /// <summary>Where the image was written, once it exists.</summary>
    public string? OutputPath { get; private init; }

    public DateTimeOffset CreatedAt { get; private init; }

    /// <summary>Total pixels, used for the memory estimate and the engine's resolution ceiling.</summary>
    public long TotalPixels => (long)WidthPixels * HeightPixels;

    public bool IsTerminal => State is RenderJobState.Succeeded or RenderJobState.Cancelled or RenderJobState.Failed;

    /// <summary>Whether the job produced an image that can be shown.</summary>
    public bool HasImage => State == RenderJobState.Succeeded && !(OutputPath is null || string.IsNullOrWhiteSpace(OutputPath));

    /// <summary>
    /// The samples per pixel implied by the quality preset and the image size.
    ///
    /// A large image needs fewer samples to look clean than a small one at the same physical print size, so the preset's base
    /// count is the starting point and this method reports what the job actually asks for. It is stated separately from
    /// <see cref="SampleCount"/> so a caller can see the relationship rather than a bare number.
    /// </summary>
    public string SampleExplanation => $"{Quality} asks for {SampleCount} samples per pixel over {WidthPixels}×{HeightPixels}.";

    /// <summary>
    /// A rough memory ceiling for the job in megabytes, so the UI can warn before a 16k render exhausts a 32-bit process.
    ///
    /// Estimated as RGBA at 8 bits per channel for the framebuffer plus the sample buffer the engine keeps, which is a
    /// deliberately crude model stated as such. It is not a measurement.
    /// </summary>
    public double EstimatedMemoryMegabytes
    {
        get
        {
            const double bytesPerPixelRGBA = 4d;
            // The framebuffer plus an accumulation buffer roughly the size of the image; a common shape for a progressive
            // renderer. Stated as an estimate, not a promise.
            var bytes = TotalPixels * bytesPerPixelRGBA * 2d;
            return bytes / (1024d * 1024d);
        }
    }

    public static RenderJob Create(
        string id,
        RenderQuality quality,
        int widthPixels,
        int heightPixels,
        RenderImageFormat format,
        string sceneId,
        int sampleCount = 0,
        bool transparentBackground = false,
        int jpegQualityPercent = 90,
        string? designVersion = null)
    {
        if (!Enum.IsDefined(typeof(RenderQuality), quality))
            throw new DomainValidationException("The render quality preset is unsupported.", nameof(quality));
        if (!Enum.IsDefined(typeof(RenderImageFormat), format))
            throw new DomainValidationException("The render image format is unsupported.", nameof(format));

        RequireDimension(widthPixels, nameof(widthPixels));
        RequireDimension(heightPixels, nameof(heightPixels));

        var samples = sampleCount > 0 ? sampleCount : SamplesFor(quality);
        if (samples > MaximumSampleCount)
            throw new DomainValidationException(
                $"A render asks for at most {MaximumSampleCount} samples per pixel; beyond that the time cost is unbounded and " +
                "the difference is invisible.",
                nameof(sampleCount));

        if (jpegQualityPercent is < 1 or > 100)
            throw new DomainValidationException("JPEG quality must be within [1, 100].", nameof(jpegQualityPercent));

        // PNG is lossless, so a JPEG quality on a PNG job is a setting that would be silently ignored. Refusing it stops a
        // user believing they had set the quality low to keep a file small.
        if (format == RenderImageFormat.Png && jpegQualityPercent != 90)
            throw new DomainValidationException(
                "A PNG render is lossless and ignores JPEG quality. Set the format to JPEG to control compression.",
                nameof(jpegQualityPercent));

        // An opaque JPEG cannot carry transparency: the format has no alpha channel. The engine would composite onto
        // something, and the user would get a white rectangle instead of the transparent background they asked for.
        if (format == RenderImageFormat.Jpeg && transparentBackground)
            throw new DomainValidationException(
                "A JPEG cannot hold a transparent background — the format has no alpha channel. Render a PNG, or use the " +
                "background colour the scene defines.",
                nameof(transparentBackground));

        return new RenderJob(
            ValidationFinding.Require(id, nameof(id), 120),
            quality,
            widthPixels,
            heightPixels,
            samples,
            format,
            transparentBackground,
            format == RenderImageFormat.Jpeg ? jpegQualityPercent : 90,
            ValidationFinding.Require(sceneId, nameof(sceneId), PresentationScene.MaximumIdLength),
            ValidationFinding.Optional(designVersion, 120, nameof(designVersion)),
            RenderJobState.Queued,
            failureReason: null,
            outputPath: null,
            DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// The base sample count for a quality preset.
    ///
    /// These are progressive, not absolute: the point is that Draft is quick and Final is slow, and that the relationship is
    /// monotonic so a user choosing Final genuinely gets more work done than Standard.
    /// </summary>
    public static int SamplesFor(RenderQuality quality) => quality switch
    {
        RenderQuality.Draft => 64,
        RenderQuality.Standard => 256,
        RenderQuality.High => 1024,
        RenderQuality.Final => 4096,
        _ => throw new DomainValidationException("The render quality preset is unsupported.", nameof(quality))
    };

    /// <summary>Marks the job as submitted.</summary>
    public RenderJob Started() => this with { State = RenderJobState.Running };

    /// <summary>Marks the job as completed with an image on disk.</summary>
    public RenderJob Completed(string outputPath)
    {
        if ((outputPath is null || string.IsNullOrWhiteSpace(outputPath)))
            throw new DomainValidationException(
                "A completed render must name the file it wrote. Claiming success without a file gives the UI nothing to show.",
                nameof(outputPath));

        return this with { State = RenderJobState.Succeeded, OutputPath = outputPath.Trim(), FailureReason = null };
    }

    /// <summary>
    /// Marks the job as cancelled.
    ///
    /// Kept distinct from failure because a user who pressed Cancel has not experienced an error, and reporting one makes them
    /// think the software is broken.
    /// </summary>
    public RenderJob Cancelled() => this with { State = RenderJobState.Cancelled, FailureReason = null };

    /// <summary>Marks the job as failed with a reason the user can act on.</summary>
    public RenderJob FailedBecause(string reason)
    {
        if ((reason is null || string.IsNullOrWhiteSpace(reason)))
            throw new DomainValidationException(
                "A failed render must state why. A failure with no reason cannot be fixed and looks like a bug.", nameof(reason));

        return this with { State = RenderJobState.Failed, FailureReason = reason.Trim() };
    }

    /// <summary>
    /// Checks this job against what an engine says it can do, without executing anything.
    ///
    /// Returns the problems rather than a boolean, so the UI can explain each one. An empty result means the job is
    /// <em>plausible</em> for this engine, not that it will succeed.
    /// </summary>
    public IReadOnlyList<string> IncompatibilitiesWith(RenderingCapabilities capabilities)
    {
        if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));

        var problems = new List<string>();

        if (WidthPixels > capabilities.MaximumResolutionPixels || HeightPixels > capabilities.MaximumResolutionPixels)
            problems.Add($"The requested {WidthPixels}×{HeightPixels} exceeds {capabilities.EngineName}'s " +
                         $"{capabilities.MaximumResolutionPixels} pixel limit.");

        if (TransparentBackground && !capabilities.SupportsTransparentBackground)
            problems.Add($"{capabilities.EngineName} cannot render a transparent background.");

        // An engine that cannot cancel is a real hazard at high sample counts: the user gets no way out of a twenty-minute
        // render except killing the application. Better to say so before it starts.
        if (!capabilities.CanCancel && SampleCount > SamplesFor(RenderQuality.Standard))
            problems.Add($"{capabilities.EngineName} cannot cancel a render in progress. At {SampleCount} samples, that cannot " +
                         "be interrupted once started.");

        if (capabilities.Limitation is { } limitation && capabilities.EngineId == "jj.engine.unverified")
            problems.Add(limitation);

        return problems.AsReadOnly();
    }

    private static void RequireDimension(int value, string parameter)
    {
        if (value < MinimumDimensionPixels || value > MaximumDimensionPixels)
            throw new DomainValidationException(
                $"A render dimension must be within [{MinimumDimensionPixels}, {MaximumDimensionPixels}] pixels.",
                parameter);
    }
}

/// <summary>
/// The images a design has been rendered to, and which design version each shows.
///
/// A render that cannot be tied to a version is not evidence of anything, so storing the association is the point of this
/// type rather than an afterthought.
/// </summary>
public sealed class RenderHistory
{
    public const int MaximumEntries = 500;

    private readonly List<RenderJob> _jobs = new();

    public RenderHistory(IEnumerable<RenderJob>? jobs = null)
    {
        if (jobs is null) return;

        foreach (var job in jobs)
        {
            if (job is null) continue;
            _jobs.Add(job);
            if (_jobs.Count > MaximumEntries)
                throw new DomainValidationException($"A render history holds at most {MaximumEntries} entries.", nameof(jobs));
        }
    }

    /// <summary>Every job, oldest first.</summary>
    public IReadOnlyList<RenderJob> All => _jobs.AsReadOnly();

    /// <summary>Adds a job, replacing any existing entry with the same id.</summary>
    public void Record(RenderJob job)
    {
        if (job is null) throw new ArgumentNullException(nameof(job));

        var index = _jobs.FindIndex(existing => string.Equals(existing.Id, job.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) _jobs[index] = job;
        else
        {
            if (_jobs.Count >= MaximumEntries) _jobs.RemoveAt(0);
            _jobs.Add(job);
        }
    }

    /// <summary>Renders that produced an image for a specific design version, newest first.</summary>
    public IReadOnlyList<RenderJob> ForDesignVersion(string designVersion)
    {
        if ((designVersion is null || string.IsNullOrWhiteSpace(designVersion))) return Array.Empty<RenderJob>();

        return Array.AsReadOnly(_jobs
            .Where(job => job.HasImage &&
                          string.Equals(job.DesignVersion, designVersion, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(job => job.CreatedAt)
            .ToArray());
    }

    /// <summary>The most recent successful render, or null.</summary>
    public RenderJob? LatestImage() =>
        _jobs.Where(job => job.HasImage).OrderByDescending(job => job.CreatedAt).FirstOrDefault();

    /// <summary>Jobs that failed, for a diagnostics view naming which reasons occurred.</summary>
    public IReadOnlyList<RenderJob> Failures() =>
        Array.AsReadOnly(_jobs.Where(job => job.State == RenderJobState.Failed).ToArray());
}
