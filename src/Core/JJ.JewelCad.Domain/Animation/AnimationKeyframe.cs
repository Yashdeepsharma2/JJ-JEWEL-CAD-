using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>How a value travels between two keyframes.</summary>
public enum AnimationInterpolation
{
    /// <summary>The value holds at the previous keyframe and jumps at the next. Right for visibility.</summary>
    Step = 0,

    /// <summary>Constant speed. Mechanical and predictable.</summary>
    Linear = 1,

    /// <summary>Eases in and out of each keyframe with a cosine curve. The default for camera and assembly motion.</summary>
    Smooth = 2,

    /// <summary>
    /// Symmetric acceleration from a standstill. Correct for a part leaving rest, wrong for one arriving at rest.
    /// </summary>
    EaseIn = 3,

    /// <summary>Symmetric deceleration to a standstill.</summary>
    EaseOut = 4
}

/// <summary>
/// One keyframe: a frame index and the values that apply there.
///
/// <para>A keyframe is immutable, and a track is built by adding and removing them rather than by mutating one. That is what makes
/// frame evaluation deterministic — an evaluation reads a sorted table that nothing can change underneath it — and it is also what
/// makes undo straightforward: the previous track is a value that can be kept.</para>
/// </summary>
public sealed record AnimationKeyframe
{
    private AnimationKeyframe(
        int frame,
        AnimationInterpolation interpolation,
        AnimationVector? position,
        AnimationVector? rotationDegrees,
        AnimationVector? scale,
        bool? visible,
        double? jointAngleDegrees,
        string? label)
    {
        Frame = frame;
        Interpolation = interpolation;
        Position = position;
        RotationDegrees = rotationDegrees;
        Scale = scale;
        Visible = visible;
        JointAngleDegrees = jointAngleDegrees;
        Label = label;
    }

    public int Frame { get; }

    /// <summary>How the value travels from this keyframe to the next.</summary>
    public AnimationInterpolation Interpolation { get; }

    /// <summary>An offset in millimetres, or null when this keyframe does not animate position.</summary>
    public AnimationVector? Position { get; }

    /// <summary>A rotation in degrees about each axis, or null.</summary>
    public AnimationVector? RotationDegrees { get; }

    /// <summary>A scale factor, or null. Uniform scale is enforced: non-uniform scale on a jewellery solid is a manufacturing lie.</summary>
    public AnimationVector? Scale { get; }

    /// <summary>Whether the object is shown at this keyframe, or null when visibility is not animated.</summary>
    public bool? Visible { get; }

    /// <summary>
    /// The angle of a mechanical joint, in degrees about that joint's own axis, or null.
    ///
    /// <para>An explicit channel rather than three Euler angles, because a hinge has <b>one</b> degree of freedom and expressing it as
    /// Euler angles loses that. A hinge opening 110 degrees is not a rotation of 110 degrees about X, Y and Z; it is one rotation
    /// about one axis. Interpolating three Euler angles that are not independent produces a different rotation from the one
    /// intended for anything but an axis-aligned hinge.</para>
    ///
    /// <para>The host applies this as an axis-angle rotation about the joint's pivot and axis, which is exact.</para>
    /// </summary>
    public double? JointAngleDegrees { get; }

    /// <summary>A user's note about what this keyframe means, so a sequence can be read a month later.</summary>
    public string? Label { get; }

    /// <summary>Whether this keyframe animates anything at all.</summary>
    public bool HasValue =>
        Position is not null || RotationDegrees is not null || Scale is not null || Visible is not null ||
        JointAngleDegrees is not null;

    public static AnimationKeyframe Create(
        int frame,
        AnimationInterpolation interpolation = AnimationInterpolation.Smooth,
        AnimationVector? position = null,
        AnimationVector? rotationDegrees = null,
        AnimationVector? scale = null,
        bool? visible = null,
        string? label = null,
        double? jointAngleDegrees = null)
    {
        if (frame < 0)
            throw new DomainValidationException("A keyframe cannot sit before the start of the timeline.", nameof(frame));

        if (!Enum.IsDefined(typeof(AnimationInterpolation), interpolation))
            throw new DomainValidationException("The interpolation is unsupported.", nameof(interpolation));

        if (jointAngleDegrees is { } angle && (!Guard.IsFiniteValue(angle) || angle < -360d || angle > 360d))
            throw new DomainValidationException(
                "A joint angle must be finite and within [-360, 360] degrees.",
                nameof(jointAngleDegrees));

        return new AnimationKeyframe(
            frame,
            interpolation,
            position,
            rotationDegrees,
            NormaliseScale(scale),
            visible,
            jointAngleDegrees,
            ValidationFinding.Optional(label, 200, nameof(label)));
    }

