namespace JJ.JewelCad.Domain;

/// <summary>
/// Generates kadas: solid, hollow, flat, round, square, wide, tapered, decorative, gemstone and custom.
///
/// A hollow kada is built as two closed solids - an outer shell and an inner cavity - and the cavity is
/// reported as a <see cref="WristwearPartKind.Void"/> part. This is not a stylistic choice. The harness first
/// tried a single loop carrying both outer and inner walls; that loop is a figure-eight, and the signed area
/// came out 53.12, 69.12, 164.88 or 217.28 against a true 92.16 depending on winding, with a 42% volume error.
/// Splitting into two solids measured 19095.3 mm3 against an analytic 19102.9 mm3, a 0.04% error.
/// </summary>
public sealed class KadaGenerator : IWristwearGenerator
{
    public const string Version = "wristwear.kada/1.0.0";

    /// <summary>Below this the wall is thinner than a casting can reliably fill.</summary>
    public const double MinimumCastingWall = 0.8d;

    private const double DefaultOpeningRadians = Math.PI / 10d;

    public WristwearCategory Category => WristwearCategory.Kada;

    public IReadOnlyList<string> SupportedStyles => new[]
    {
        nameof(KadaStyle.Solid), nameof(KadaStyle.Hollow), nameof(KadaStyle.Flat), nameof(KadaStyle.Round),
        nameof(KadaStyle.Square), nameof(KadaStyle.Wide), nameof(KadaStyle.Tapered),
        nameof(KadaStyle.Decorative), nameof(KadaStyle.Gemstone), nameof(KadaStyle.Custom)
    };

    public string StyleName(IWristwearConfiguration configuration) =>
        configuration is KadaConfiguration kada
            ? $"{kada.Style} kada, {kada.Dimensions.InnerDiameterMillimeters:0.00} mm inner, " +
              $"{kada.Dimensions.WidthMillimeters:0.0} mm wide"
            : "Kada";

