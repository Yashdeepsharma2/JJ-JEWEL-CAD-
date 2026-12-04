namespace JJ.JewelCad.Domain.Animation;

/// <summary>
/// Turns an <see cref="ExplodedView"/> into an animatable sequence: parts move out, hold, and return.
///
/// <para><b>Why a separate type.</b> The generator answers "where does each part go". A sequence answers "over what frames, in what
/// order, and how does it come back". Those are different questions with different failure modes — a bad placement looks wrong, a
/// bad sequence makes an animation that is impossible to watch — and keeping them apart means each can be tested alone.</para>
///
/// <para><b>Everything returns.</b> A sequence that ends exploded leaves the scene in a state that is not the design, which is
/// confusing at best and, if a capture is taken at the last frame, produces a deliverable that misrepresents the piece. Every
/// sequence this generates ends assembled.</para>
/// </summary>
public static class ExplosionSequence
{
    /// <summary>The default proportions of a sequence, as fractions of its total length.</summary>
    public const double ExplodeFraction = 0.35d;
    public const double HoldFraction = 0.45d;

    /// <summary>
    /// Builds a timeline that explodes an assembly and reassembles it.
    ///
    /// Each part gets its own track and its own keyframes, so one part can be retimed without disturbing the others. Parts leave in
    /// role order — body first, stone last — so the stack builds up in the direction a viewer reads it.
    /// </summary>
    public static AnimationTimeline Build(
        ExplodedView view,
        AnimationTime time,
        string timelineId,
        string timelineName,
        bool reverse = false,
        bool staggerParts = true)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (time is null) throw new ArgumentNullException(nameof(time));

        if (view.IsEmpty)
            throw new DomainValidationException(
                "This assembly produced no exploded positions, so there is nothing to animate. Check that the design has grouped " +
                "assembly parts.",
                nameof(view));

        var explodeFrame = Math.Max(1, (int)Math.Round(time.LastFrame * ExplodeFraction, MidpointRounding.AwayFromZero));
        var holdFrame = Math.Max(explodeFrame + 1, (int)Math.Round(time.LastFrame * (ExplodeFraction + HoldFraction), MidpointRounding.AwayFromZero)));
        holdFrame = Math.Min(holdFrame, time.LastFrame - 1);
        var returnFrame = time.LastFrame;

        var tracks = new List<AnimationTrack>();
        var placements = view.Placements;

        for (var index = 0; index < placements.Count; index++)
        {
            var placement = placements[index];

            // Stagger: each part starts its outward move slightly after the previous one, so the assembly opens rather than
            // teleporting as a block. The stagger is bounded so the last part still finishes inside the explode window.
            var staggerFrames = staggerParts && placements.Count > 1
                ? (int)Math.Round((double)index / placements.Count * explodeFrame * 0.5d, MidpointRounding.AwayFromZero)
                : 0;

            var startsAt = Math.Min(staggerFrames, Math.Max(0, explodeFrame - 1));
            startsAt = reverse ? 0 : startsAt;

            var frames = new List<AnimationKeyframe>
            {
                AnimationKeyframe.Create(0, AnimationInterpolation.Smooth, position: AnimationVector.Zero),
                AnimationKeyframe.Create(startsAt, AnimationInterpolation.Smooth, position: AnimationVector.Zero)
            };

            if (explodeFrame > startsAt)
                frames.Add(AnimationKeyframe.Create(explodeFrame, AnimationInterpolation.Smooth, position: placement.Offset));

            if (holdFrame > explodeFrame)
                frames.Add(AnimationKeyframe.Create(holdFrame, AnimationInterpolation.Smooth, position: placement.Offset));

            if (returnFrame > holdFrame)
                frames.Add(AnimationKeyframe.Create(returnFrame, AnimationInterpolation.Smooth, position: AnimationVector.Zero));

            // Keyframes must be distinct; a collapsed window can produce duplicates. Keep the last key at each frame.
            var distinct = frames
                .GroupBy(frame => frame.Frame)
                .Select(group => group.Last())
                .OrderBy(frame => frame.Frame)
                .ToArray();

            tracks.Add(AnimationTrack.Create(
                timelineId + ".explode." + placement.PartId,
                "Explode " + placement.PartId,
                AnimationTrackTarget.Component,
                placement.PartId,
                distinct));
        }

        var markers = new List<AnimationMarker>
        {
            AnimationMarker.Create(0, "Assembled", "The piece as designed."),
            AnimationMarker.Create(explodeFrame, "Exploded", "Every part at its separated position."),
            AnimationMarker.Create(returnFrame, "Reassembled", "Back to the design. Every sequence ends assembled.")
        };

        return AnimationTimeline.Create(
            timelineId,
            timelineName,
            time,
            tracks,
            markers,
            loop: false,
            reverse: reverse,
            notes: view.Notes.Count == 0 ? null : string.Join(" ", view.Notes));
    }

    /// <summary>
    /// The assembled position of a part at a frame, which is what the host applies to show the explosion.
    ///
    /// Returns null when the sequence does not animate that part, and the caller must leave the part where it is.
    /// </summary>
    public static AnimationVector? OffsetAt(AnimationTimeline timeline, string partId, int frame)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));

        var sample = timeline.EvaluateTarget(partId, frame);
        return sample?.AnimatedPosition;
    }

    /// <summary>
    /// Whether the sequence is fully assembled at a frame, for a caller deciding whether it is safe to capture.
    ///
    /// A frame where everything is back at zero is the only frame that shows the design as it actually is.
    /// </summary>
    public static bool IsAssembledAt(AnimationTimeline timeline, int frame)
    {
        if (timeline is null) throw new ArgumentNullException(nameof(timeline));

        return timeline.Tracks
            .Where(track => track.Target == AnimationTrackTarget.Component)
            .All(track => track.Evaluate(frame) is not { AnimatedPosition: { } position } || position.Length < 1e-9);
    }
}
