using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>The direction an assembly comes apart in.</summary>
public enum ExplosionDirection
{
    /// <summary>Straight up: prongs above the stone, the stone above the seating, shank below.</summary>
    Vertical = 0,

    /// <summary>Sideways along X, which suits a three-stone ring or a two-part clasp.</summary>
    Horizontal = 1,

    /// <summary>Outwards from the assembly centre, which suits a halo or a pair of hinge halves.</summary>
    Radial = 2,

    /// <summary>A user-provided direction per part, for an assembly that comes apart differently at each end.</summary>
    Custom = 3
}

/// <summary>How a part's role in an assembly determines its place in the stack.</summary>
public enum AssemblyPartRole
{
    /// <summary>Unknown or unclassified. It still explodes, but it is ordered by its position.</summary>
    Unclassified = 0,

    /// <summary>The main body: a shank, a bangle, a chain.</summary>
    Body = 1,

    /// <summary>A gallery or a bezel that carries a setting.</summary>
    Gallery = 2,

    /// <summary>Prongs, claws, or any other retaining part.</summary>
    Retainer = 3,

    /// <summary>The stone itself.</summary>
    Stone = 4,

    /// <summary>A hinge half, a clasp, a connecting pin: a part that exists to join other parts.</summary>
    Connector = 5,

    /// <summary>A decorative addition that sits on the surface.</summary>
    Decoration = 6
}

/// <summary>
/// One part of an assembly, as far as the exploded-view generator needs to know it.
///
/// <para>Deliberately small: an id, a role, a centre and a size. The generator must not need to know how to build a prong or read a
/// Brep — it needs to know where a part is and what it is for, and nothing else. That keeps the generator testable with no Rhino
/// and lets a user classify a part by hand when automatic detection gets it wrong.</para>
/// </summary>
public sealed record AssemblyPart
{
    private AssemblyPart(
        string id,
        string name,
        AssemblyPartRole role,
        double centreX,
        double centreY,
        double centreZ,
        double sizeX,
        double sizeY,
        double sizeZ,
        AnimationVector? customDirection,
        double? customDistanceMm)
    {
        Id = id;
        Name = name;
        Role = role;
        Centre = new AnimationVector(centreX, centreY, centreZ);
        Size = new AnimationVector(sizeX, sizeY, sizeZ);
        CustomDirection = customDirection;
        CustomDistanceMm = customDistanceMm;
    }

    public string Id { get; }
    public string Name { get; }
    public AssemblyPartRole Role { get; }

    /// <summary>The part's centre in the assembly's coordinate system.</summary>
    public AnimationVector Centre { get; }

    /// <summary>The part's bounding size. Used to scale an explosion so a stone does not travel as far as a shank.</summary>
    public AnimationVector Size { get; }

    /// <summary>A direction the user supplied for this part, used when the assembly direction is <see cref="ExplosionDirection.Custom"/>.</summary>
    public AnimationVector? CustomDirection { get; }

    /// <summary>A distance the user supplied for this part, overriding the assembly's.</summary>
    public double? CustomDistanceMm { get; }

    public double LargestDimension => Math.Max(Size.X, Math.Max(Size.Y, Size.Z));

    /// <summary>Whether the part was classified, which the generator reports so a user can correct it.</summary>
    public bool IsClassified => Role != AssemblyPartRole.Unclassified;

    /// <summary>
    /// A copy with a role set by hand.
    ///
    /// This is the "allow users to manually adjust exploded positions" path: automatic classification is a heuristic, and a
    /// jeweller who knows the part is a gallery should be able to say so.
    /// </summary>
    public AssemblyPart WithRole(AssemblyPartRole role) =>
        new(Id, Name, role, Centre.X, Centre.Y, Centre.Z, Size.X, Size.Y, Size.Z, CustomDirection, CustomDistanceMm);

    /// <summary>A copy with a user-supplied direction and distance, which overrides the assembly's settings for this part.</summary>
    public AssemblyPart WithPlacement(AnimationVector direction, double distanceMm)
    {
        if (direction.Length < 1e-9)
            throw new DomainValidationException(
                "An explosion direction needs a length. A zero vector would leave the part where it started.",
                nameof(direction));

        if (!Guard.IsFiniteValue(distanceMm) || distanceMm <= 0d)
            throw new DomainValidationException("An explosion distance must be greater than zero.", nameof(distanceMm));

        return new AssemblyPart(
            Id, Name, Role, Centre.X, Centre.Y, Centre.Z, Size.X, Size.Y, Size.Z,
            direction * (1d / direction.Length), distanceMm);
    }