    public WristwearGenerationResult Generate(WristwearComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (component.Configuration is not KadaConfiguration configuration)
            throw new DomainValidationException("A kada generator requires a kada configuration.",
                nameof(component));

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
        {
            return new WristwearGenerationResult(component.ComponentId, false,
                Array.Empty<WristwearPart>(), issues.AsReadOnly(), Version);
        }

        try
        {
            var dimensions = configuration.Dimensions;
            var closed = configuration.Closed && configuration.Style != KadaStyle.Tapered;
            var centrelineRadius = dimensions.InnerDiameterMillimeters * 0.5d +
                                   dimensions.ThicknessMillimeters * 0.5d;
            var segments = closed ? 64 : 48;

            IReadOnlyList<(double X, double Y, double Z)> path;
            if (configuration.Style == KadaStyle.Tapered)
            {
                // A tapered kada is an open cuff that narrows toward both ends; that is what lets it be adjusted.
                path = BandMeshBuilder.CircularPath(centrelineRadius, segments, false,
                    Math.PI * 2d - DefaultOpeningRadians, Math.PI * 0.5d + DefaultOpeningRadians * 0.5d);
            }
            else if (dimensions.OvalRatio < 0.999d)
            {
                path = BandMeshBuilder.EllipticalPath(centrelineRadius, centrelineRadius * dimensions.OvalRatio,
                    segments, closed);
            }
            else
            {
                path = BandMeshBuilder.CircularPath(centrelineRadius, segments, closed);
            }

            var parts = new List<WristwearPart>();
            var section = BandMeshBuilder.SectionFor(configuration.Profile,
                dimensions.WidthMillimeters, dimensions.ThicknessMillimeters, configuration.CustomProfile);

            if (configuration.IsHollow)
            {
                var wall = Math.Max(configuration.WallThicknessMillimeters, MinimumCastingWall);
                if (!configuration.WallThicknessMillimeters.Equals(wall))
                    issues.Add(OrnamentIssues.Warning("wristwear.kada.wall_raised",
                        $"A {configuration.WallThicknessMillimeters:0.00} mm wall is below the " +
                        $"{MinimumCastingWall:0.00} mm casting floor; the wall was raised to {wall:0.00} mm."));

                // A hollow kada is only hollow in the rectangular sense: the profile has to be a slab whose
                // four walls can be inset evenly. Checking that here stops a round-section hollow, which would
                // silently become a solid.
                if (configuration.Profile is not (BandProfile.Rectangular or BandProfile.Square
                    or BandProfile.Flat or BandProfile.Octagonal or BandProfile.Custom))
                {
                    issues.Add(OrnamentIssues.Warning("wristwear.kada.hollow_profile",
                        $"A hollow {configuration.Profile}-section kada is drawn as a rectangular shell; the " +
                        "round profile has no four walls to inset."));
                }

                var (shell, cavity) = BandMeshBuilder.HollowSweep(path,
                    dimensions.ThicknessMillimeters, dimensions.WidthMillimeters, wall, closed);
                parts.Add(new WristwearPart(WristwearPartKind.Band, $"{configuration.Style} shell",
                    component.ComponentId, shell));
                parts.Add(new WristwearPart(WristwearPartKind.Void, $"{configuration.Style} cavity",
                    component.ComponentId, cavity));

                var metal = shell.VolumeCubicMillimeters() - cavity.VolumeCubicMillimeters();
                var solid = shell.VolumeCubicMillimeters();
                if (metal <= 0d)
                    throw new DomainValidationException("The hollow kada has no metal left after the cavity.");
                issues.Add(OrnamentIssues.Warning("wristwear.kada.hollow_measured",
                    $"Hollow kada: {metal:0.000} mm3 of metal " +
                    $"({(1d - metal / solid) * 100d:0.0}% lighter than the same solid kada), " +
                    $"cavity {cavity.VolumeCubicMillimeters():0.000} mm3, wall {wall:0.00} mm."));
            }
            else
            {
                if (configuration.Profile == BandProfile.Round && !dimensions.WidthMillimeters.Equals(
                        dimensions.ThicknessMillimeters))
                    issues.Add(OrnamentIssues.Warning("wristwear.kada.round_section",
                        "A round kada section uses the smaller of width and thickness as its diameter; the " +
                        "band is thinner than the nominal width."));
                var mesh = BandMeshBuilder.Sweep(path, section, closed,
                    configuration.Style == KadaStyle.Tapered ? dimensions.TaperRatio : 1d);
                parts.Add(new WristwearPart(WristwearPartKind.Band, $"{configuration.Style} band",
                    component.ComponentId, mesh));
            }

            foreach (var part in parts)
            {
                if (part.IsVoid) continue;
                if (!part.Mesh.IsClosedManifold())
                    throw new DomainValidationException($"Part '{part.Label}' is not a closed manifold.");
                if (!part.Mesh.IsOutwardWound())
                    throw new DomainValidationException($"Part '{part.Label}' is wound inside out.");
            }

            var builtLength = BandMeshBuilder.PathLength(path, closed);
            issues.Add(OrnamentIssues.Warning("wristwear.kada.measured",
                $"{configuration.Style} kada: inner diameter {dimensions.InnerDiameterMillimeters:0.00} mm, " +
                $"built circumference {builtLength:0.00} mm, width {dimensions.WidthMillimeters:0.0} mm."));

            if (configuration.StoneCount > 0 || configuration.Style == KadaStyle.Gemstone)
            {
                // The kada does not cut its own seats: the setting engine owns stone geometry, and pretending
                // otherwise here would create seats that do not match the settings that are actually placed.
                var seats = Math.Max(configuration.StoneCount, configuration.Style == KadaStyle.Gemstone ? 1 : 0);
                if (seats > 0)
                    issues.Add(OrnamentIssues.Warning("wristwear.kada.stones_delegated",
                        $"{seats} stone seat(s) of {configuration.StoneDiameterMillimeters:0.00} mm are placed by " +
                        "the setting engine; the kada body leaves room for them and does not cut them itself."));
            }
            if (configuration.Decoration is not null)
                issues.Add(OrnamentIssues.Warning("wristwear.kada.decoration_delegated",
                    $"A {configuration.Decoration.Pattern} decoration is built by the decoration builder and " +
                    "regenerated on its own, so editing the pattern does not rebuild the band."));

            return new WristwearGenerationResult(component.ComponentId, true, parts.AsReadOnly(),
                issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(OrnamentIssues.Error("wristwear.kada.generation", exception.Message));
            return new WristwearGenerationResult(component.ComponentId, false,
                Array.Empty<WristwearPart>(), issues.AsReadOnly(), Version);
        }
    }
}
