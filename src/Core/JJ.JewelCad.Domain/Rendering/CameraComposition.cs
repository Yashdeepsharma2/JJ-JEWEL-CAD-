using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// The standard product-photography camera angles.
///
/// <para>These are named compositions rather than arbitrary vectors because the whole point of a catalogue is that every piece is shot
/// the same way. A bracelets photographed from three degrees off the canonical three-quarter looks like a mistake; two photographed
/// from the same pose look like a set.</para>
/// </summary>
public enum CompositionAngle
{
    /// <summary>Straight up. Shows the top of a ring's setting and the spread of a stone.</summary>
    Top = 0,

    /// <summary>Straight ahead. The least flattering and the most literal: the form with no foreshortening.</summary>
    Front = 1,

    /// <summary>From the side, showing the shank profile or the drop of a pendant.</summary>
    Side = 2,

    /// <summary>Thirty-five degrees round and twenty up — the angle a jeweller's catalogue has used for a century.</summary>
    ThreeQuarter = 3,

    /// <summary>Close on a single stone, at ring height. Needs a long lens and a tight distance.</summary>
    Macro = 4,

    /// <summary>Low and close, so the piece sits above the horizon line. Makes a ring look like a hero object.</summary>
    Hero = 5,

    /// <summary>
    /// A square-on pair view for earrings, framed wide enough that both are in shot and neither is cropped.
    /// </summary>
    Pair = 6
}

/// <summary>How a piece is framed in the shot.</summary>
public enum FramingMode
{
    /// <summary>Zoom to the whole piece, whatever it is. The default and the safest.</summary>
    FitWholePiece = 0,

    /// <summary>Frame the setting and stone, ignoring the shank. For a centre stone.</summary>
    FitStone = 1,

    /// <summary>Frame a named component's own bounding box.</summary>
    FitComponent = 2,

    /// <summary>Use an explicit distance. Only for a shot the user has already framed by eye.</summary>
    FixedDistance = 3
}

/// <summary>
/// A camera composition: where the camera stands, what it looks at, and how the piece is fitted into the frame.
///
/// <para><b>Why this is separate from Phase 18's <c>CameraPose</c>.</b> A pose is one instant of a move. A composition is a shot — it
/// carries the framing rule, the lens and the projection, and it is what a catalogue reuses across pieces. The animation system drives a
/// pose; the scene system stores a composition. Both resolve to the same host calls.</para>
/// </summary>
public sealed record CameraComposition
{
    public const double MinimumLensMillimeters = 8d;
    public const double MaximumLensMillimeters = 300d;
    public const double MinimumDistanceMm = 1d;
    public const double MaximumDistanceMm = 20000d;

    private CameraComposition(
        string id,
        string name,
        CompositionAngle angle,
        FramingMode framing,
        double lensMillimeters,
        double azimuthDegrees,
        double elevationDegrees,
        double targetHeightFraction,
        double? fixedDistanceMm,
        string? focusedComponentId,
        double marginFraction)
    {
        Id = id;
        Name = name;
        Angle = angle;
        Framing = framing;
        LensMillimeters = lensMillimeters;
        AzimuthDegrees = azimuthDegrees;
        ElevationDegrees = elevationDegrees;
        TargetHeightFraction = targetHeightFraction;
        FixedDistanceMm = fixedDistanceMm;
        FocusedComponentId = focusedComponentId;
        MarginFraction = marginFraction;
    }

    public string Id { get; }
    public string Name { get; }
    public CompositionAngle Angle { get; }
    public FramingMode Framing { get; }

    /// <summary>Focal length in millimetres. Rhino's camera is specified as a 35 mm-equivalent lens length.</summary>
    public double LensMillimeters { get; }

    public double AzimuthDegrees { get; }
    public double ElevationDegrees { get; }

    /// <summary>
    /// Where the look-at point sits vertically within the piece's bounding box: 0 is its base, 1 its top.
    ///
    /// A ring's interest is in its top third, so most presets look slightly above centre. Looking at the exact centre of a ring leaves
    /// the setting in the upper third of the picture with dead space below it.
    /// </summary>
    public double TargetHeightFraction { get; }

