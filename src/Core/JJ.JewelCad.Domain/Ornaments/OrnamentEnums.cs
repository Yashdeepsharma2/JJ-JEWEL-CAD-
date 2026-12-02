namespace JJ.JewelCad.Domain;

/// <summary>Which ornament family a design belongs to. Drives the generator that is dispatched.</summary>
/// <summary>
/// The face-on outline of a gemstone seat. Only the outlines the generators can genuinely build are listed, so a
/// requested shape either changes the geometry or is refused; it is never silently ignored.
/// </summary>
public enum StoneSeatShape
{
    Round = 0,
    Oval = 1,
    Pear = 2,
    Marquise = 3,
    Cushion = 4,
    Heart = 5
}

public enum OrnamentCategory
{
    Earring = 0,
    Pendant = 1,
    Necklace = 2
}

/// <summary>
/// Earring modelling styles. Each style has its own construction logic in <c>EarringGenerator</c>; they are not
/// variations of one shape.
/// </summary>
public enum EarringStyle
{
    Stud = 0,
    Drop = 1,
    Dangle = 2,
    Hoop = 3,
    Huggie = 4,
    Jhumka = 5,
    Chandelier = 6,
    Cluster = 7,
    EarCuff = 8,
    Custom = 9
}

/// <summary>The fitting that actually holds the earring on the ear. Modelled as real metal, not a label.</summary>
public enum EarringBackStyle
{
    None = 0,
    PushBack = 1,
    ScrewBack = 2,
    Butterfly = 3,
    LeverBack = 4,
    HoopHinge = 5,
    PaddleBack = 6
}

/// <summary>Pendant and locket styles. Lockets additionally carry a cavity.</summary>
public enum PendantStyle
{
    Solitaire = 0,
    Halo = 1,
    Initial = 2,
    Name = 3,
    ReligiousSymbol = 4,
    Geometric = 5,
    Floral = 6,
    PhotoLocket = 7,
    HeartLocket = 8,
    Custom = 9
}

/// <summary>Necklace and chain constructions. Link shapes differ physically between these.</summary>
public enum NecklaceStyle
{
    Cable = 0,
    Box = 1,
    Rope = 2,
    Snake = 3,
    Curb = 4,
    Figaro = 5,
    Ball = 6,
    LinkChain = 7,
    BeadNecklace = 8,
    Custom = 9
}

/// <summary>Clasp and end-fitting types.</summary>
public enum ClaspStyle
{
    SpringRing = 0,
    Lobster = 1,
    Toggle = 2,
    Magnetic = 3,
    Box = 4,
    Hook = 5,
    JumpRing = 6,
    Bail = 7,
    EndCap = 8,
    Custom = 9
}

/// <summary>How a run of components is repeated along a path or around a centre.</summary>
public enum RepetitionPattern
{
    Linear = 0,
    Circular = 1,
    Radial = 2,
    CurveFollowing = 3,
    SurfaceBased = 4,
    Mirror = 5,
    Scatter = 6,
    Custom = 7
}

/// <summary>Which of a mirrored pair a component is. Left/right are distinct, separately editable components.</summary>
public enum OrnamentSide
{
    Centre = 0,
    Left = 1,
    Right = 2
}

/// <summary>The role a component plays inside a composite ornament.</summary>
public enum OrnamentComponentRole
{
    Body = 0,
    Post = 1,
    Back = 2,
    Hinge = 3,
    Bail = 4,
    Clasp = 5,
    Connector = 6,
    Drop = 7,
    Link = 8,
    Stone = 9,
    Decorative = 10
}

/// <summary>Which joined parts of an ornament a generated metal part belongs to.</summary>
public enum OrnamentPartKind
{
    Body = 0,
    Frame = 1,
    Plate = 2,
    Post = 3,
    Back = 4,
    Hinge = 5,
    Bail = 6,
    Loop = 7,
    Connector = 8,
    Clasp = 9,
    ChainLink = 10,
    Decorative = 11,
    Setting = 12,
    EndCap = 13
}

/// <summary>Lifecycle of one ornament component's geometry.</summary>
public enum OrnamentRegenerationStatus
{
    NotGenerated = 0,
    Generated = 1,
    Failed = 2,
    Stale = 3
}
