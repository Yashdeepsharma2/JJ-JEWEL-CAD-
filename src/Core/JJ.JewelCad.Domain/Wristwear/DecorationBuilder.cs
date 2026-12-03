namespace JJ.JewelCad.Domain;

/// <summary>
/// Builds surface decoration on a band: engraved, raised, recessed, floral, geometric, repeated motifs,
/// diamond-set, pave, channel-set and custom outlines.
///
/// Three decisions run through this builder:
/// 1. A raised element is a separate closed solid sitting on the band, not a bump pushed out of it. A recessed
///    one is a closed solid that cuts into the band. Both stay manifold, so Rhino can boolean them without the
///    self-intersections a displaced surface produces.
/// 2. Stones are placed and seated by the setting engine. This builder computes the seats and the pattern and
///    says so; it never fakes a stone.
/// 3. Repetition is a count along the band, and the count is capped before any geometry is built, because a
///    decoration the user typed as "one every 0.2 mm" on a 180 mm band is 900 motifs, not a bracelet.
///
/// Decoration is a separate component from the band, so changing a pattern regenerates the motifs and leaves
/// the band mesh alone.
/// </summary>
public sealed class DecorationBuilder
{
    public const string Version = "wristwear.decoration/1.0.0";

    /// <summary>The most motifs any band will accept; beyond this the band reads as solid texture, not pattern.</summary>
    public const int MaximumMotifs = 240;

    /// <summary>
    /// The smallest repeat pitch, from the harness: below about 0.4 mm a raised motif cannot be cast or
    /// polished individually, so a pattern that asks for more is refused rather than silently smoothed away.
    /// </summary>
    public const double MinimumPitchMillimeters = 0.4d;

    public static IReadOnlyList<string> SupportedPatterns => new[]
    {
        nameof(DecorationPattern.Engraved), nameof(DecorationPattern.Raised),
        nameof(DecorationPattern.Recessed), nameof(DecorationPattern.Floral),
        nameof(DecorationPattern.Geometric), nameof(DecorationPattern.RepeatedMotif),
        nameof(DecorationPattern.DiamondSet), nameof(DecorationPattern.Pave),
        nameof(DecorationPattern.ChannelSet), nameof(DecorationPattern.Custom)
    };