    /// <summary>The distance, only when <see cref="Framing"/> is <see cref="FramingMode.FixedDistance"/>.</summary>
    public double? FixedDistanceMm { get; }

    /// <summary>The component to frame, only when <see cref="Framing"/> is <see cref="FramingMode.FitComponent"/>.</summary>
    public string? FocusedComponentId { get; }

    /// <summary>
    /// How much empty space to leave around the piece, as a fraction of the frame. 0.1 leaves a ten-percent border.
    ///
    /// A catalogue render with the piece touching the frame edge looks like a cropping error, so every preset leaves a border and the
    /// default is generous.
    /// </summary>
    public double MarginFraction { get; }

    /// <summary>A composition is fit-to-something or it names a distance; it cannot be neither.</summary>
    public bool HasResolvableFraming =>
        Framing switch
        {
            FramingMode.FixedDistance => FixedDistanceMm.HasValue,
            FramingMode.FitComponent => !(FocusedComponentId is null || string.IsNullOrWhiteSpace(FocusedComponentId)),
            _ => true
        };

    public static CameraComposition Create(
        string id,
        string name,
        CompositionAngle angle = CompositionAngle.ThreeQuarter,
        FramingMode framing = FramingMode.FitWholePiece,
        double lensMillimeters = 85d,
        double azimuthDegrees = 35d,
        double elevationDegrees = 20d,
        double targetHeightFraction = 0.55d,
        double? fixedDistanceMm = null,
        string? focusedComponentId = null,
        double marginFraction = 0.12d)
    {
        if (!Enum.IsDefined(typeof(CompositionAngle), angle))
            throw new DomainValidationException("The composition angle is unsupported.", nameof(angle));

        if (!Enum.IsDefined(typeof(FramingMode), framing))
            throw new DomainValidationException("The framing mode is unsupported.", nameof(framing));

        if (!Guard.IsFiniteValue(lensMillimeters) ||
            lensMillimeters < MinimumLensMillimeters ||
            lensMillimeters > MaximumLensMillimeters)
            throw new DomainValidationException(
                $"A focal length must be within [{MinimumLensMillimeters}, {MaximumLensMillimeters}] mm.",
                nameof(lensMillimeters));

        if (!Guard.IsFiniteValue(elevationDegrees) || elevationDegrees <= -90d || elevationDegrees >= 90d)
            throw new DomainValidationException(
                "Camera elevation must be strictly between -90 and 90 degrees. At the poles the up vector is undefined and the view " +
                "is degenerate.",
                nameof(elevationDegrees));

        if (!Guard.IsFiniteValue(targetHeightFraction) || targetHeightFraction < 0d || targetHeightFraction > 1d)
            throw new DomainValidationException("The target height fraction must be within [0, 1].", nameof(targetHeightFraction));

        if (!Guard.IsFiniteValue(marginFraction) || marginFraction < 0d || marginFraction >= 0.5d)
            throw new DomainValidationException(
                "The margin must be within [0, 0.5). Half the frame as border leaves no picture.",
                nameof(marginFraction));

        if (fixedDistanceMm is { } distance &&
            (!Guard.IsFiniteValue(distance) || distance < MinimumDistanceMm || distance > MaximumDistanceMm))
            throw new DomainValidationException(
                $"A fixed distance must be within [{MinimumDistanceMm}, {MaximumDistanceMm}] mm.",
                nameof(fixedDistanceMm));

        if (framing == FramingMode.FixedDistance && fixedDistanceMm is null)
            throw new DomainValidationException(
                "A fixed-distance composition must name the distance; otherwise there is nothing to position the camera at.",
                nameof(fixedDistanceMm));

        if (framing == FramingMode.FitComponent && (focusedComponentId is null || string.IsNullOrWhiteSpace(focusedComponentId)))
            throw new DomainValidationException(
                "A component-framed composition must name the component; otherwise there is nothing to frame.",
                nameof(focusedComponentId));

        return new CameraComposition(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 80),
            angle,
            framing,
            lensMillimeters,
            NormaliseDegrees(azimuthDegrees),
            elevationDegrees,
            targetHeightFraction,
            fixedDistanceMm,
            ValidationFinding.Optional(focusedComponentId, 120, nameof(focusedComponentId)),
            marginFraction);
    }

    public CameraComposition WithLens(double lensMillimeters) =>
        Create(Id, Name, Angle, Framing, lensMillimeters, AzimuthDegrees, ElevationDegrees,
            TargetHeightFraction, FixedDistanceMm, FocusedComponentId, MarginFraction);

    public CameraComposition WithAngle(double azimuthDegrees, double elevationDegrees) =>
        Create(Id, Name, Angle, Framing, LensMillimeters, azimuthDegrees, elevationDegrees,
            TargetHeightFraction, FixedDistanceMm, FocusedComponentId, MarginFraction);

    public CameraComposition WithFraming(FramingMode framing, double? fixedDistanceMm = null, string? focusedComponentId = null) =>
        Create(Id, Name, Angle, framing, LensMillimeters, AzimuthDegrees, ElevationDegrees,
            TargetHeightFraction, fixedDistanceMm, focusedComponentId, MarginFraction);

    public CameraComposition Renamed(string name) =>
        Create(Id, name, Angle, Framing, LensMillimeters, AzimuthDegrees, ElevationDegrees,
            TargetHeightFraction, FixedDistanceMm, FocusedComponentId, MarginFraction);

    /// <summary>Normalises an angle into [0, 360). A negative azimuth is a legal heading, not an error.</summary>
    private static double NormaliseDegrees(double degrees)
    {
        if (!Guard.IsFiniteValue(degrees)) return 0d;
        var wrapped = degrees % 360d;
        return wrapped < 0d ? wrapped + 360d : wrapped;
    }
}

