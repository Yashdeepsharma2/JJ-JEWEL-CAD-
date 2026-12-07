using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>A camera pose: where it is, what it looks at, and how wide the lens is.</summary>
public sealed record CameraPose
{
    public const double MinimumLensMillimeters = 8d;
    public const double MaximumLensMillimeters = 300d;

    private CameraPose(string id, string name, AnimationVector location, AnimationVector target, double lensMillimeters)
    {
        Id = id;
        Name = name;
        Location = location;
        Target = target;
        LensMillimeters = lensMillimeters;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>The eye position, in the assembly's coordinate system.</summary>
    public AnimationVector Location { get; }

    /// <summary>The point the camera looks at.</summary>
    public AnimationVector Target { get; }

    /// <summary>The focal length. Shorter is wider; a long lens compresses, which is flattering to a ring.</summary>
    public double LensMillimeters { get; }

    /// <summary>Distance from the eye to the target.</summary>
    public double Distance => (Location - Target).Length;

    public static CameraPose Create(
        string id,
        string name,
        AnimationVector location,
        AnimationVector target,
        double lensMillimeters = 50d)
    {
        if (location is null) throw new ArgumentNullException(nameof(location));
        if (target is null) throw new ArgumentNullException(nameof(target));

        if (!Guard.IsFiniteValue(lensMillimeters) ||
            lensMillimeters < MinimumLensMillimeters ||
            lensMillimeters > MaximumLensMillimeters)
            throw new DomainValidationException(
                $"A focal length must be within [{MinimumLensMillimeters}, {MaximumLensMillimeters}] mm.",
                nameof(lensMillimeters));

        if ((location - target).Length < 1e-6)
            throw new DomainValidationException(
                "The camera cannot sit at the point it is looking at; the view direction would be undefined.",
                nameof(location));

        return new CameraPose(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 80),
            location, target, lensMillimeters);
    }

    /// <summary>
    /// A pose on an orbit around a target, which is what a turntable is.
    ///
    /// <paramref name="azimuthDegrees"/> rotates about the vertical axis, <paramref name="elevationDegrees"/> lifts the eye. Elevation
    /// is bounded to (-90, 90) exclusive because a camera exactly at the pole has no horizontal direction and the up vector becomes
    /// degenerate.
    /// </summary>
    public static CameraPose Orbiting(
        string id,
        string name,
        AnimationVector target,
        double distanceMm,
        double azimuthDegrees,
        double elevationDegrees,
        double lensMillimeters = 50d)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));

        if (!Guard.IsFiniteValue(distanceMm) || distanceMm <= 0d)
            throw new DomainValidationException("Orbit distance must be greater than zero.", nameof(distanceMm));

        if (!Guard.IsFiniteValue(elevationDegrees) || elevationDegrees <= -90d || elevationDegrees >= 90d)
            throw new DomainValidationException(
                "Orbit elevation must be strictly between -90 and 90 degrees; at the poles the up vector is undefined.",
                nameof(elevationDegrees));

        var azimuth = azimuthDegrees * Math.PI / 180d;
        var elevation = elevationDegrees * Math.PI / 180d;

        var horizontal = distanceMm * Math.Cos(elevation);
        var location = new AnimationVector(
            target.X + (horizontal * Math.Cos(azimuth)),
            target.Y + (horizontal * Math.Sin(azimuth)),
            target.Z + (distanceMm * Math.Sin(elevation)));

        return Create(id, name, location, target, lensMillimeters);
    }

    /// <summary>
    /// A point a fraction of the way from one pose to another.
    ///
    /// Interpolates the eye and the target separately in Cartesian space, which keeps the camera moving in a straight line toward a
    /// target that is also moving — the behaviour a product shot wants. It does <b>not</b> interpolate azimuth, because interpolating
    /// an angle through a full turn needs to know the intended direction and would spin the long way round.
    /// </summary>
    public static CameraPose Interpolate(CameraPose from, CameraPose to, double t)
    {
        if (from is null) throw new ArgumentNullException(nameof(from));
        if (to is null) throw new ArgumentNullException(nameof(to));

        var clamped = t < 0d ? 0d : (t > 1d ? 1d : t);

        return new CameraPose(
            from.Id,
            from.Name,
            AnimationVector.Lerp(from.Location, to.Location, clamped),
            AnimationVector.Lerp(from.Target, to.Target, clamped),
            from.LensMillimeters + ((to.LensMillimeters - from.LensMillimeters) * clamped));
    }
}