    public static AssemblyPart Create(
        string id,
        string name,
        double centreX,
        double centreY,
        double centreZ,
        double sizeX,
        double sizeY,
        double sizeZ,
        AssemblyPartRole role = AssemblyPartRole.Unclassified)
    {
        if (sizeX < 0d || sizeY < 0d || sizeZ < 0d)
            throw new DomainValidationException("A part cannot have a negative size.", nameof(sizeX));

        return new AssemblyPart(
            ValidationFinding.Require(id, nameof(id), 160),
            ValidationFinding.Require(name, nameof(name), 120),
            Enum.IsDefined(typeof(AssemblyPartRole), role) ? role : throw new DomainValidationException("The part role is unsupported.", nameof(role)),
            centreX, centreY, centreZ,
            sizeX, sizeY, sizeZ,
            null, null);
    }
}

/// <summary>
/// One part's place in the exploded view: how far it travels and in which direction.
///
/// <para>The offset is a <b>presentation transform</b>, never applied to the design. The host adapter reads it, shows the part
/// displaced, and forgets it. The source geometry is not moved, copied in place, or baked — so an exploded view can be thrown away
/// with no undo and no risk.</para>
/// </summary>
public sealed record ExplosionPlacement
{
    private ExplosionPlacement(string partId, AnimationVector offset, double distanceMm, string explanation)
    {
        PartId = partId;
        Offset = offset;
        DistanceMm = distanceMm;
        Explanation = explanation;
    }

    public string PartId { get; }

    /// <summary>The displacement from the assembled position, in millimetres.</summary>
    public AnimationVector Offset { get; }

    /// <summary>How far the part travels, which is the offset's length.</summary>
    public double DistanceMm { get; }

    /// <summary>Why this part moved where it did, so a surprising layout can be understood rather than merely seen.</summary>
    public string Explanation { get; }

    public bool Moves => DistanceMm > 0d;

    public static ExplosionPlacement Create(string partId, AnimationVector offset, string explanation) =>
        new(
            ValidationFinding.Require(partId, nameof(partId), 160),
            offset,
            offset.Length,
            ValidationFinding.Require(explanation, nameof(explanation), 300));

    /// <summary>The offset at a fraction of the way out, which is the animation.</summary>
    public AnimationVector OffsetAt(double fraction) =>
        Offset * (fraction < 0d ? 0d : (fraction > 1d ? 1d : fraction));
}

/// <summary>An exploded view: where every part goes, and why.</summary>
public sealed record ExplodedView
{
    private readonly IReadOnlyList<ExplosionPlacement> _placements;

    private ExplodedView(
        string assemblyId,
        ExplosionDirection direction,
        double distanceMm,
        IReadOnlyList<ExplosionPlacement> placements,
        IReadOnlyList<string> unclassified,
        IReadOnlyList<string> notes)
    {
        AssemblyId = assemblyId;
        Direction = direction;
        DistanceMm = distanceMm;
        _placements = placements;
        UnclassifiedPartIds = unclassified;
        Notes = notes;
    }

    public string AssemblyId { get; }

    public ExplosionDirection Direction { get; }

    /// <summary>The assembly-wide travel distance, before per-part scaling.</summary>
    public double DistanceMm { get; }

    public IReadOnlyList<ExplosionPlacement> Placements => _placements;

    /// <summary>
    /// Parts that had no classifiable role and were ordered by position instead.
    ///
    /// Reported rather than hidden: a user whose assembly explodes oddly is owed the information that the software could not tell
    /// what the parts were, and can classify them by hand.
    /// </summary>
    public IReadOnlyList<string> UnclassifiedPartIds { get; }

    /// <summary>What the generator had to work with, so a surprising result is explicable.</summary>
    public IReadOnlyList<string> Notes { get; }

    public bool IsEmpty => _placements.Count == 0;

    public ExplosionPlacement? PlacementFor(string partId) =>
        _placements.FirstOrDefault(item => string.Equals(item.PartId, partId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The furthest any part travels, for framing a camera on the exploded assembly.</summary>
    public double MaximumTravel => _placements.Count == 0 ? 0d : _placements.Max(item => item.DistanceMm);

    internal static ExplodedView Create(
        string assemblyId,
        ExplosionDirection direction,
        double distanceMm,
        IEnumerable<ExplosionPlacement> placements,
        IEnumerable<string>? unclassified = null,
        IEnumerable<string>? notes = null) =>
        new(
            ValidationFinding.Require(assemblyId, nameof(assemblyId), 160),
            direction,
            distanceMm,
            Array.AsReadOnly(placements.ToArray()),
            Array.AsReadOnly((unclassified ?? Array.Empty<string>()).Where(item => !(item is null || string.IsNullOrWhiteSpace(item))).Distinct().ToArray()),
            Array.AsReadOnly((notes ?? Array.Empty<string>()).Where(item => !(item is null || string.IsNullOrWhiteSpace(item))).Distinct().ToArray()));
}