/// <summary>
/// The shipped compositions, one per product-catalogue need.
///
/// <para><b>Why the lenses differ.</b> A long lens at distance flattens perspective and is what flatters jewellery: the far side of a
/// ring does not taper. A short lens exaggerates and is used deliberately for a hero shot where the foreground prong should loom. The
/// presets encode that judgement so a user does not have to rediscover it.</para>
/// </summary>
public static class CameraCompositions
{
    public const string TopId = "jj.composition.top";
    public const string FrontId = "jj.composition.front";
    public const string SideId = "jj.composition.side";
    public const string ThreeQuarterId = "jj.composition.threequarter";
    public const string MacroId = "jj.composition.macro";
    public const string HeroId = "jj.composition.hero";
    public const string PairId = "jj.composition.pair";
    public const string NecklaceId = "jj.composition.necklace";
    public const string BraceletId = "jj.composition.bracelet";

    public static IReadOnlyList<CameraComposition> All { get; } = Array.AsReadOnly(new[]
    {
        CameraComposition.Create(TopId, "Top", CompositionAngle.Top, lensMillimeters: 90d,
            azimuthDegrees: 0d, elevationDegrees: 88d, targetHeightFraction: 0.5d),

        CameraComposition.Create(FrontId, "Front", CompositionAngle.Front, lensMillimeters: 100d,
            azimuthDegrees: 0d, elevationDegrees: 2d, targetHeightFraction: 0.5d),

        CameraComposition.Create(SideId, "Side", CompositionAngle.Side, lensMillimeters: 100d,
            azimuthDegrees: 90d, elevationDegrees: 5d, targetHeightFraction: 0.5d),

        CameraComposition.Create(ThreeQuarterId, "Three-quarter", CompositionAngle.ThreeQuarter,
            lensMillimeters: 85d, azimuthDegrees: 35d, elevationDegrees: 20d, targetHeightFraction: 0.55d),

        // A macro shot is framed on the stone, not the piece, and uses a long lens so the stone fills the frame without the camera
        // getting so close that it clips the setting in front of it.
        CameraComposition.Create(MacroId, "Macro stone", CompositionAngle.Macro,
            framing: FramingMode.FitStone, lensMillimeters: 135d,
            azimuthDegrees: 30d, elevationDegrees: 25d, targetHeightFraction: 0.5d, marginFraction: 0.06d),

        // A short lens and a low angle: the deliberate distortion that makes a hero shot read as dramatic.
        CameraComposition.Create(HeroId, "Hero", CompositionAngle.Hero, lensMillimeters: 50d,
            azimuthDegrees: 25d, elevationDegrees: 8d, targetHeightFraction: 0.6d, marginFraction: 0.15d),

        CameraComposition.Create(PairId, "Earring pair", CompositionAngle.Pair, lensMillimeters: 100d,
            azimuthDegrees: 0d, elevationDegrees: 8d, targetHeightFraction: 0.5d, marginFraction: 0.18d),

        CameraComposition.Create(NecklaceId, "Necklace presentation", CompositionAngle.ThreeQuarter,
            lensMillimeters: 70d, azimuthDegrees: 20d, elevationDegrees: 12d,
            targetHeightFraction: 0.5d, marginFraction: 0.1d),

        CameraComposition.Create(BraceletId, "Bracelet presentation", CompositionAngle.ThreeQuarter,
            lensMillimeters: 80d, azimuthDegrees: 40d, elevationDegrees: 25d,
            targetHeightFraction: 0.5d, marginFraction: 0.14d)
    });

