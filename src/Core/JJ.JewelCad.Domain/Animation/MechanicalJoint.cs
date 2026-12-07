using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>The kind of movement a joint allows.</summary>
public enum JointKind
{
    /// <summary>A hinge: rotation about one axis, with limits.</summary>
    Hinge = 0,

    /// <summary>A lid or locket cover: a hinge whose other half stays put.</summary>
    Lid = 1,

    /// <summary>A clasp tongue or lever: a small rotation, often less than 90 degrees.</summary>
    Clasp = 2,

    /// <summary>A post-and-back earring fitting: a straight withdrawal along one axis.</summary>
    PostAndBack = 3,

    /// <summary>A rotating part, such as a swivel or a spinning bail.</summary>
    Rotate = 4,

    /// <summary>A part that slides, such as an adjustable bangle's overlap.</summary>
    Slide = 5
}

/// <summary>
/// One mechanical degree of freedom: a pivot, an axis, and how far the part may travel.
///
/// <para><b>What this is.</b> A kinematic description — where a part rotates about, which way, and between what angles. It is what a
/// preview needs in order to show a locket opening plausibly.</para>
///
/// <para><b>What this is not, and must never be presented as.</b> It is not an engineering model. It knows nothing about the material,
/// the wall thickness at the hinge, the pin diameter, the spring rate of a clasp, or the load the part carries. A hinge that opens
/// 110 degrees in this preview says exactly one thing: <em>the animation will rotate the part 110 degrees</em>. It says nothing
/// about whether that hinge survives being opened ten thousand times, whether the pin will shear, or whether the part is
/// manufacturable. Those are questions for validated engineering analysis, and a jewellery CAD tool that implied otherwise would be
/// dangerous.</para>
///
/// <para><b>Collision.</b> The limits are a way to avoid the most obvious self-intersection — a lid rotating past the body it covers —
/// and are described as such. They are not a collision solution: two parts can still visibly interpenetrate at an intermediate angle
/// in a complex assembly, and the preview does not detect it.</para>
/// </summary>
public sealed record MechanicalJoint
{
    public const double MinimumAngleDegrees = -360d;
    public const double MaximumAngleDegrees = 360d;

    private MechanicalJoint(
        string id,
        string name,
        JointKind kind,
        string parentPartId,
        string childPartId,
        AnimationVector pivot,
        AnimationVector axis,
        double closedAngleDegrees,
        double openAngleDegrees,
        double slideDistanceMm,
        string? description)
    {
        Id = id;
        Name = name;
        Kind = kind;
        ParentPartId = parentPartId;
        ChildPartId = childPartId;
        Pivot = pivot;
        Axis = axis;
        ClosedAngleDegrees = closedAngleDegrees;
        OpenAngleDegrees = openAngleDegrees;
        SlideDistanceMm = slideDistanceMm;
        Description = description;
    }

    public string Id { get; }
    public string Name { get; }
    public JointKind Kind { get; }

    /// <summary>The part that stays put. The pivot is expressed in this part's coordinate system.</summary>
    public string ParentPartId { get; }

    /// <summary>The part that moves.</summary>
    public string ChildPartId { get; }

    /// <summary>Where the rotation happens, in the parent's coordinates.</summary>
    public AnimationVector Pivot { get; }

    /// <summary>The unit rotation axis.</summary>
    public AnimationVector Axis { get; }

    /// <summary>The angle the joint sits at when the piece is closed.</summary>
    public double ClosedAngleDegrees { get; }

    /// <summary>The angle the joint reaches when fully open.</summary>
    public double OpenAngleDegrees { get; }

    /// <summary>For a slide or a post, how far the child travels when open.</summary>
    public double SlideDistanceMm { get; }

    /// <summary>What the joint is, in the user's terms.</summary>
    public string? Description { get; }

    /// <summary>How far the joint travels between closed and open.</summary>
    public double TravelDegrees => OpenAngleDegrees - ClosedAngleDegrees;

    /// <summary>Whether the joint rotates rather than sliding.</summary>
    public bool IsRotational => Kind != JointKind.PostAndBack && Kind != JointKind.Slide;

