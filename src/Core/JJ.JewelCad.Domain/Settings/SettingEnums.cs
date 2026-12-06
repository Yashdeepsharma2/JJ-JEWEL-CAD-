namespace JJ.JewelCad.Domain;

/// <summary>Top-level setting families. Each family has its own configuration record and generator.</summary>
public enum SettingCategory
{
    Prong = 0,
    Bezel = 1,
    Channel = 2,
    Pave = 3,
    Advanced = 4
}

/// <summary>Prong families. <see cref="Custom"/> is still a bounded parametric prong, never arbitrary code.</summary>
public enum ProngStyle
{
    Round = 0,
    Claw = 1,
    V = 2,
    Flat = 3,
    Double = 4,
    Shared = 5,
    Custom = 6
}

/// <summary>How the prong tip meets the stone: rounded, clawed inward, V-notched, flat, or split.</summary>
public enum ProngTipShape
{
    Rounded = 0,
    Clawed = 1,
    VNotch = 2,
    Flat = 3,
    Split = 4
}

/// <summary>How the prong base meets the parent metal.</summary>
public enum ProngBaseShape
{
    Straight = 0,
    Splayed = 1,
    Cupped = 2,
    Balled = 3
}

public enum BezelStyle
{
    Full = 0,
    Half = 1,
    Partial = 2,
    Open = 3,
    Raised = 4,
    LowProfile = 5,
    Decorative = 6,
    Custom = 7
}

public enum ChannelStyle
{
    Straight = 0,
    Curved = 1,
    Tapered = 2,
    SharedWall = 3,
    IndividualSeat = 4,
    Custom = 5
}

public enum PaveStyle
{
    Standard = 0,
    Micro = 1,
    SharedProng = 2,
    Bead = 3,
    BrightCut = 4,
    French = 5,
    Scattered = 6,
    SingleRow = 7,
    DoubleRow = 8,
    MultiRow = 9
}

public enum AdvancedSettingStyle
{
    Flush = 0,
    Gypsy = 1,
    Tension = 2,
    Bar = 3,
    SharedProng = 4,
    Cluster = 5,
    Basket = 6,
    Gallery = 7,
    PegHead = 8,
    Custom = 9
}

/// <summary>The physical role of one generated solid, so callers can label parts and audit them.</summary>
public enum SettingPartKind
{
    Prong = 0,
    ProngBasket = 1,
    GalleryRail = 2,
    Bearing = 3,
    BezelWall = 4,
    BezelRim = 5,
    ChannelWall = 6,
    ChannelFloor = 7,
    Seat = 8,
    Bead = 9,
    BasePlate = 10,
    Decorative = 11,
    TensionBand = 12,
    ClusterArm = 13
}

/// <summary>How the stone rests: girdle on bearings, full bezel support, or pressure contact (tension).</summary>
public enum StoneSeatMode
{
    GirdleBearings = 0,
    FullBezel = 1,
    PavilionBearing = 2,
    ChannelGroove = 3,
    PressureContact = 4
}

/// <summary>Explicit placement, independent of tip style. Side pairs sit at -45/0/45 and 135/180/225 degrees
/// about the local +X axis. These are angular positions on the actual outline, not equal arc spacing.</summary>
public enum ProngLayout { Uniform = 0, SixSidePairs = 1 }