    public static CameraComposition? ById(string id) =>
        All.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// The composition that best suits a category, so "suggest the best camera angle for this bracelet" has an answer that is a
    /// considered default rather than a model's guess.
    /// </summary>
    public static CameraComposition ForCategory(PresentationCategory category) =>
        category switch
        {
            PresentationCategory.Ring => ById(ThreeQuarterId)!,
            PresentationCategory.EngagementRing => ById(MacroId)!,
            PresentationCategory.Earrings => ById(PairId)!,
            PresentationCategory.Pendant => ById(ThreeQuarterId)!,
            PresentationCategory.Necklace => ById(NecklaceId)!,
            PresentationCategory.Bracelet => ById(BraceletId)!,
            PresentationCategory.Bangle => ById(BraceletId)!,
            PresentationCategory.Kada => ById(BraceletId)!,
            _ => ById(ThreeQuarterId)!
        };
}

/// <summary>
/// What kind of jewellery a scene is for.
///
/// <para>Separate from a design's ornament type because it drives presentation choices — camera, lighting, background — not geometry.
/// A kada is modelled by the wristwear tools; it is <em>photographed</em> with a bracelet composition and a low raking light.</para>
/// </summary>
public enum PresentationCategory
{
    Ring = 0,
    EngagementRing = 1,
    Earrings = 2,
    Pendant = 3,
    Necklace = 4,
    Bracelet = 5,
    Bangle = 6,
    Kada = 7,
    Brooch = 8,
    Other = 9
}

/// <summary>
/// Resolves a composition into the numbers the host needs.
///
/// <para><b>What this does.</b> Given the piece's bounding box and a composition, it computes the camera position, the look-at point and
/// the distance that frames the piece at the requested margin. This is arithmetic on a box, done here rather than in the plugin, so the
/// same composition resolves identically for a preview and an export.</para>
///
/// <para><b>What it approximates.</b> The framing uses the vertical field of view of a 36 mm-wide sensor, which is the convention a 35
/// mm-equivalent lens length implies. Rhino's own <c>ZoomBoundingBox</c> will frame a piece exactly, and the host uses that for
/// <see cref="FramingMode.FitWholePiece"/>. This resolver exists for the cases the host cannot cover — a fixed distance, a component, a
/// stone — and for computing where the camera should stand so the shot can be previewed before a document exists.</para>
/// </summary>
public static class CameraFraming
{
    /// <summary>The sensor height used to convert a lens length to a field of view. 36 mm wide, 3:2, so 24 mm high.</summary>
    public const double SensorHeightMm = 24d;

