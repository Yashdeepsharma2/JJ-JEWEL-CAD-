namespace JJ.JewelCad.Domain;

/// <summary>
/// The three wristwear domains. They share a validation and generation contract but not their construction:
/// a bangle is a closed or open band, a kada is a wide rigid band, a bracelet is a chain of repeated links.
/// </summary>
public enum WristwearCategory
{
    Bangle = 0,
    Kada = 1,
    Bracelet = 2,

    /// <summary>A hinge, clasp or decoration component; not a complete wristwear family.</summary>
    Accessory = 3
}

/// <summary>
/// Bangle construction. Every style below is built by its own code path; two styles that produced the same
/// metal would be a rename, which the tests check for.
/// </summary>
public enum BangleStyle
{
    Round = 0,
    Oval = 1,
    Flat = 2,
    SquareProfile = 3,
    RectangularProfile = 4,
    Tapered = 5,
    Twisted = 6,
    OpenEnded = 7,
    Closed = 8,
    CustomProfile = 9,
    DShape = 10
}

/// <summary>The cross-section of a band. Width runs along the wrist axis, thickness radially.</summary>
public enum BandProfile
{
    Round = 0,
    Oval = 1,
    Square = 2,
    Rectangular = 3,
    Flat = 4,
    DShape = 5,
    Hexagonal = 6,
    Octagonal = 7,
    Custom = 8
}

/// <summary>Kada construction. A hollow kada is a genuine shell with an enclosed cavity, not a groove.</summary>
public enum KadaStyle
{
    Solid = 0,
    Hollow = 1,
    Flat = 2,
    Round = 3,
    Square = 4,
    Wide = 5,
    Tapered = 6,
    Decorative = 7,
    Gemstone = 8,
    Custom = 9
}

/// <summary>Bracelet construction. The repeated-link styles share one instanced generator.</summary>
public enum BraceletStyle
{
    Link = 0,
    Tennis = 1,
    Flexible = 2,
    Rigid = 3,
    Chain = 4,
    Bead = 5,
    MultiRow = 6,
    Gemstone = 7,
    Cuff = 8,
    Custom = 9
}

/// <summary>
/// Hinge mechanics. A barrel or hidden hinge is a real knuckle-and-pin construction; a pivot is a single
/// axle. None of these imply a load rating.
/// </summary>
public enum HingeMechanism
{
    Single = 0,
    Double = 1,
    Barrel = 2,
    Hidden = 3,
    Pivot = 4,
    SpringLoaded = 5,
    OpenableBangle = 6,
    HingedKada = 7,
    HingedBracelet = 8,
    Custom = 9
}

/// <summary>Bracelet closures. Every one is a geometric fit check, never a strength certification.</summary>
public enum LockingMechanism
{
    Box = 0,
    Tongue = 1,
    Safety = 2,
    Lobster = 3,
    SpringRing = 4,
    FoldOver = 5,
    Toggle = 6,
    Magnetic = 7,
    Hidden = 8,
    Custom = 9
}

/// <summary>Decoration applied to a band surface.</summary>
public enum DecorationPattern
{
    Engraved = 0,
    Raised = 1,
    Recessed = 2,
    Floral = 3,
    Geometric = 4,
    RepeatedMotif = 5,
    DiamondSet = 6,
    Pave = 7,
    ChannelSet = 8,
    Custom = 9
}

/// <summary>The state a hinge or clasp is modelled in. Both states are generated so movement can be checked.</summary>
public enum OpeningState
{
    Closed = 0,
    Open = 1
}

/// <summary>Which side of a band a decoration sits on.</summary>
public enum BandSurface
{
    Outer = 0,
    Inner = 1,
    BothEdges = 2
}

/// <summary>
/// The kind of metal a band part represents. A hollow construction emits a shell and a <see cref="Void"/>,
/// and the engine subtracts the void from the metal so a hollow piece can never report solid weight.
/// </summary>
public enum BandPartKind
{
    Band = 0,
    Shell = 1,
    Void = 2,
    Rim = 3,
    Link = 4,
    Setting = 5,
    Decoration = 6,
    Hinge = 7,
    Pin = 8,
    Clasp = 9,
    EndFitting = 10
}

/// <summary>
/// What a generated wristwear part is. <see cref="Void"/> is a cavity, not metal: a hollow kada reports its
/// cavity as a Void part so the metal volume is the difference rather than the outer shell alone.
/// </summary>
public enum WristwearPartKind
{
    Band = 0,
    Link = 1,
    HingeKnuckle = 2,
    HingePin = 3,
    ClaspBody = 4,
    ClaspTongue = 5,
    ClaspHinge = 6,
    Decoration = 7,
    StoneSeat = 8,
    EndCap = 9,
    Void = 10
}
