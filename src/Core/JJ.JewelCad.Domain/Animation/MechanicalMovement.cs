using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>A set of joints that make up one mechanical movement.</summary>
public sealed record MechanicalAssembly
{
    public const int MaximumJoints = 64;

    private readonly IReadOnlyList<MechanicalJoint> _joints;

    private MechanicalAssembly(string id, string name, IReadOnlyList<MechanicalJoint> joints, string? notes)
    {
        Id = id;
        Name = name;
        _joints = joints;
        Notes = notes;
    }

    public string Id { get; }
    public string Name { get; }
    public IReadOnlyList<MechanicalJoint> Joints => _joints;
    public string? Notes { get; }

    /// <summary>Every part that moves in this assembly, so a caller can warn about a part moved by two joints.</summary>
    public IReadOnlyList<string> MovingParts =>
        Array.AsReadOnly(_joints.Select(joint => joint.ChildPartId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());

    public MechanicalJoint? Joint(string jointId) =>
        _joints.FirstOrDefault(joint => string.Equals(joint.Id, jointId, StringComparison.Ordinal));

    public static MechanicalAssembly Create(string id, string name, IEnumerable<MechanicalJoint>? joints = null, string? notes = null)
    {
        var clean = (joints ?? Array.Empty<MechanicalJoint>()).Where(joint => joint is not null).ToArray();

        if (clean.Length > MaximumJoints)
            throw new DomainValidationException($"An assembly holds at most {MaximumJoints} joints.", nameof(joints));

        // Two joints moving the same part is representable but almost always a modelling mistake: the part would take whichever
        // transform the host applied last.
        var conflict = clean.GroupBy(joint => joint.ChildPartId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (conflict is not null)
            throw new DomainValidationException(
                $"Two joints move '{conflict.Key}'. A part can only be driven by one joint, or its position depends on the order " +
                "the host happens to apply them in.",
                nameof(joints));

        var duplicateId = clean.GroupBy(joint => joint.Id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicateId is not null)
            throw new DomainValidationException($"Two joints share the id '{duplicateId.Key}'.", nameof(joints));

        return new MechanicalAssembly(
            ValidationFinding.Require(id, nameof(id), 160),
            ValidationFinding.Require(name, nameof(name), 120),
            Array.AsReadOnly(clean),
            ValidationFinding.Optional(notes, 600, nameof(notes)));
    }
}

/// <summary>
/// Builds open-and-close animations for a mechanical assembly.
///
/// <para>Every sequence opens, holds open, and closes. A locket that ends open is a design in a state the jeweller did not design, and
/// the last frame of an export would show it that way.</para>
/// </summary>
public static class MechanicalMovementSequencer
{
    public const double OpenFraction = 0.3d;
    public const double HoldOpenFraction = 0.4d;

    /// <summary>
    /// Builds a timeline that opens and closes every joint in the assembly.
    ///
    /// One track per joint, targeting the moving part, so a single hinge can be retimed without touching the others.
    /// </summary>
    public static AnimationTimeline BuildCycle(
        MechanicalAssembly assembly,
        AnimationTime time,
        string timelineId,
        string timelineName,
        bool startOpen = false)
    {
        if (assembly is null) throw new ArgumentNullException(nameof(assembly));
        if (time is null) throw new ArgumentNullException(nameof(time));

        if (assembly.Joints.Count == 0)
            throw new DomainValidationException(
                "This assembly has no joints, so there is no movement to preview. Define at least one hinge, clasp or post first.",
                nameof(assembly));

        var openFrame = Math.Max(1, (int)Math.Round(time.LastFrame * OpenFraction, MidpointRounding.AwayFromZero));
        var holdFrame = Math.Max(openFrame + 1, (int)Math.Round(time.LastFrame * (OpenFraction + HoldOpenFraction), MidpointRounding.AwayFromZero));
        holdFrame = Math.Min(holdFrame, time.LastFrame - 1);

        var tracks = new List<AnimationTrack>();
        var markers = new List<AnimationMarker>
        {
            AnimationMarker.Create(0, startOpen ? "Open" : "Closed", "The piece in its starting state."),
            AnimationMarker.Create(openFrame, startOpen ? "Closed" : "Open", "The movement at full travel."),
            AnimationMarker.Create(time.LastFrame, startOpen ? "Open" : "Closed", "Back to the starting state.")
        };

        foreach (var joint in assembly.Joints)
        {
            // A rotational joint is animated as a rotation about its axis; a sliding one as a translation along it. Both are
            // expressed as keyframes so the same evaluator, the same export and the same preview handle them.
            // Rotation is degrees about the joint axis, carried as a scalar because a single-axis joint has one degree of
            // freedom. The host applies it as an axis-angle rotation about the pivot.
            var startAngle = startOpen ? joint.OpenAngleDegrees : joint.ClosedAngleDegrees;
            var endAngle = startOpen ? joint.ClosedAngleDegrees : joint.OpenAngleDegrees;

            // A sliding joint travels along the same axis, so one field describes both kinds of movement.
            var travel = joint.IsRotational ? AnimationVector.Zero : joint.Axis * joint.SlideDistanceMm;
            var startSlide = startOpen ? travel : AnimationVector.Zero;
            var endSlide = startOpen ? AnimationVector.Zero : travel;

            var frames = new List<AnimationKeyframe>
            {
                // Rotation is carried in degrees on the keyframe so a user editing the track sees 110°, not 1.92 radians.
                AnimationKeyframe.Create(0, AnimationInterpolation.Smooth,
                    position: startSlide,
                    jointAngleDegrees: joint.IsRotational ? startAngle : null),
                AnimationKeyframe.Create(openFrame, AnimationInterpolation.Smooth,
                    position: endSlide,
                    jointAngleDegrees: joint.IsRotational ? endAngle : null),
                AnimationKeyframe.Create(holdFrame, AnimationInterpolation.Smooth,
                    position: endSlide,
                    jointAngleDegrees: joint.IsRotational ? endAngle : null),
                AnimationKeyframe.Create(time.LastFrame, AnimationInterpolation.Smooth,
                    position: startSlide,
                    jointAngleDegrees: joint.IsRotational ? startAngle : null)
            };

            tracks.Add(AnimationTrack.Create(
                timelineId + ".joint." + joint.Id,
                joint.Name,
                AnimationTrackTarget.Joint,
                joint.ChildPartId,
                frames.GroupBy(frame => frame.Frame).Select(group => group.Last()).OrderBy(frame => frame.Frame)));
        }

        return AnimationTimeline.Create(
            timelineId,
            timelineName,
            time,
            tracks,
            markers,
            loop: false,
            notes: MechanicalJoint.PreviewDisclaimer + (assembly.Notes is null ? string.Empty : " " + assembly.Notes));
    }

    /// <summary>
    /// The rotation for a joint at a fraction open, as an axis-angle pair the host turns into a transform.
    /// </summary>
    public static (AnimationVector Axis, double AngleDegrees) RotationAt(MechanicalJoint joint, double fraction)
    {
        if (joint is null) throw new ArgumentNullException(nameof(joint));
        return (joint.Axis, joint.AngleAt(fraction));
    }

    /// <summary>
    /// The joint angles at a fraction open, for a preview that drives the host directly rather than through the timeline.
    ///
    /// Keyed by the moving part id.
    /// </summary>
    public static IReadOnlyDictionary<string, double> AnglesAt(MechanicalAssembly assembly, double fraction)
    {
        if (assembly is null) throw new ArgumentNullException(nameof(assembly));

        return assembly.Joints.ToDictionary(
            joint => joint.ChildPartId,
            joint => joint.AngleAt(fraction),
            StringComparer.OrdinalIgnoreCase);
    }
}