    /// <summary>Half the vertical field of view, in radians, for a lens length.</summary>
    public static double HalfVerticalFieldOfView(double lensMillimeters)
    {
        if (!Guard.IsFiniteValue(lensMillimeters) || lensMillimeters <= 0d)
            throw new DomainValidationException("A focal length must be greater than zero.", nameof(lensMillimeters));

        return Math.Atan(SensorHeightMm / (2d * lensMillimeters));
    }

    /// <summary>
    /// The distance at which a sphere of the given radius fills the frame minus its margin.
    ///
    /// The margin is applied to the radius rather than to the distance so a ten-percent border means the same thing at every lens
    /// length, which it does not if the distance is scaled instead.
    /// </summary>
    public static double DistanceForRadius(double radiusMillimeters, double lensMillimeters, double marginFraction)
    {
        if (!Guard.IsFiniteValue(radiusMillimeters) || radiusMillimeters <= 0d)
            throw new DomainValidationException("The piece must have a radius greater than zero.", nameof(radiusMillimeters));

        if (!Guard.IsFiniteValue(marginFraction) || marginFraction < 0d || marginFraction >= 0.5d)
            throw new DomainValidationException("The margin must be within [0, 0.5).", nameof(marginFraction));

        var fill = 1d - marginFraction;
        var halfAngle = HalfVerticalFieldOfView(lensMillimeters);

        // The bounding sphere must fit inside the frustum's half-angle after the margin is taken off.
        return radiusMillimeters / (fill * Math.Tan(halfAngle));
    }

    /// <summary>
    /// The camera position for a composition looking at a target from a given distance.
    ///
    /// Elevation is measured from the horizontal plane, so 0 sits level with the target and 88 is almost overhead.
    /// </summary>
    public static (double X, double Y, double Z) Position(
        (double X, double Y, double Z) target,
        double distanceMillimeters,
        double azimuthDegrees,
        double elevationDegrees)
    {
        if (!Guard.IsFiniteValue(distanceMillimeters) || distanceMillimeters <= 0d)
            throw new DomainValidationException("The distance must be greater than zero.", nameof(distanceMillimeters));

        if (!Guard.IsFiniteValue(elevationDegrees) || elevationDegrees <= -90d || elevationDegrees >= 90d)
            throw new DomainValidationException("Elevation must be strictly between -90 and 90 degrees.", nameof(elevationDegrees));

        var azimuth = azimuthDegrees * Math.PI / 180d;
        var elevation = elevationDegrees * Math.PI / 180d;
        var horizontal = distanceMillimeters * Math.Cos(elevation);

        return (
            target.X + (horizontal * Math.Cos(azimuth)),
            target.Y + (horizontal * Math.Sin(azimuth)),
            target.Z + (distanceMillimeters * Math.Sin(elevation)));
    }

    /// <summary>The look-at point for a piece, raised within its bounding box by the composition's target height fraction.</summary>
    public static (double X, double Y, double Z) Target(
        (double X, double Y, double Z) minimum,
        (double X, double Y, double Z) maximum,
        double heightFraction)
    {
        if (!Guard.IsFiniteValue(heightFraction) || heightFraction < 0d || heightFraction > 1d)
            throw new DomainValidationException("The target height fraction must be within [0, 1].", nameof(heightFraction));

        return (
            (minimum.X + maximum.X) / 2d,
            (minimum.Y + maximum.Y) / 2d,
            minimum.Z + ((maximum.Z - minimum.Z) * heightFraction));
    }

