using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>What a track animates.</summary>
public enum AnimationTrackTarget
{
    /// <summary>A component instance in the design, identified by its stable component id.</summary>
    Component = 0,

    /// <summary>The whole assembly, which moves every component together.</summary>
    Assembly = 1,

    /// <summary>The presentation camera.</summary>
    Camera = 2,

    /// <summary>A mechanical joint: an angle about a defined axis, not a free position.</summary>
    Joint = 3,

    /// <summary>A material or lighting property, carried so a sequence can change appearance over time.</summary>
    Appearance = 4
}

/// <summary>
/// One animated channel: an ordered set of keyframes against a single target.
///
/// <para><b>Determinism.</b> Evaluation is a pure function of (frame, keyframes). There is no internal clock, no accumulated state,
/// and no dependence on the order tracks were created. Two evaluations of frame 42 give the same numbers, and an export that
/// evaluates every frame in order produces exactly the same values as scrubbing to each frame by hand. That property is what
/// makes an exported image sequence reproducible, and it is asserted by the mirror harness.</para>
///
/// <para><b>Outside the keyframe range.</b> Before the first keyframe the track holds the first keyframe's value; after the last it
/// holds the last. It does not extrapolate: a linear extrapolation off the end of a camera move is how a camera leaves the
/// building.</para>
/// </summary>
public sealed record AnimationTrack
{
    public const int MaximumKeyframes = 4000;

    private readonly IReadOnlyList<AnimationKeyframe> _keyframes;

    private AnimationTrack(string id, string name, AnimationTrackTarget target, string targetId, IReadOnlyList<AnimationKeyframe> keyframes, bool enabled)
    {
        Id = id;
        Name = name;
        Target = target;
        TargetId = targetId;
        _keyframes = keyframes;
        Enabled = enabled;
    }

    public string Id { get; }
    public string Name { get; }
    public AnimationTrackTarget Target { get; }

    /// <summary>The id of the thing animated: a component id, a joint id, or a camera preset id.</summary>
    public string TargetId { get; }

    /// <summary>Keyframes in frame order. Sorted on construction, so evaluation never has to sort.</summary>
    public IReadOnlyList<AnimationKeyframe> Keyframes => _keyframes;

    /// <summary>A disabled track evaluates to nothing, which is how a user turns a channel off without deleting it.</summary>
    public bool Enabled { get; }

    public bool IsEmpty => _keyframes.Count == 0;

    public int FirstFrame => _keyframes.Count == 0 ? 0 : _keyframes[0].Frame;
    public int LastFrame => _keyframes.Count == 0 ? 0 : _keyframes[_keyframes.Count - 1].Frame;

    /// <summary>
    /// The values this track produces at a frame.
    ///
    /// Returns null when the track is empty or disabled: "nothing is animated here" is different from "animated to zero", and a
    /// caller that conflated them would snap a component to the origin.
    /// </summary>
    public AnimationSample? Evaluate(int frame)
    {
        if (!Enabled || _keyframes.Count == 0) return null;

        // Before the first and after the last keyframe the value holds rather than extrapolating.
        if (frame <= _keyframes[0].Frame) return AnimationSample.FromKeyframe(_keyframes[0]);
        if (frame >= _keyframes[_keyframes.Count - 1].Frame) return AnimationSample.FromKeyframe(_keyframes[_keyframes.Count - 1]);

        var index = IndexOfSegment(frame);
        var from = _keyframes[index];
        var to = _keyframes[index + 1];

        var span = to.Frame - from.Frame;
        // Two keyframes cannot share a frame (the type refuses duplicates), so span is always >= 1 here.
        var raw = (double)(frame - from.Frame) / span;
        var eased = Ease(from.Interpolation, raw);

        var position = Blend(from.Position, to.Position, eased);

        return new AnimationSample(
            position ?? AnimationVector.Zero,
            position,
            Blend(from.RotationDegrees, to.RotationDegrees, eased),
            Blend(from.Scale, to.Scale, eased),
            // Step visibility: an object is either shown or it is not, and half-shown is not a state Rhino has.
            from.Interpolation == AnimationInterpolation.Step ? from.Visible : (eased < 1d ? from.Visible : to.Visible),
            BlendScalar(from.JointAngleDegrees, to.JointAngleDegrees, eased));
    }

    /// <summary>
    /// The segment containing a frame, found by binary search.
    ///
    /// A track can hold thousands of keyframes and an export evaluates every frame, so a linear scan per frame turns a
    /// minute-long export into an hour-long one.
    /// </summary>
    private int IndexOfSegment(int frame)
    {
        var low = 0;
        var high = _keyframes.Count - 2;

        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            if (_keyframes[mid].Frame <= frame) low = mid;
            else high = mid - 1;
        }