    /// <summary>
    /// Returns this keyframe moved to a different frame, for dragging a key in a timeline.
    ///
    /// A new keyframe rather than a mutation, so the old one is still a value somebody might be holding.
    /// </summary>
    public AnimationKeyframe AtFrame(int frame) =>
        Create(frame, Interpolation, Position, RotationDegrees, Scale, Visible, Label, JointAngleDegrees);

    /// <summary>Returns this keyframe with different interpolation, for changing how a segment reads.</summary>
    public AnimationKeyframe WithInterpolation(AnimationInterpolation interpolation) =>
        Create(Frame, interpolation, Position, RotationDegrees, Scale, Visible, Label, JointAngleDegrees);

    /// <summary>
    /// Refuses a non-uniform scale.
    ///
    /// A jewellery solid scaled 2× along X is a different solid, not a different view of one. Uniform scale is a legitimate
    /// presentation move — "the ring appears" — and non-uniform scale is a lie about the geometry, so it is not representable.
    /// </summary>
    private static AnimationVector? NormaliseScale(AnimationVector? scale)
    {
        if (scale is null) return null;

        var uniform = Math.Abs(scale.X - scale.Y) < 1e-9 && Math.Abs(scale.Y - scale.Z) < 1e-9;
        if (!uniform)
            throw new DomainValidationException(
                "A scale keyframe must be uniform. Scaling a jewellery solid unevenly produces a shape that was never designed " +
                "and cannot be made.",
                nameof(scale));

        if (scale.X <= 0d)
            throw new DomainValidationException(
                "A scale factor must be greater than zero. A zero scale would make the object vanish, which is what visibility " +
                "animation is for.",
                nameof(scale));

        return scale;
    }
}

/// <summary>
/// A three-component vector used for position, rotation and scale.
///
/// <para>Deliberately its own type rather than a Rhino `Point3d` or `Transform`: the domain does not reference RhinoCommon, and a
/// value that has to survive JSON persistence should not carry a host struct's semantics. The conversion happens in the host
/// adapter, once, where it can be tested.</para>
/// </summary>
public sealed record AnimationVector
{
    public AnimationVector(double x, double y, double z)
    {
        if (!Guard.IsFiniteValue(x) || !Guard.IsFiniteValue(y) || !Guard.IsFiniteValue(z))
            throw new DomainValidationException("An animation vector cannot contain a non-finite value.");

        X = x;
        Y = y;
        Z = z;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public static AnimationVector Zero { get; } = new(0d, 0d, 0d);
    public static AnimationVector One { get; } = new(1d, 1d, 1d);

    public static AnimationVector Create(double x, double y, double z) => new(x, y, z);

    /// <summary>A uniform vector, for a scale factor given once.</summary>
    public static AnimationVector Uniform(double value) => new(value, value, value);

    public double Length => Math.Sqrt((X * X) + (Y * Y) + (Z * Z));

    public static AnimationVector operator +(AnimationVector left, AnimationVector right) =>
        new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

    public static AnimationVector operator -(AnimationVector left, AnimationVector right) =>
        new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

    public static AnimationVector operator *(AnimationVector value, double factor) =>
        new(value.X * factor, value.Y * factor, value.Z * factor);

    /// <summary>Component-wise interpolation, which is what a keyframe blend needs.</summary>
    public static AnimationVector Lerp(AnimationVector from, AnimationVector to, double t) =>
        new(
            from.X + ((to.X - from.X) * t),
            from.Y + ((to.Y - from.Y) * t),
            from.Z + ((to.Z - from.Z) * t));

    public override string ToString() =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", X, Y, Z);
}