    /// <summary>
    /// The radius of the sphere enclosing a bounding box, which is what the framing distance is computed from.
    ///
    /// The diagonal rather than the longest side: a necklace laid flat is wide and shallow, and framing on its width crops its depth the
    /// moment the camera moves round.
    /// </summary>
    public static double BoundingRadius(
        (double X, double Y, double Z) minimum,
        (double X, double Y, double Z) maximum)
    {
        var dx = maximum.X - minimum.X;
        var dy = maximum.Y - minimum.Y;
        var dz = maximum.Z - minimum.Z;

        var isValid = Guard.IsFiniteValue(dx) && Guard.IsFiniteValue(dy) && Guard.IsFiniteValue(dz);
        if (!isValid)
            throw new DomainValidationException("The bounding box is not finite.", nameof(minimum));

        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)) / 2d;
    }

    /// <summary>
    /// Resolves a composition against a piece's bounding box into the numbers the host applies.
    ///
    /// Returns null for a degenerate box, with the reason, rather than a camera at a nonsense position.
    /// </summary>
    public static ResolvedComposition? Resolve(
        CameraComposition composition,
        (double X, double Y, double Z) minimum,
        (double X, double Y, double Z) maximum,
        out string? refusal)
    {
        if (composition is null) throw new ArgumentNullException(nameof(composition));

        refusal = null;

        if (!composition.HasResolvableFraming)
        {
            refusal = composition.Framing switch
            {
                FramingMode.FixedDistance =>
                    "This composition asks for a fixed distance but names none, so the camera has no position.",
                FramingMode.FitComponent =>
                    "This composition asks to frame a component but names none, so there is nothing to frame.",
                _ => "This composition has no resolvable framing."
            };

            return null;
        }

        var radius = BoundingRadius(minimum, maximum);
        if (radius <= 0d)
        {
            refusal =
                "The piece has no extent, so it cannot be framed. A camera framed on an empty design would photograph whatever " +
                "happened to be behind it.";
            return null;
        }

        var target = Target(minimum, maximum, composition.TargetHeightFraction);

        var distance = composition.Framing == FramingMode.FixedDistance
            ? composition.FixedDistanceMm!.Value
            : DistanceForRadius(radius, composition.LensMillimeters, composition.MarginFraction);

        var position = Position(target, distance, composition.AzimuthDegrees, composition.ElevationDegrees);

        return new ResolvedComposition(
            composition.Id,
            position,
            target,
            distance,
            radius,
            composition.LensMillimeters);
    }

    /// <summary>
    /// Whether the composition's target lies inside the piece's box, which it must if the shot is to be of the piece.
    /// </summary>
    public static bool TargetInsidePiece(
        CameraComposition composition,
        (double X, double Y, double Z) minimum,
        (double X, double Y, double Z) maximum)
    {
        if (composition is null) throw new ArgumentNullException(nameof(composition));

        var target = Target(minimum, maximum, composition.TargetHeightFraction);

        return target.X >= minimum.X && target.X <= maximum.X &&
               target.Y >= minimum.Y && target.Y <= maximum.Y &&
               target.Z >= minimum.Z && target.Z <= maximum.Z;
    }
}

/// <summary>A composition resolved to concrete numbers the host can apply.</summary>
public sealed record ResolvedComposition
{
    internal ResolvedComposition(
        string compositionId,
        (double X, double Y, double Z) cameraPosition,
        (double X, double Y, double Z) target,
        double distanceMillimeters,
        double boundingRadiusMm,
        double lensMillimeters)
    {
        CompositionId = compositionId;
        CameraX = cameraPosition.X;
        CameraY = cameraPosition.Y;
        CameraZ = cameraPosition.Z;
        TargetX = target.X;
        TargetY = target.Y;
        TargetZ = target.Z;
        DistanceMillimeters = distanceMillimeters;
        BoundingRadiusMm = boundingRadiusMm;
        LensMillimeters = lensMillimeters;
    }

    public string CompositionId { get; }
    public double CameraX { get; }
    public double CameraY { get; }
    public double CameraZ { get; }
    public double TargetX { get; }
    public double TargetY { get; }
    public double TargetZ { get; }
    public double DistanceMillimeters { get; }
    public double BoundingRadiusMm { get; }
    public double LensMillimeters { get; }
}