        return low;
    }

    /// <summary>
    /// The easing curve. A pure function of the interpolation and the raw fraction, so it is the only place a segment's shape is
    /// decided and there is no second copy to disagree with it.
    /// </summary>
    public static double Ease(AnimationInterpolation interpolation, double t)
    {
        if (t <= 0d) return 0d;
        if (t >= 1d) return 1d;

        return interpolation switch
        {
            AnimationInterpolation.Step => 0d,
            AnimationInterpolation.Linear => t,

            // Cosine ease-in-out: zero velocity at both ends, and it never overshoots, which matters because an overshooting
            // camera or a component that briefly flies past its exploded position looks like a bug.
            AnimationInterpolation.Smooth => 0.5d - (0.5d * Math.Cos(Math.PI * t)),
            AnimationInterpolation.EaseIn => t * t,
            AnimationInterpolation.EaseOut => 1d - ((1d - t) * (1d - t)),
            _ => t
        };
    }

    /// <summary>
    /// Blends one property across a segment.
    ///
    /// Null means "this track does not animate this property". When only one end of a segment animates it, the other end holds
    /// that value rather than being treated as zero, so a camera that starts moving at frame 30 does not first jump to the origin.
    /// </summary>
    private static AnimationVector? Blend(AnimationVector? from, AnimationVector? to, double t)
    {
        if (from is null && to is null) return null;
        return AnimationVector.Lerp(from ?? to!, to ?? from!, t);
    }

    public bool HasKeyframeAt(int frame) => _keyframes.Any(keyframe => keyframe.Frame == frame);

    public AnimationKeyframe? KeyframeAt(int frame) =>
        _keyframes.FirstOrDefault(keyframe => keyframe.Frame == frame);

    /// <summary>
    /// Adds or replaces the keyframe at its frame.
    ///
    /// Replace rather than duplicate: two keyframes on one frame make the value at that frame ambiguous, and an ambiguous frame is
    /// exactly what a deterministic evaluator cannot have.
    /// </summary>
    public AnimationTrack WithKeyframe(AnimationKeyframe keyframe)
    {
        if (keyframe is null) throw new ArgumentNullException(nameof(keyframe));
        if (!keyframe.HasValue)
            throw new DomainValidationException(
                "A keyframe must animate at least one value. A keyframe with nothing in it does nothing and hides that fact.",
                nameof(keyframe));

        var existing = KeyframeAt(keyframe.Frame);
        if (existing is not null && existing == keyframe) return this;

        var merged = _keyframes.Where(item => item.Frame != keyframe.Frame).Append(keyframe)
            .OrderBy(item => item.Frame)
            .ToArray();

        if (merged.Length > MaximumKeyframes)
            throw new DomainValidationException($"A track holds at most {MaximumKeyframes} keyframes.", nameof(keyframe));

        return new AnimationTrack(Id, Name, Target, TargetId, Array.AsReadOnly(merged), Enabled);
    }

    /// <summary>Adds several keyframes in one step, which is what a generated sequence does.</summary>
    public AnimationTrack WithKeyframes(IEnumerable<AnimationKeyframe> keyframes)
    {
        if (keyframes is null) throw new ArgumentNullException(nameof(keyframes));

        var track = this;
        foreach (var keyframe in keyframes) track = track.WithKeyframe(keyframe);
        return track;
    }

    /// <summary>Removes the keyframe at a frame. Removing one that is not there is not an error, it is a no-op.</summary>
    public AnimationTrack WithoutKeyframeAt(int frame)
    {
        if (!HasKeyframeAt(frame)) return this;

        var remaining = _keyframes.Where(item => item.Frame != frame).ToArray();
        return new AnimationTrack(Id, Name, Target, TargetId, Array.AsReadOnly(remaining), Enabled);
    }

    /// <summary>
    /// Moves the keyframe at <paramref name="fromFrame"/> to <paramref name="toFrame"/>.
    ///
    /// Refused when something already sits at the destination: silently overwriting one of the two is how a user loses a keyframe
    /// they were looking at.
    /// </summary>
    public AnimationTrack WithMovedKeyframe(int fromFrame, int toFrame)
    {
        var existing = KeyframeAt(fromFrame);
        if (existing is null) return this;

        if (fromFrame == toFrame) return this;

        if (HasKeyframeAt(toFrame))
            throw new DomainValidationException(
                $"A keyframe already exists at frame {toFrame}. Move it first, or delete it.",
                nameof(toFrame));

        return WithoutKeyframeAt(fromFrame).WithKeyframe(existing.AtFrame(toFrame));
    }

    public AnimationTrack WithEnabled(bool enabled) =>
        new(Id, Name, Target, TargetId, _keyframes, enabled);

    public AnimationTrack Renamed(string name) =>
        new(Id, ValidationFinding.Require(name, nameof(name), 80), Target, TargetId, _keyframes, Enabled);

    /// <summary>
    /// A copy with a new id and every frame shifted, for duplicating a sequence so it can be edited without moving the original.
    /// </summary>
    public AnimationTrack Duplicated(string newId, string newName, int frameOffset = 0) =>
        Create(newId, newName, Target, TargetId,
            _keyframes.Select(item => item.AtFrame(item.Frame + frameOffset)), Enabled);

    public static AnimationTrack Create(
        string id,
        string name,
        AnimationTrackTarget target,
        string targetId,
        IEnumerable<AnimationKeyframe>? keyframes = null,
        bool enabled = true)
    {
        if (!Enum.IsDefined(typeof(AnimationTrackTarget), target))
            throw new DomainValidationException("The track target is unsupported.", nameof(target));

        var ordered = (keyframes ?? Array.Empty<AnimationKeyframe>())
            .Where(item => item is not null)
            .OrderBy(item => item.Frame)
            .ToArray();

        // A duplicate frame is refused rather than collapsed: a caller that produced two is a caller with a bug, and silently
        // dropping one of its keyframes hides it.
        for (var index = 1; index < ordered.Length; index++)
            if (ordered[index].Frame == ordered[index - 1].Frame)
                throw new DomainValidationException(
                    $"Track '{name}' has two keyframes on frame {ordered[index].Frame}. The value at that frame would be ambiguous.",
                    nameof(keyframes));

        return new AnimationTrack(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 80),
            target,
            ValidationFinding.Require(targetId, nameof(targetId), 160),
            Array.AsReadOnly(ordered),
            enabled);
    }
}