/// <summary>The kinds of presentation sequence the library ships.</summary>
public enum PresentationSequenceKind
{
    /// <summary>A full orbit, for a catalogue turnaround.</summary>
    Turntable = 0,

    /// <summary>A stone close-up that creeps in and holds.</summary>
    GemstoneCloseUp = 1,

    /// <summary>The three-quarter to front to top walk-around a ring or pendant usually gets.</summary>
    ProductWalkaround = 2,

    /// <summary>A camera that pulls back as the assembly explodes, so the spread stays in frame.</summary>
    ExplodedView = 3,

    /// <summary>A slow push in from a wide shot, for a reveal.</summary>
    Reveal = 4
}

/// <summary>
/// Builds camera animation for product presentation.
///
/// <para><b>The framing rule.</b> A camera move that ends with the piece half out of frame is worse than no move at all. Every
/// sequence here derives its orbit distance from the piece's own radius and the lens, so a 20 mm ring and a 450 mm necklace are both
/// framed filling roughly the same part of the image. That is the same rule <c>CameraView.Framed</c> uses in Phase 17, applied
/// across time rather than at a single instant.</para>
/// </summary>
public static class CameraAnimation
{
    /// <summary>The fraction of the frame the piece should fill. Below 1 so a move never crops the piece.</summary>
    public const double FillFraction = 0.7d;

    /// <summary>
    /// The distance at which a piece of a given radius fills <see cref="FillFraction"/> of the frame through a given lens.
    ///
    /// Derived from the vertical field of view of a 36 mm-wide sensor, which is the convention Rhino's perspective camera uses. The
    /// result is an approximation of Rhino's own framing — close enough to look deliberate, and stated as an approximation rather than
    /// passed off as the host's exact fit.
    /// </summary>
    public static double FramingDistance(double radiusMillimeters, double lensMillimeters)
    {
        if (!Guard.IsFiniteValue(radiusMillimeters) || radiusMillimeters <= 0d)
            throw new DomainValidationException("A piece radius must be greater than zero.", nameof(radiusMillimeters));

        if (!Guard.IsFiniteValue(lensMillimeters) || lensMillimeters <= 0d)
            throw new DomainValidationException("A focal length must be greater than zero.", nameof(lensMillimeters));

        const double sensorHeightMm = 24d;
        var halfAngle = Math.Atan(sensorHeightMm / (2d * lensMillimeters));
        var required = radiusMillimeters / FillFraction;

        return required / Math.Tan(halfAngle);
    }

    /// <summary>
    /// A turntable: one full orbit at a constant rate, looping seamlessly.
    ///
    /// The last frame equals the first, so the sequence loops without a visible jump. That is why the orbit spans 360 degrees of
    /// travel over the frame range rather than 360 over the closed interval.
    /// </summary>
    public static AnimationTimeline BuildTurntable(
        AnimationVector centre,
        double radiusMillimeters,
        AnimationTime time,
        string timelineId,
        string timelineName,
        double elevationDegrees = 15d,
        double lensMillimeters = 50d,
        int startAzimuthDegrees = 0)
    {
        if (centre is null) throw new ArgumentNullException(nameof(centre));
        if (time is null) throw new ArgumentNullException(nameof(time));

        var distance = FramingDistance(radiusMillimeters, lensMillimeters);
        var frames = new List<AnimationKeyframe>();
        var stepCount = 24;

        for (var step = 0; step <= stepCount; step++)
        {
            var fraction = (double)step / stepCount;
            var frame = step == stepCount ? time.LastFrame : (int)Math.Round(fraction * time.LastFrame, MidpointRounding.AwayFromZero);

            var pose = CameraPose.Orbiting(
                "turntable", "Turntable", centre, distance,
                startAzimuthDegrees + (360d * fraction),
                elevationDegrees,
                lensMillimeters);

            frames.Add(AnimationKeyframe.Create(
                frame,
                AnimationInterpolation.Linear,
                position: pose.Location,
                rotationDegrees: pose.Target));
        }

        var track = AnimationTrack.Create(
            timelineId + ".camera", "Camera", AnimationTrackTarget.Camera, "jj.camera.turntable",
            frames.GroupBy(key => key.Frame).Select(group => group.Last()).OrderBy(key => key.Frame));

        return AnimationTimeline.Create(
            timelineId,
            timelineName,
            time,
            new[] { track },
            new[]
            {
                AnimationMarker.Create(0, "Start", "The piece seen from its starting angle."),
                AnimationMarker.Create(time.LastFrame, "Full turn", "Back to the starting angle, so the sequence loops.")
            },
            loop: true,
            notes: "A full turn at a constant rate. The first and last frames are the same angle, so playing it on a loop has no " +
                   "visible seam.");
    }

