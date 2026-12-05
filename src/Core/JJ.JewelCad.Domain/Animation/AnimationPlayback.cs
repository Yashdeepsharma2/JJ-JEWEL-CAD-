namespace JJ.JewelCad.Domain.Animation;

/// <summary>
/// The playback engine: the state machine and the frame arithmetic that advances a timeline.
///
/// <para><b>Why this is separate from the timeline.</b> The timeline is a value — a document. Playback is a process that changes the
/// document's playhead over time. Keeping the transition rules here means they can be tested by calling them with a frame and a
/// number of elapsed frames, with no timer, no dispatcher and no wall clock anywhere in the signature.</para>
///
/// <para><b>The host supplies elapsed frames, not elapsed time.</b> A player that advanced by wall-clock milliseconds would produce
/// a different frame sequence on a slow machine, and an exported sequence would differ from what the user previewed. The caller
/// converts elapsed time to whole frames using <see cref="AnimationTime"/> and asks this to advance by that many; how many frames
/// per tick is the caller's policy, and evaluating a specific frame is always available regardless.</para>
/// </summary>
public static class AnimationPlayback
{
    /// <summary>
    /// Starts or resumes playback.
    ///
    /// Playing from <see cref="AnimationPlaybackState.Completed"/> restarts from the beginning unless looping, because pressing play
    /// on a finished sequence and having nothing happen is the bug this prevents.
    /// </summary>
    public static AnimationTimeline Play(AnimationTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        if (timeline.IsPlaying) return timeline;

        var restart = !timeline.Loop && timeline.State == AnimationPlaybackState.Completed;
        var startFrame = restart
            ? (timeline.Reverse ? timeline.Time.LastFrame : 0)
            : timeline.CurrentFrame;

        // A timeline with no animation has nothing to play. Refusing is honest; advancing it would show a still image while the UI
        // claimed to be playing.
        if (!timeline.HasAnimation)
            throw new DomainValidationException(
                "This sequence has no keyframes, so there is nothing to play. Add a keyframe or generate a sequence first.",
                nameof(timeline));

        return timeline.Seek(startFrame).WithState(AnimationPlaybackState.Playing);
    }

    /// <summary>Holds at the current frame. Resuming continues from here rather than restarting.</summary>
    public static AnimationTimeline Pause(AnimationTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return timeline.State == AnimationPlaybackState.Playing
            ? timeline.WithState(AnimationPlaybackState.Paused)
            : timeline;
    }

    /// <summary>
    /// Stops and returns the playhead to the start — or to the end when the sequence plays in reverse.
    ///
    /// Stopping is a deliberate reset, which is why it is not the same as pausing.
    /// </summary>
    public static AnimationTimeline Stop(AnimationTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));

        var frame = timeline.Reverse ? timeline.Time.LastFrame : 0;
        return timeline.Seek(frame).WithState(AnimationPlaybackState.Stopped);
    }

    /// <summary>
    /// Advances a playing timeline by a number of frames and returns the new state.
    ///
    /// A stopped or paused timeline does not advance. A completed non-looping one stays where it is.
    /// </summary>
    public static AnimationTimeline Advance(AnimationTimeline timeline, int frames)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        if (!timeline.IsPlaying || frames <= 0) return timeline;

        var direction = timeline.Reverse ? -1 : 1;
        var target = timeline.CurrentFrame + (direction * frames);
        var last = timeline.Time.LastFrame;

        if (!timeline.Loop)
        {
            if (target < 0) return timeline.Seek(0).WithState(AnimationPlaybackState.Completed);
            if (target > last) return timeline.Seek(last).WithState(AnimationPlaybackState.Completed);
            return timeline.Seek(target);
        }

        // Loop: wrap into [0, last]. The modulo of a negative value in C# is negative, so it is normalised rather than trusted.
        var span = last + 1;
        var wrapped = ((target % span) + span) % span;
        return timeline.Seek(wrapped);
    }

    /// <summary>
    /// The frame to evaluate for a given playhead, which is where <see cref="AnimationTimeline.CurrentFrame"/> is used directly.
    ///
    /// Exists so a caller never has to know whether reverse playback flips the index: it does not. Reverse changes the direction the
    /// playhead travels, not what frame N means. Keeping that rule in one place is why an exported frame sequence is identical
    /// whether it was produced by playing forwards or backwards.
    /// </summary>
    public static int FrameToEvaluate(AnimationTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));
        return timeline.Time.Clamp(timeline.CurrentFrame);
    }

    /// <summary>
    /// Converts elapsed real time into whole frames at a timeline's speed.
    ///
    /// The caller keeps the remainder; this returns only whole frames so the playhead lands on integers and two runs with the same
    /// tick pattern produce the same frames.
    /// </summary>
    public static int FramesForElapsed(AnimationTime time, double elapsedSeconds, double speed)
    {
        if (time is null) throw new ArgumentNullException(nameof(time));

        if (!Guard.IsFiniteValue(elapsedSeconds) || elapsedSeconds <= 0d) return 0;
        if (!Guard.IsFiniteValue(speed) || speed <= 0d) return 0;

        return (int)Math.Floor(elapsedSeconds * time.FramesPerSecond * speed);
    }

    /// <summary>The frame indices an export must evaluate, in order, honouring reverse.</summary>
    public static IReadOnlyList<int> ExportFrames(AnimationTimeline timeline)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));

        var frames = Enumerable.Range(0, timeline.Time.TotalFrames).ToArray();
        return Array.AsReadOnly(timeline.Reverse ? frames.Reverse().ToArray() : frames);
    }
}
