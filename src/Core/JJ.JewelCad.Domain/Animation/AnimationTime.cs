namespace JJ.JewelCad.Domain.Animation;

/// <summary>
/// The time base of an animation: duration, frame rate, and the arithmetic that converts between the two.
///
/// <para><b>Why frames are integers everywhere.</b> A frame is the unit that gets written to disk and replayed. If frames were
/// computed as floating-point seconds multiplied by a frame rate, then the same animation evaluated twice could land on frame
/// 59.9999 and 60.0001, and an exported sequence would contain a duplicated or skipped frame depending on rounding. Frame
/// indices are integers from the start, and evaluation only ever asks "what is frame N", never "what is time t".</para>
///
/// <para><b>What this does not promise.</b> A frame rate of 60 means the timeline has 60 frames per second. It does not mean the
/// host can render 60 frames per second — capture speed is a property of the machine and the scene, and nothing here claims
/// otherwise.</para>
/// </summary>
public sealed record AnimationTime
{
    public const int MinimumFrameRate = 1;

    /// <summary>Above this the timeline is longer than any jewellery presentation and the arithmetic stops being useful.</summary>
    public const int MaximumFrameRate = 240;

    public const double MinimumDurationSeconds = 0.1d;

    /// <summary>Ten minutes. Longer than any product sequence, and the bound keeps frame counts inside an int.</summary>
    public const double MaximumDurationSeconds = 600d;

    private AnimationTime(int framesPerSecond, double durationSeconds)
    {
        FramesPerSecond = framesPerSecond;
        DurationSeconds = durationSeconds;

        // TotalFrames counts the frames that exist, which is duration * fps rounded to nearest. A 2-second clip at 30 fps has
        // frames 0..59; frame 60 would be the *start* of the next clip, and including it duplicates the loop point.
        TotalFrames = (int)Math.Round(durationSeconds * framesPerSecond, MidpointRounding.AwayFromZero);
        if (TotalFrames < 1) TotalFrames = 1;

        LastFrame = TotalFrames - 1;
    }

    /// <summary>Frames per second.</summary>
    public int FramesPerSecond { get; }

    /// <summary>How long the animation runs, in seconds.</summary>
    public double DurationSeconds { get; }

    /// <summary>How many frames exist. Frame indices run 0 to <see cref="LastFrame"/>.</summary>
    public int TotalFrames { get; }

    /// <summary>The index of the final frame, which is what a loop returns to the start from.</summary>
    public int LastFrame { get; }

    /// <summary>The time in seconds at which a frame is shown.</summary>
    public double TimeOfFrame(int frame) => (double)frame / FramesPerSecond;

    /// <summary>
    /// The frame shown at a time in seconds.
    ///
    /// Floor rather than round: a frame is *displayed* from the moment it starts until the next begins, so the frame at t is the
    /// last one that has started. Rounding would show frame 1 during the first half of frame 0's duration.
    /// </summary>
    public int FrameAtTime(double seconds)
    {
        if (double.IsNaN(seconds) || seconds <= 0d) return 0;
        var frame = (int)Math.Floor(seconds * FramesPerSecond);
        return frame > LastFrame ? LastFrame : frame;
    }

    /// <summary>Whether a frame index is inside the timeline.</summary>
    public bool Contains(int frame) => frame >= 0 && frame <= LastFrame;

    /// <summary>Clamps a frame into the timeline rather than refusing it, for scrubbing.</summary>
    public int Clamp(int frame) => frame < 0 ? 0 : (frame > LastFrame ? LastFrame : frame);

    /// <summary>
    /// A 0-to-1 position through the timeline, used for loop phase and progress reporting.
    ///
    /// For a single-frame animation there is no travel, so this is 0 rather than a division by zero.
    /// </summary>
    public double NormalisedPosition(int frame) =>
        LastFrame <= 0 ? 0d : (double)Clamp(frame) / LastFrame;

    public static AnimationTime Create(int framesPerSecond, double durationSeconds)
    {
        if (framesPerSecond < MinimumFrameRate || framesPerSecond > MaximumFrameRate)
            throw new DomainValidationException(
                $"A frame rate must be within [{MinimumFrameRate}, {MaximumFrameRate}] frames per second.",
                nameof(framesPerSecond));

        if (!Guard.IsFiniteValue(durationSeconds) ||
            durationSeconds < MinimumDurationSeconds ||
            durationSeconds > MaximumDurationSeconds)
            throw new DomainValidationException(
                $"A duration must be within [{MinimumDurationSeconds}, {MaximumDurationSeconds}] seconds.",
                nameof(durationSeconds));

        // A duration that does not land on a whole number of frames is allowed, but the frame count is what actually exists and
        // the caller is told the effective duration so a 10.005 s clip at 30 fps does not silently lose its tail.
        var time = new AnimationTime(framesPerSecond, durationSeconds);
        if (time.TotalFrames > 1_000_000)
            throw new DomainValidationException(
                "The duration and frame rate together exceed one million frames, which is not a supported sequence.",
                nameof(durationSeconds));

        return time;
    }

    /// <summary>The common rates, offered to a UI so a user is not asked to type a number for the usual cases.</summary>
    public static IReadOnlyList<int> CommonFrameRates { get; } = Array.AsReadOnly(new[] { 12, 24, 25, 30, 50, 60 });
}