    /// <summary>
    /// A product walkaround: three-quarter, front, then top, pausing at each so a viewer can read the piece.
    /// </summary>
    public static AnimationTimeline BuildWalkaround(
        AnimationVector centre,
        double radiusMillimeters,
        AnimationTime time,
        string timelineId,
        string timelineName,
        double lensMillimeters = 60d)
    {
        if (centre is null) throw new ArgumentNullException(nameof(centre));
        if (time is null) throw new ArgumentNullException(nameof(time));

        var distance = FramingDistance(radiusMillimeters, lensMillimeters);
        var quarter = time.LastFrame / 4;

        var poses = new (int Frame, CameraPose Pose, string Name)[]
        {
            (0, CameraPose.Orbiting("three-quarter", "Three-quarter", centre, distance, 35d, 20d, lensMillimeters), "Three-quarter"),
            (quarter, CameraPose.Orbiting("front", "Front", centre, distance, 0d, 5d, lensMillimeters), "Front"),
            (quarter * 2, CameraPose.Orbiting("top", "Top", centre, distance, 0d, 70d, lensMillimeters), "Top"),
            (quarter * 3, CameraPose.Orbiting("three-quarter-left", "Three-quarter left", centre, distance, -35d, 20d, lensMillimeters), "Three-quarter left"),
            (time.LastFrame, CameraPose.Orbiting("three-quarter", "Three-quarter", centre, distance, 35d, 20d, lensMillimeters), "Three-quarter")
        };

        var frames = poses
            .GroupBy(item => item.Frame)
            .Select(group => group.Last())
            .OrderBy(item => item.Frame)
            .Select(item => AnimationKeyframe.Create(
                item.Frame, AnimationInterpolation.Smooth,
                position: item.Pose.Location, rotationDegrees: item.Pose.Target))
            .ToArray();

        var track = AnimationTrack.Create(timelineId + ".camera", "Camera", AnimationTrackTarget.Camera,
            "jj.camera.walkaround", frames);

        return AnimationTimeline.Create(
            timelineId, timelineName, time, new[] { track },
            poses.Where((item, index) => index == 0 || item.Frame != poses[index - 1].Frame)
                .Select(item => AnimationMarker.Create(item.Frame, item.Name))
                .ToArray(),
            notes: "Four angles with a pause at each. Smooth easing between them so the camera settles rather than stopping dead.");
    }

