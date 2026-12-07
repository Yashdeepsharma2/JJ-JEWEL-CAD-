using System.Globalization;

namespace JJ.JewelCad.Contracts;

/// <summary>
/// The parameters for one wristwear component, flattened for the wire.
///
/// This is a transport shape, not the domain model. Everything the domain validates is validated again here,
/// because a bridge that trusts its input can be asked to build a 0.01 mm band by a stale client. The order of
/// <see cref="Validate"/> is the order of severity: identifiers, then dimensions, then the mechanism that
/// depends on those dimensions.
/// </summary>
public sealed class RhinoWristwearParameters
{
    public RhinoBandKind Kind { get; set; }
    public RhinoWristwearCategory Category { get; set; }

    /// <summary>The domain style name, e.g. "Oval" or "Hollow". Parsed by the host, never executed.</summary>
    public string Style { get; set; } = "Round";

    /// <summary>The band profile name, e.g. "DShape" or "Octagonal".</summary>
    public string Profile { get; set; } = "Round";

    public double InnerDiameterMillimeters { get; set; } = 65d;
    public double WidthMillimeters { get; set; } = 10d;
    public double ThicknessMillimeters { get; set; } = 4d;
    public double OvalRatio { get; set; } = 1d;
    public double TaperRatio { get; set; } = 1d;
    public int RadialSegments { get; set; } = 64;
    public bool Closed { get; set; } = true;
    public double WallThicknessMillimeters { get; set; } = 1.6d;

    /// <summary>A custom band section, if <see cref="Profile"/> is Custom. Pairs of (x, y) millimetres.</summary>
    public double[][]? CustomProfile { get; set; }

    // Bracelet sizing. The wrist circumference is DERIVED on the domain side, never sent as its own field:
    // sending both lets a client send two numbers that contradict each other.
    public double BraceletLengthMillimeters { get; set; } = 180d;
    public double FitAllowanceMillimeters { get; set; } = 12d;
    public double LinkLengthMillimeters { get; set; } = 5d;
    public double LinkWidthMillimeters { get; set; } = 3d;
    public double LinkThicknessMillimeters { get; set; } = 1.2d;
    public double LinkPitchMillimeters { get; set; } = 4.2d;
    public int Rows { get; set; } = 1;
    public double BeadDiameterMillimeters { get; set; }

    // Hinge
    public bool HasHinge { get; set; }
    public string HingeMechanism { get; set; } = "Barrel";
    public double KnuckleDiameterMillimeters { get; set; } = 3.2d;
    public double KnuckleLengthMillimeters { get; set; } = 5d;
    public double PinDiameterMillimeters { get; set; } = 1.4d;
    public int KnuckleCount { get; set; } = 2;
    public double OpeningAngleDegrees { get; set; }
    public double AxialClearanceMillimeters { get; set; } = 0.1d;
    public double AxisAngleRadians { get; set; }

    // Clasp
    public bool HasClasp { get; set; }
    public string ClaspMechanism { get; set; } = "Box";
    public double ClaspLengthMillimeters { get; set; } = 10d;
    public double ClaspWidthMillimeters { get; set; } = 5d;
    public double ClaspThicknessMillimeters { get; set; } = 2d;

    // Decoration
    public bool HasDecoration { get; set; }
    public string DecorationPattern { get; set; } = "Engraved";
    public double DecorationDepthMillimeters { get; set; } = 0.4d;
    public int DecorationRepeatCount { get; set; }
    public double DecorationSpacingDegrees { get; set; } = 15d;
    public bool DecorationSymmetric { get; set; } = true;

    // Stones
    public int StoneCount { get; set; }
    public double StoneDiameterMillimeters { get; set; }

    public string? GemstoneId { get; set; }
    public string? SettingId { get; set; }

    public IEnumerable<string> Warnings
    {
        get
        {
            if (HasClasp)
                yield return "Clasp geometry is a fit, not a mechanical strength certification: no opening load, " +
                             "spring force or security is claimed.";
            if (HasHinge)
                yield return "Hinge motion is simulated geometrically; it is not a mechanical performance " +
                             "certification.";
            if (HasHinge && HingeMechanism == "SpringLoaded")
                yield return "A spring-loaded hinge is represented by its axis only; no spring is modelled.";
            if (HasClasp && ClaspMechanism == "Magnetic")
                yield return "A magnetic clasp is represented by its body halves; no magnet or holding force " +
                             "is modelled.";
        }
    }