/// <summary>
/// The evaluated value of a track at one frame.
///
/// Every component is nullable, and null means "this track does not animate that property" rather than zero. A camera track that
/// animated only position would otherwise write a rotation of (0,0,0) over whatever the camera preset had set.
/// </summary>
public sealed record AnimationSample
{
    private AnimationSample(
        AnimationVector position,
        AnimationVector? animatedPosition,
        AnimationVector? rotationDegrees,
        AnimationVector? scale,
        bool? visible,
        double? jointAngleDegrees)
    {
        Position = position;
        AnimatedPosition = animatedPosition;
        RotationDegrees = rotationDegrees;
        Scale = scale;
        Visible = visible;
        JointAngleDegrees = jointAngleDegrees;
    }

    /// <summary>The position offset. Zero when position is not animated, which is what makes the sum in composition safe.</summary>
    public AnimationVector Position { get; }

    /// <summary>The animated position, or null when this track does not animate position at all.</summary>
    public AnimationVector? AnimatedPosition { get; }

    public AnimationVector? RotationDegrees { get; }
    public AnimationVector? Scale { get; }
    public bool? Visible { get; }

    /// <summary>The mechanical joint's angle in degrees, or null when this track is not a joint.</summary>
    public double? JointAngleDegrees { get; }

    internal static AnimationSample FromKeyframe(AnimationKeyframe keyframe) =>
        new(keyframe.Position ?? AnimationVector.Zero, keyframe.Position, keyframe.RotationDegrees, keyframe.Scale,
            keyframe.Visible, keyframe.JointAngleDegrees);

    /// <summary>
    /// Builds a composed sample from the parts several tracks contributed.
    ///
    /// Used when one target has more than one track. A missing part stays null rather than becoming zero, which is what keeps
    /// "this track does not animate rotation" from being read as "rotate to zero".
    /// </summary>
    internal static AnimationSample Compose(
        AnimationVector? position,
        AnimationVector? rotationDegrees,
        AnimationVector? scale,
        bool? visible,
        double? jointAngleDegrees = null) =>
        new(position ?? AnimationVector.Zero, position, rotationDegrees, scale, visible, jointAngleDegrees);

    /// <summary>Blends a scalar channel, holding the animated end when only one side animates it.</summary>
    private static double? BlendScalar(double? from, double? to, double t)
    {
        if (from is null && to is null) return null;
        return (from ?? to!.Value) + (((to ?? from!.Value) - (from ?? to!.Value)) * t);
    }
}