    /// <summary>
    /// A gemstone close-up: creep in toward the stone and hold, then return, so the sequence can loop.
    /// </summary>
    public static AnimationTimeline BuildGemstoneCloseUp(
        AnimationVector stoneCentre,
        double stoneRadiusMillimeters,
        AnimationTime time,
        string timelineId,
        string timelineName,
        double lensMillimeters = 85d)
    {
        if (stoneCentre is null) throw new ArgumentNullException(nameof(stoneCentre));
        if (time is null) throw new ArgumentNullException(nameof(time));

        // A long lens compresses and flatters a facet, and the close distance is derived from the stone rather than the piece, so a
        // 2 mm melee and a 12 mm centre stone are both framed.
        var near = FramingDistance(stoneRadiusMillimeters, lensMillimeters) * 0.85d;
        var far = near * 2.2d;

        var nearPose = CameraPose.Orbiting("close", "Close", stoneCentre, near, 30d, 25d, lensMillimeters);
        var farPose = CameraPose.Orbiting("wide", "Wide", stoneCentre, far, 30d, 25d, lensMillimeters);

        var middle = Math.Max(1, (int)Math.Round(time.LastFrame * 0.6d, MidpointRounding.AwayFromZero));

        var frames = new List<AnimationKeyframe>
        {
            AnimationKeyframe.Create(0, AnimationInterpolation.Smooth, position: farPose.Location, rotationDegrees: farPose.Target),
            AnimationKeyframe.Create(middle, AnimationInterpolation.Smooth, position: nearPose.Location, rotationDegrees: nearPose.Target),
            AnimationKeyframe.Create(time.LastFrame, AnimationInterpolation.Smooth, position: farPose.Location, rotationDegrees: farPose.Target)
        };

        var track = AnimationTrack.Create(timelineId + ".camera", "Camera", AnimationTrackTarget.Camera,
            "jj.camera.gemstone", frames.GroupBy(key => key.Frame).Select(group => group.Last()).OrderBy(key => key.Frame));

        return AnimationTimeline.Create(
            timelineId, timelineName, time, new[] { track },
            new[]
            {
                AnimationMarker.Create(0, "Wide", "The stone in context."),
                AnimationMarker.Create(middle, "Close", "The stone filling the frame."),
                AnimationMarker.Create(time.LastFrame, "Wide", "Back out, so the sequence loops.")
            },
            loop: true,
            notes: "A push in and out. It shows the stone's appearance as modelled; it is not an appraisal and does not identify the " +
                   "stone.");
    }

    /// <summary>
    /// A camera that pulls back to keep an exploding assembly in frame.
    ///
    /// The pull-back distance is derived from how far the parts travel, so a modest explosion does not leave the camera absurdly far
    /// away and a large one does not crop the pieces.
    /// </summary>
    public static AnimationTimeline BuildExplodedView(
        AnimationVector centre,
        double radiusMillimeters,
        double maximumTravelMm,
        AnimationTime time,
        string timelineId,
        string timelineName,
        double lensMillimeters = 50d)
    {
        if (centre is null) throw new ArgumentNullException(nameof(centre));
        if (time is null) throw new ArgumentNullException(nameof(time));

        var close = FramingDistance(radiusMillimeters, lensMillimeters);
        var wide = FramingDistance(radiusMillimeters + Math.Max(0d, maximumTravelMm), lensMillimeters);

        var closePose = CameraPose.Orbiting("close", "Close", centre, close, 35d, 20d, lensMillimeters);
        var widePose = CameraPose.Orbiting("wide", "Wide", centre, wide, 35d, 20d, lensMillimeters);

        var outFrame = Math.Max(1, (int)Math.Round(time.LastFrame * ExplosionSequence.ExplodeFraction, MidpointRounding.AwayFromZero));

        var frames = new List<AnimationKeyframe>
        {
            AnimationKeyframe.Create(0, AnimationInterpolation.Smooth, position: closePose.Location, rotationDegrees: closePose.Target),
            AnimationKeyframe.Create(outFrame, AnimationInterpolation.Smooth, position: widePose.Location, rotationDegrees: widePose.Target),
            AnimationKeyframe.Create(time.LastFrame, AnimationInterpolation.Smooth, position: closePose.Location, rotationDegrees: closePose.Target)
        };

        var track = AnimationTrack.Create(timelineId + ".camera", "Camera", AnimationTrackTarget.Camera,
            "jj.camera.exploded", frames.GroupBy(key => key.Frame).Select(group => group.Last()).OrderBy(key => key.Frame));

        return AnimationTimeline.Create(
            timelineId, timelineName, time, new[] { track },
            new[]
            {
                AnimationMarker.Create(0, "Assembled", "The piece closed, filling the frame."),
                AnimationMarker.Create(outFrame, "Exploded", "Pulled back so the separated parts stay in shot.")
            },
            notes: "The camera pulls back as the parts separate and returns as they reassemble. The pull-back is derived from how far " +
                   "the parts travel, so nothing leaves the frame.");
    }
}
