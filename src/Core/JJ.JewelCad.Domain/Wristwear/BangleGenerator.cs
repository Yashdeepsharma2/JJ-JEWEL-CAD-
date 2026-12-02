namespace JJ.JewelCad.Domain;

/// <summary>
/// Generates bangles: round, oval, flat, square-profile, rectangular-profile, tapered, twisted, open-ended,
/// closed and custom-profile.
///
/// The band is swept along a centreline derived from the inner diameter, so the delivered inner face is exactly
/// the measured diameter. Segmentation is a real geometric decision: a 64-sided path is 0.08% shorter than the
/// true circle, and the generator reports the built circumference rather than the ideal one.
/// </summary>
public sealed class BangleGenerator : IWristwearGenerator
{
    public const string Version = "wristwear.bangle/1.0.0";

    private const double DefaultOpeningRadians = Math.PI / 9d; // 20 degrees of arc, a slip-on opening.

    public WristwearCategory Category => WristwearCategory.Bangle;

    public IReadOnlyList<string> SupportedStyles => new[]
    {
        nameof(BangleStyle.Round), nameof(BangleStyle.Oval), nameof(BangleStyle.Flat),
        nameof(BangleStyle.SquareProfile), nameof(BangleStyle.RectangularProfile), nameof(BangleStyle.Tapered),
        nameof(BangleStyle.Twisted), nameof(BangleStyle.OpenEnded), nameof(BangleStyle.DShape),
        nameof(BangleStyle.CustomProfile)
    };

    public string StyleName(IWristwearConfiguration configuration) =>
        configuration is BangleConfiguration bangle
            ? $"{bangle.Style} bangle, {bangle.Dimensions.InnerDiameterMillimeters:0.00} mm inner"
            : "Bangle";

    public WristwearGenerationResult Generate(WristwearComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (component.Configuration is not BangleConfiguration configuration)
            throw new DomainValidationException("A bangle generator requires a bangle configuration.",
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
            var closed = !configuration.IsOpen;
            // The centreline sits half a radial thickness outside the inner face: that is what makes the inner
            // diameter correct rather than the mid-band diameter.
            var centrelineRadius = dimensions.InnerDiameterMillimeters * 0.5d +
                                   dimensions.ThicknessMillimeters * 0.5d;
            var segments = ResolveSegments(configuration.RadialSegments, configuration.Style, closed);

            IReadOnlyList<(double X, double Y, double Z)> path;
            switch (configuration.Style)
            {
                case BangleStyle.Oval:
                {
                    var major = centrelineRadius;
                    var minor = centrelineRadius * dimensions.OvalRatio;
                    path = BandMeshBuilder.EllipticalPath(major, minor, segments, closed);
                    break;
                }
                case BangleStyle.OpenEnded:
                    path = BandMeshBuilder.CircularPath(centrelineRadius, segments, false,
                        Math.PI * 2d - DefaultOpeningRadians, Math.PI * 0.5d + DefaultOpeningRadians * 0.5d);
                    break;
                default:
                    path = BandMeshBuilder.CircularPath(centrelineRadius, segments, closed);
                    break;
            }

            var section = BandMeshBuilder.SectionFor(configuration.Profile,
                dimensions.WidthMillimeters, dimensions.ThicknessMillimeters, configuration.CustomProfile);

            // A tapered or twisted open bangle is the only construction that varies along the path; keeping the
            // variation out of closed bands avoids a seam where the taper jumps back to full width.
            var taper = configuration.Style == BangleStyle.Tapered && !closed
                ? dimensions.TaperRatio
                : 1d;
            var twist = configuration.Style == BangleStyle.Twisted ? 0.5d : 0d;

            var mesh = BandMeshBuilder.Sweep(path, section, closed, taper, twist);
            if (!mesh.IsClosedManifold())
                throw new DomainValidationException("The swept band is not a closed manifold.");
            if (!mesh.IsOutwardWound())
                throw new DomainValidationException("The swept band is wound inside out and would have negative volume.");

            var builtLength = BandMeshBuilder.PathLength(path, closed);
            issues.Add(OrnamentIssues.Warning("wristwear.bangle.measured",
                $"{configuration.Style} bangle: inner diameter {dimensions.InnerDiameterMillimeters:0.00} mm, " +
                $"built circumference {builtLength:0.00} mm " +
                $"(ideal {dimensions.InnerCircumferenceMillimeters:0.00} mm), " +
                $"{mesh.VolumeCubicMillimeters():0.000} mm3 of metal."));
            if (closed && configuration.Style == BangleStyle.Oval)
                issues.Add(OrnamentIssues.Warning("wristwear.bangle.oval_fit",
                    $"Oval bangle {dimensions.InnerDiameterMillimeters:0.0} x " +
                    $"{dimensions.InnerDiameterMillimeters * dimensions.OvalRatio:0.0} mm: an oval slips over the " +
                    "hand at its narrow axis, so the wrist circumference does not describe its fit."));

            var parts = new[]
            {
                new WristwearPart(WristwearPartKind.Band, $"{configuration.Style} band",
                    component.ComponentId, mesh)
            };
            return new WristwearGenerationResult(component.ComponentId, true, parts,
                issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(OrnamentIssues.Error("wristwear.bangle.generation", exception.Message));
            return new WristwearGenerationResult(component.ComponentId, false,
                Array.Empty<WristwearPart>(), issues.AsReadOnly(), Version);
        }
    }

    /// <summary>
    /// A closed band is uniform, so 48 radial segments is smooth; an open band needs fewer because the eye sees
    /// its ends. The count is capped so a bangle stays inside the mesh budget.
    /// </summary>
    private static int ResolveSegments(int requested, BangleStyle style, bool closed)
    {
        var segments = requested <= 0 ? (closed ? 48 : 32) : requested;
        if (style == BangleStyle.Twisted) segments = Math.Min(segments, 48);
        return Math.Max(16, Math.Min(segments, 256));
    }
}
