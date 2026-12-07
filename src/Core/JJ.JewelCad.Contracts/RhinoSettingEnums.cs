namespace JJ.JewelCad.Contracts;

/// <summary>Closed set of typed setting operations. No script, path or free-form command field exists.</summary>
public enum RhinoSettingOperationKind
{
    CreateSetting = 0,
    RegenerateSetting = 1,
    InspectSetting = 2,
    RemoveSetting = 3
}

/// <summary>Wire mirror of <c>JJ.JewelCad.Domain.SettingCategory</c> (kept separate so the wire format is explicit).</summary>
public enum RhinoSettingCategory
{
    Prong = 0,
    Bezel = 1,
    Channel = 2,
    Pave = 3,
    Advanced = 4
}

public enum RhinoSettingProngStyle
{
    Round = 0,
    Claw = 1,
    V = 2,
    Flat = 3,
    Double = 4,
    Shared = 5,
    Custom = 6
}

public enum RhinoSettingProngTip
{
    Rounded = 0,
    Clawed = 1,
    VNotch = 2,
    Flat = 3,
    Split = 4
}

public enum RhinoSettingBezelStyle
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

public enum RhinoSettingChannelStyle
{
    Straight = 0,
    Curved = 1,
    Tapered = 2,
    SharedWall = 3,
    IndividualSeat = 4,
    Custom = 5
}

public enum RhinoSettingPaveStyle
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

public enum RhinoSettingAdvancedStyle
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

public enum RhinoSettingSeatMode
{
    GirdleBearings = 0,
    FullBezel = 1,
    PavilionBearing = 2,
    ChannelGroove = 3,
    PressureContact = 4
}

/// <summary>The stone snapshot a setting is built around, as sent over the wire.</summary>
public sealed class RhinoSettingStoneSnapshot
{
    public const int MinimumOutlinePoints = 8;
    public const int MaximumOutlinePoints = 512;

    public RhinoSettingStoneSnapshot(
        string gemstoneId,
        string displayName,
        double lengthMillimeters,
        double widthMillimeters,
        double heightMillimeters,
        double girdleHeightMillimeters,
        double pavilionDepthMillimeters,
        double[] outlineX,
        double[] outlineY,
        string stoneSignature)
    {
        GemstoneId = gemstoneId;
        DisplayName = displayName;
        LengthMillimeters = lengthMillimeters;
        WidthMillimeters = widthMillimeters;
        HeightMillimeters = heightMillimeters;
        GirdleHeightMillimeters = girdleHeightMillimeters;
        PavilionDepthMillimeters = pavilionDepthMillimeters;
        OutlineX = outlineX;
        OutlineY = outlineY;
        StoneSignature = stoneSignature;
    }

    public string GemstoneId { get; }
    public string DisplayName { get; }
    public double LengthMillimeters { get; }
    public double WidthMillimeters { get; }
    public double HeightMillimeters { get; }
    public double GirdleHeightMillimeters { get; }
    public double PavilionDepthMillimeters { get; }
    public double[] OutlineX { get; }
    public double[] OutlineY { get; }
    public string StoneSignature { get; }

    public string? Validate()
    {
        if ((GemstoneId is null || string.IsNullOrWhiteSpace(GemstoneId)) || GemstoneId.Length > 80 || GemstoneId.Any(char.IsControl))
            return "A setting stone requires a bounded gemstone id.";
        if ((DisplayName is null || string.IsNullOrWhiteSpace(DisplayName)) || DisplayName.Length > 160 || DisplayName.Any(char.IsControl))
            return "A setting stone requires a display name of at most 160 characters.";
        if (!IsMillimetres(LengthMillimeters, 0.2d, 80d)) return "Stone length must be finite and within [0.2, 80] mm.";
        if (!IsMillimetres(WidthMillimeters, 0.2d, 80d)) return "Stone width must be finite and within [0.2, 80] mm.";
        if (!IsMillimetres(HeightMillimeters, 0.1d, 80d)) return "Stone height must be finite and within [0.1, 80] mm.";
        if (!IsMillimetres(GirdleHeightMillimeters, 0d, 40d)) return "Stone girdle height must be finite and within [0, 40] mm.";
        if (!IsMillimetres(PavilionDepthMillimeters, 0d, 60d)) return "Stone pavilion depth must be finite and within [0, 60] mm.";
        if (OutlineX is null || OutlineY is null || OutlineX.Length != OutlineY.Length)
            return "The stone outline requires matching X and Y coordinate arrays.";
        if (OutlineX.Length < MinimumOutlinePoints || OutlineX.Length > MaximumOutlinePoints)
            return $"The stone outline requires {MinimumOutlinePoints}–{MaximumOutlinePoints} points.";
        for (var index = 0; index < OutlineX.Length; index++)
        {
            if (!IsBounded(OutlineX[index], -100d, 100d) || !IsBounded(OutlineY[index], -100d, 100d))
                return "The stone outline contains a non-finite or out-of-range coordinate (±100 mm max).";
        }
        if ((StoneSignature is null || string.IsNullOrWhiteSpace(StoneSignature)) || StoneSignature.Length > 200)
            return "A setting stone requires a signature of at most 200 characters.";
        if (WidthMillimeters > LengthMillimeters + 1e-6d)
            return "Stone width must not exceed its length.";
        return null;
    }

    internal static bool IsMillimetres(double value, double minimum, double maximum) =>
        IsBounded(value, minimum, maximum);

    internal static bool IsBounded(double value, double minimum, double maximum) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value >= minimum && value <= maximum;
}