    /// <summary>
    /// The sentence a UI must show wherever a joint is configured.
    ///
    /// Kept on the type rather than left to a view, so no screen can show a joint without it.
    /// </summary>
    public const string PreviewDisclaimer =
        "This is a visual movement preview. It shows how the parts move; it does not analyse hinge strength, pin shear, fatigue " +
        "life or spring force, and it does not detect every collision. Engineering claims need validated analysis, not an animation.";

    /// <summary>
    /// The angle at a fraction open.
    ///
    /// The fraction is clamped rather than extrapolated: a preview driven past its limit would show a hinge opening through the part
    /// it is attached to.
    /// </summary>
    public double AngleAt(double fraction)
    {
        var t = fraction < 0d ? 0d : (fraction > 1d ? 1d : fraction);
        return ClosedAngleDegrees + (TravelDegrees * t);
    }

    /// <summary>The slide distance at a fraction open.</summary>
    public double SlideAt(double fraction)
    {
        var t = fraction < 0d ? 0d : (fraction > 1d ? 1d : fraction);
        return SlideDistanceMm * t;
    }

    /// <summary>Whether a requested angle is inside the joint's travel, for validating a hand-authored keyframe.</summary>
    public bool AllowsAngle(double angleDegrees)
    {
        var low = Math.Min(ClosedAngleDegrees, OpenAngleDegrees);
        var high = Math.Max(ClosedAngleDegrees, OpenAngleDegrees);
        return angleDegrees >= low - 1e-9 && angleDegrees <= high + 1e-9;
    }

    public static MechanicalJoint Create(
        string id,
        string name,
        JointKind kind,
        string parentPartId,
        string childPartId,
        AnimationVector pivot,
        AnimationVector axis,
        double openAngleDegrees,
        double closedAngleDegrees = 0d,
        double slideDistanceMm = 0d,
        string? description = null)
    {
        if (pivot is null) throw new ArgumentNullException(nameof(pivot));
        if (axis is null) throw new ArgumentNullException(nameof(axis));

        if (!Enum.IsDefined(typeof(JointKind), kind))
            throw new DomainValidationException("The joint kind is unsupported.", nameof(kind));

        if (string.Equals(parentPartId, childPartId, StringComparison.OrdinalIgnoreCase))
            throw new DomainValidationException(
                "A joint cannot connect a part to itself: the pivot would be defined in the moving part's own frame.",
                nameof(childPartId));

        if (!Guard.IsFiniteValue(openAngleDegrees) || openAngleDegrees < MinimumAngleDegrees || openAngleDegrees > MaximumAngleDegrees ||
            !Guard.IsFiniteValue(closedAngleDegrees) || closedAngleDegrees < MinimumAngleDegrees || closedAngleDegrees > MaximumAngleDegrees)
            throw new DomainValidationException(
                $"A joint angle must be within [{MinimumAngleDegrees}, {MaximumAngleDegrees}] degrees.",
                nameof(openAngleDegrees));

        if (axis.Length < 1e-9)
            throw new DomainValidationException(
                "A rotation axis needs a direction. A zero vector has no axis, so the rotation would be undefined.",
                nameof(axis));

        if (!Guard.IsFiniteValue(slideDistanceMm) || slideDistanceMm < 0d)
            throw new DomainValidationException("A slide distance cannot be negative.", nameof(slideDistanceMm));

        if (kind == JointKind.PostAndBack && slideDistanceMm <= 0d)
            throw new DomainValidationException(
                "A post-and-back joint needs a withdrawal distance; without one the back does not come off.",
                nameof(slideDistanceMm));

        if (kind == JointKind.Hinge && Math.Abs(openAngleDegrees - closedAngleDegrees) < 1e-9)
            throw new DomainValidationException(
                "A hinge with no travel does not move. Give it an open angle different from its closed angle.",
                nameof(openAngleDegrees));

        return new MechanicalJoint(
            ValidationFinding.Require(id, nameof(id), 160),
            ValidationFinding.Require(name, nameof(name), 120),
            kind,
            ValidationFinding.Require(parentPartId, nameof(parentPartId), 160),
            ValidationFinding.Require(childPartId, nameof(childPartId), 160),
            pivot,
            axis * (1d / axis.Length),
            closedAngleDegrees,
            openAngleDegrees,
            slideDistanceMm,
            ValidationFinding.Optional(description, 400, nameof(description)));
    }
}