    /// <summary>Returns null when valid, or a single human-readable reason it is not.</summary>
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoBandKind), Kind)) return "The wristwear band kind is unsupported.";
        if (!Enum.IsDefined(typeof(RhinoWristwearCategory), Category))
            return "The wristwear category is unsupported.";
        if ((Style is null || string.IsNullOrWhiteSpace(Style)) || Style.Length > 40 || Style.Any(char.IsControl))
            return "A wristwear style name must be 1-40 printable characters.";
        if ((Profile is null || string.IsNullOrWhiteSpace(Profile)) || Profile.Length > 40 || Profile.Any(char.IsControl))
            return "A wristwear profile name must be 1-40 printable characters.";

        var dimensionError = CheckRange("inner diameter", InnerDiameterMillimeters, 0.001d, 200d);
        if (dimensionError is not null) return dimensionError;
        dimensionError = CheckRange("band width", WidthMillimeters, 0.5d, 100d);
        if (dimensionError is not null) return dimensionError;
        dimensionError = CheckRange("band thickness", ThicknessMillimeters, 0.2d, 40d);
        if (dimensionError is not null) return dimensionError;
        dimensionError = CheckRange("oval ratio", OvalRatio, 0.2d, 1d);
        if (dimensionError is not null) return dimensionError;
        dimensionError = CheckRange("taper ratio", TaperRatio, 0.001d, 1d);
        if (dimensionError is not null) return dimensionError;
        if (RadialSegments is < 8 or > 512) return "Radial segments must be within [8, 512].";

        if (Kind == RhinoBandKind.Kada)
        {
            if (Style == "Hollow")
            {
                dimensionError = CheckRange("wall thickness", WallThicknessMillimeters, 0.8d, 20d);
                if (dimensionError is not null) return $"A hollow kada needs a valid {dimensionError}";
                if (WallThicknessMillimeters * 2d >= ThicknessMillimeters)
                    return "Two walls do not fit inside the kada thickness, so there is no cavity.";
            }
        }

        if (CustomProfile is not null)
        {
            if (CustomProfile.Length is < 3 or > 512)
                return "A custom band profile needs 3 to 512 points.";
            foreach (var point in CustomProfile)
                if (point is null || point.Length != 2 ||
                    double.IsNaN(point[0]) || double.IsInfinity(point[0]) ||
                    double.IsNaN(point[1]) || double.IsInfinity(point[1]))
                    return "Every custom profile point needs two finite coordinates.";
        }
        if (Profile == "Custom" && CustomProfile is null)
            return "A custom band profile was selected but no outline was sent.";

        if (Kind == RhinoBandKind.Bracelet || Category == RhinoWristwearCategory.Bracelet
            || Category == RhinoWristwearCategory.Cuff)
        {
            dimensionError = CheckRange("bracelet length", BraceletLengthMillimeters, 120d, 300d);
            if (dimensionError is not null) return dimensionError;
            dimensionError = CheckRange("fit allowance", FitAllowanceMillimeters, 0d, 60d);
            if (dimensionError is not null) return dimensionError;
            if (FitAllowanceMillimeters >= BraceletLengthMillimeters)
                return "The fit allowance cannot use up the whole bracelet length.";
            if (LinkPitchMillimeters <= 0d || LinkPitchMillimeters > 20d)
                return "A link pitch must be within (0, 20] mm.";
            if (Rows is < 1 or > 5) return "A bracelet supports 1 to 5 rows.";
        }

        if (HasHinge)
        {
            if ((HingeMechanism is null || string.IsNullOrWhiteSpace(HingeMechanism)) || HingeMechanism.Length > 40 ||
                HingeMechanism.Any(char.IsControl))
                return "A hinge mechanism name must be 1-40 printable characters.";
            dimensionError = CheckRange("knuckle diameter", KnuckleDiameterMillimeters, 0.6d, 12d);
            if (dimensionError is not null) return dimensionError;
            dimensionError = CheckRange("knuckle length", KnuckleLengthMillimeters, 1d, 40d);
            if (dimensionError is not null) return dimensionError;
            dimensionError = CheckRange("pin diameter", PinDiameterMillimeters, 0.1d, 12d);
            if (dimensionError is not null) return dimensionError;
            if (PinDiameterMillimeters >= KnuckleDiameterMillimeters)
                return "A hinge pin must be smaller than the knuckle it turns in.";
            if (KnuckleDiameterMillimeters >= ThicknessMillimeters)
                return "A hinge knuckle must be thinner than the band it is set into.";
            if ((KnuckleDiameterMillimeters - PinDiameterMillimeters) * 0.5d < 0.15d)
                return "A hinge needs at least 0.15 mm of radial clearance or it is a press fit.";
            if (KnuckleCount is < 1 or > 8) return "A hinge supports 1 to 8 knuckles.";
            dimensionError = CheckRange("opening angle", OpeningAngleDegrees, 0d, 180d);
            if (dimensionError is not null) return dimensionError;
        }

        if (HasClasp)
        {
            if ((ClaspMechanism is null || string.IsNullOrWhiteSpace(ClaspMechanism)) || ClaspMechanism.Length > 40 ||
                ClaspMechanism.Any(char.IsControl))
                return "A clasp mechanism name must be 1-40 printable characters.";
            dimensionError = CheckRange("clasp length", ClaspLengthMillimeters, 2d, 40d);
            if (dimensionError is not null) return dimensionError;
            dimensionError = CheckRange("clasp width", ClaspWidthMillimeters, 1d, 30d);
            if (dimensionError is not null) return dimensionError;
            dimensionError = CheckRange("clasp thickness", ClaspThicknessMillimeters, 0.6d, 15d);
            if (dimensionError is not null) return dimensionError;
        }

        if (HasDecoration)
        {
            if ((DecorationPattern is null || string.IsNullOrWhiteSpace(DecorationPattern)) || DecorationPattern.Length > 40 ||
                DecorationPattern.Any(char.IsControl))
                return "A decoration pattern name must be 1-40 printable characters.";
            dimensionError = CheckRange("decoration depth", DecorationDepthMillimeters, 0.05d, 6d);
            if (dimensionError is not null) return dimensionError;
            if (DecorationDepthMillimeters >= ThicknessMillimeters * 0.5d)
                return "A decoration cannot cut more than half way through the band.";
            if (DecorationRepeatCount is < 0 or > 240)
                return "A decoration repeats at most 240 times.";
            dimensionError = CheckRange("decoration spacing", DecorationSpacingDegrees, 0.1d, 180d);
            if (dimensionError is not null) return dimensionError;
        }

        if (StoneCount is < 0 or > 64) return "A wristwear component carries at most 64 stones.";
        if (StoneCount > 0)
        {
            dimensionError = CheckRange("stone diameter", StoneDiameterMillimeters, 0.5d, 20d);
            if (dimensionError is not null) return dimensionError;
            if (StoneDiameterMillimeters >= WidthMillimeters)
                return "A stone must be narrower than the band that carries it.";
        }
        if (GemstoneId is not null && !IsStableId(GemstoneId))
            return "A linked gemstone id must be stable.";
        if (SettingId is not null && !IsStableId(SettingId))
            return "A linked setting id must be stable.";
        if (GemstoneId is not null && SettingId is null)
            return "A gemstone cannot be linked without a setting to sit in.";
        return null;
    }

    /// <summary>A short line for a log or a viewport note.</summary>
    public string Describe() =>
        string.Format(CultureInfo.InvariantCulture,
            "{0} {1} {2} profile, {3:0.00} mm inner, {4:0.0} x {5:0.00} mm",
            Category, Style, Profile, InnerDiameterMillimeters, WidthMillimeters, ThicknessMillimeters);

    public static bool IsStableId(string? value)
    {
        if (value is null) return false;
        if (value.Length == 36 && value[8] == '-' && value[13] == '-' && value[18] == '-' && value[23] == '-')
            return true;
        return value.Length == 32 && value.All(Uri.IsHexDigit);
    }

    private static string? CheckRange(string name, double value, double minimum, double maximum)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return $"A {name} must be a real number.";
        if (value < minimum || value > maximum)
            return $"A {name} of {value:0.###} mm is outside [{minimum:0.###}, {maximum:0.###}].";
        return null;
    }
}