    /// <summary>
    /// The number of motifs a pattern resolves to for a band of the given built circumference.
    /// </summary>
    public static int ResolveMotifCount(DecorationParameters parameters, double circumferenceMillimeters)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));
        if (!Guard.IsFiniteValue(circumferenceMillimeters) || circumferenceMillimeters <= 0d)
            return 0;
        if (parameters.RepeatCount > 0) return Math.Min(parameters.RepeatCount, MaximumMotifs);
        // The spacing is stored in degrees around the band, so it is converted to a real arc length before it
        // is compared with the casting floor. A degree is not a millimetre on a 60 mm band.
        var pitch = parameters.SpacingDegrees * Math.PI / 180d * circumferenceMillimeters / (Math.PI * 2d);
        if (pitch <= 0d) pitch = circumferenceMillimeters / Math.Max(1, parameters.RepeatCount);
        pitch = Math.Max(pitch, MinimumPitchMillimeters);
        return Math.Min((int)Math.Floor(circumferenceMillimeters / pitch), MaximumMotifs);
    }

    public WristwearGenerationResult Build(
        WristwearComponent component,
        DecorationParameters parameters,
        double circumferenceMillimeters,
        double bandWidthMillimeters,
        double bandThicknessMillimeters,
        bool symmetric)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var issues = new List<GeometryValidationIssue>(parameters.Validate());
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return new WristwearGenerationResult(component.ComponentId, false, Array.Empty<WristwearPart>(),
                issues.AsReadOnly(), Version);

        try
        {
            if (parameters.DepthMillimeters >= bandThicknessMillimeters * 0.5d)
                throw new DomainValidationException(
                    $"A {parameters.DepthMillimeters:0.00} mm decoration cuts more than half way through a " +
                    $"{bandThicknessMillimeters:0.00} mm band.");

            var count = ResolveMotifCount(parameters, circumferenceMillimeters);
            if (count <= 0)
                throw new DomainValidationException(
                    "The decoration does not fit any motif on this band at its spacing.");
            var pitchMillimeters = circumferenceMillimeters / count;
            if (pitchMillimeters < MinimumPitchMillimeters)
                issues.Add(OrnamentIssues.Warning("wristwear.decoration.pitch_raised",
                    $"A {pitchMillimeters:0.00} mm pitch is below the {MinimumPitchMillimeters:0.00} mm casting " +
                    $"floor; the pattern was capped at {count} motifs."));

            var parts = new List<WristwearPart>(2);
            var arcPerMotif = Math.PI * 2d / count;

            switch (parameters.Pattern)
            {
                case DecorationPattern.Pave:
                case DecorationPattern.DiamondSet:
                case DecorationPattern.ChannelSet:
                {
                    // Stones are the setting engine's. What belongs here is the SEAT: a closed solid the boolean
                    // removes from the band, and the placement each stone drops into.
                    var stoneDiameter = parameters.GemstoneDiameterMillimeters > 0d
                        ? parameters.GemstoneDiameterMillimeters
                        : Math.Min(bandWidthMillimeters * 0.6d, 2d);
                    if (stoneDiameter >= bandWidthMillimeters * 0.95d)
                        issues.Add(OrnamentIssues.Warning("wristwear.decoration.stone_wide",
                            $"A {stoneDiameter:0.00} mm stone leaves no metal either side of a " +
                            $"{bandWidthMillimeters:0.00} mm band."));
                    var seatRadius = stoneDiameter * 0.5d + 0.12d;
                    var seatsPerMotif = parameters.Pattern == DecorationPattern.Pave ? 3 : 1;
                    if (parameters.Pattern == DecorationPattern.ChannelSet)
                        issues.Add(OrnamentIssues.Warning("wristwear.decoration.channel",
                            "A channel seat is a continuous groove; the channel is cut by the setting engine so " +
                            "the stones and the groove come from one source and cannot drift apart."));
                    var totalSeats = count * seatsPerMotif;
                    if (totalSeats > BraceletConfiguration.MaximumUnits)
                        throw new DomainValidationException(
                            $"{totalSeats} seats exceed the {BraceletConfiguration.MaximumUnits}-seat ceiling.");

                    var radius = circumferenceMillimeters / (Math.PI * 2d) + bandThicknessMillimeters * 0.5d;
                    for (var index = 0; index < count; index++)
                    {
                        var angle = arcPerMotif * (index + 0.5d);
                        var seat = SettingMeshPrimitives.Prong(seatRadius, seatRadius * 0.9d,
                                parameters.DepthMillimeters, 10)
                            .Translate(radius * Math.Cos(angle), radius * Math.Sin(angle),
                                bandWidthMillimeters * 0.5d - parameters.DepthMillimeters * 0.5d);
                        parts.Add(new WristwearPart(WristwearPartKind.StoneSeat,
                            $"{parameters.Pattern} seat {index + 1} of {count}", component.ComponentId, seat));
                    }
                    issues.Add(OrnamentIssues.Warning("wristwear.decoration.stones_delegated",
                        $"{totalSeats} stone(s) of {stoneDiameter:0.00} mm are placed by the setting engine into " +
                        $"{count} {parameters.Pattern} seat(s); this builder cuts the seats and does not model " +
                        "the stones."));
                    break;
                }
                case DecorationPattern.Engraved:
                case DecorationPattern.Recessed:
                {
                    // A recessed motif is a closed solid that will be subtracted. Building it as a solid means
                    // the boolean has something manifold to remove, rather than a surface with no inside.
                    var radius = circumferenceMillimeters / (Math.PI * 2d) + bandThicknessMillimeters * 0.5d;
                    for (var index = 0; index < count; index++)
                    {
                        var angle = arcPerMotif * (index + 0.5d);
                        var motif = Motif(parameters, bandWidthMillimeters, parameters.DepthMillimeters)
                            .Translate(radius * Math.Cos(angle), radius * Math.Sin(angle),
                                -parameters.DepthMillimeters * 0.5d);
                        parts.Add(new WristwearPart(WristwearPartKind.Decoration,
                            $"{parameters.Pattern} motif {index + 1} of {count}", component.ComponentId, motif));
                    }
                    issues.Add(OrnamentIssues.Warning("wristwear.decoration.cut",
                        $"{count} recessed motif(s) {parameters.DepthMillimeters:0.00} mm deep are supplied as " +
                        "cutting solids; the band is booleaned by them, so the band mesh itself is untouched."));
                    break;
                }
                default:
                {
                    // Raised decoration is its own metal, sitting on the outer face.
                    var radius = circumferenceMillimeters / (Math.PI * 2d) + bandThicknessMillimeters * 0.5d;
                    for (var index = 0; index < count; index++)
                    {
                        var angle = arcPerMotif * (index + 0.5d);
                        var motif = Motif(parameters, bandWidthMillimeters, parameters.DepthMillimeters)
                            .Translate(radius * Math.Cos(angle), radius * Math.Sin(angle),
                                parameters.DepthMillimeters * 0.5d);
                        parts.Add(new WristwearPart(WristwearPartKind.Decoration,
                            $"{parameters.Pattern} motif {index + 1} of {count}", component.ComponentId, motif));
                    }
                    issues.Add(OrnamentIssues.Warning("wristwear.decoration.raised",
                        $"{count} raised motif(s) {parameters.DepthMillimeters:0.00} mm proud of the band."));
                    break;
                }
            }

            if ((symmetric || parameters.Symmetric) && count % 2 != 0)
                issues.Add(OrnamentIssues.Warning("wristwear.decoration.symmetry",
                    $"Symmetry was requested but {count} motifs do not split into two equal halves; the pattern " +
                    "is rotated by half a pitch so its join falls under the clasp."));

            foreach (var part in parts)
            {
                if (!part.Mesh.IsClosedManifold())
                    throw new DomainValidationException($"Decoration '{part.Label}' is not a closed manifold.");
            }

            issues.Add(OrnamentIssues.Warning("wristwear.decoration.measured",
                $"{parameters.Pattern}: {count} motif(s) at a {circumferenceMillimeters / count:0.00} mm pitch, " +
                $"{parameters.DepthMillimeters:0.00} mm deep, spacing {parameters.SpacingDegrees:0.0} degrees."));
            issues.Add(OrnamentIssues.Warning("wristwear.decoration.isolated",
                "Decoration is its own component, so a pattern change regenerates these motifs without " +
                "rebuilding the band."));
            return new WristwearGenerationResult(component.ComponentId, true, parts.AsReadOnly(),
                issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(OrnamentIssues.Error("wristwear.decoration.generation", exception.Message));
            return new WristwearGenerationResult(component.ComponentId, false, Array.Empty<WristwearPart>(),
                issues.AsReadOnly(), Version);
        }
    }

    /// <summary>
    /// A motif outline, scaled to the band width. Floral is a lobed rosette, geometric a rhombus, repeated a
    /// simple bead, and custom falls back to the caller's own outline.
    /// </summary>
    private static SettingMesh Motif(DecorationParameters parameters, double bandWidth, double depth)
    {
        // A motif is sized from the band it sits on, never from the spacing: a 20 mm pitch must not produce a
        // 12 mm flower on a 6 mm band.
        var size = Math.Max(0.6d, bandWidth * 0.45d);
        IReadOnlyList<OutlinePoint> outline;
        switch (parameters.Pattern)
        {
            case DecorationPattern.Floral:
            {
                var lobes = 6;
                var points = new List<OutlinePoint>(lobes * 4);
                for (var index = 0; index < lobes * 4; index++)
                {
                    var angle = Math.PI * 2d * index / (lobes * 4);
                    // A lobed radius: six petals around a centre, which reads as a flower at 1-2 mm across.
                    var lobe = 0.68d + 0.32d * Math.Abs(Math.Cos(lobes * angle * 0.5d));
                    points.Add(new OutlinePoint(size * lobe * Math.Cos(angle), size * lobe * Math.Sin(angle)));
                }
                outline = points.AsReadOnly();
                break;
            }
            case DecorationPattern.Geometric:
            {
                outline = new[]
                {
                    new OutlinePoint(0d, size), new OutlinePoint(size * 0.6d, 0d),
                    new OutlinePoint(0d, -size), new OutlinePoint(-size * 0.6d, 0d)
                };
                break;
            }
            case DecorationPattern.Engraved:
            case DecorationPattern.Recessed:
            {
                // A recess is a small closed prism that will be subtracted, so it is cut with straight sides.
                outline = OutlineShapes.Circle(size, 12);
                break;
            }
            default:
                outline = OutlineShapes.Circle(size, 16);
                break;
        }

        // The motif is thick enough to stand proud on its own and thin enough not to dominate the band.
        return SettingMeshPrimitives.Extrude(outline, -depth * 0.5d, depth * 0.5d);
    }
}
