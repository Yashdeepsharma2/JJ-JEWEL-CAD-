namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// Renders ring templates into a closed, measured mesh.
///
/// Why this builds the mesh rather than calling the plugin's Brep engine: the preview in the browser, the volume on the
/// details page, and the geometry that finally lands in Rhino must all come from the same values. Building the band
/// profile sweep here means the number on screen is measured from the mesh the host will convert, not from a separate
/// calculation that could drift from it.
///
/// The plugin still owns the production ring path, which works in Brep and unions head and shank as solids. This renderer
/// produces the same design as a closed mesh for preview, validation and sizing — and a template only enters the
/// catalogue if this renderer can build it, which proves the parameter set is coherent before anyone opens Rhino.
///
/// Coordinate convention, shared by every renderer in this namespace: the finger runs along **Z**, the band lies in the
/// XY plane, and 12 o'clock (where the head sits) is at **+X**.
/// </summary>
public sealed class RingTemplateRenderer : ITemplateRenderer
{
    /// <summary>Segments around the finger. 96 keeps a 20 mm ring's outer face within about 0.01 mm of round.</summary>
    private const int RingSegments = 96;

    /// <summary>Segments around the shank cross-section.</summary>
    private const int SectionSegments = 24;

    /// <summary>Section shape exponent: 1 is a full ellipse (round band), 0.62 is a flat-faced band.</summary>
    private const double RoundSectionExponent = 1.0d;
    private const double FlatSectionExponent = 0.62d;

    public TemplateEngine Engine => TemplateEngine.RingDesign;

    public string EngineVersion => "ring-template-renderer/1.0.0";

    public TemplateRenderResult Render(JewelleryTemplate template, TemplateConfiguration configuration)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var issues = new List<GeometryValidationIssue>();

        try
        {
            var innerDiameter = NumericOf(configuration, "innerDiameter", 17.3);
            if (innerDiameter < RingDesignParameters.MinimumInnerDiameterMillimeters ||
                innerDiameter > RingDesignParameters.MaximumInnerDiameterMillimeters)
                return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                    "template.ring.inner_diameter",
                    $"The inner diameter {innerDiameter:0.##} mm is outside the supported " +
                    $"[{RingDesignParameters.MinimumInnerDiameterMillimeters:0.##}, " +
                    $"{RingDesignParameters.MaximumInnerDiameterMillimeters:0.##}] mm range.");

            var shankWidth = NumericOf(configuration, "shankWidth", 2.2);
            var shankThickness = NumericOf(configuration, "shankThickness", 1.7);
            if (shankWidth <= 0d || shankThickness <= 0d)
                return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                    "template.ring.shank_dimensions",
                    "The shank width and thickness must both be greater than zero.");

            // A band thicker than a quarter of its diameter is not a ring, it is a ring-shaped block; refusing it here
            // stops a plausible-looking number from producing unrecognisable geometry.
            if (shankThickness >= innerDiameter / 4d)
                return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                    "template.ring.shank_too_thick",
                    $"A shank {shankThickness:0.##} mm thick on a {innerDiameter:0.##} mm ring is at least a quarter of " +
                    "the bore and would close the finger opening. Use a thinner shank or a larger ring size.");

            var taper = NumericOf(configuration, "shoulderTaper", 1.0);
            if (taper is < 0.4 or > 3.0)
                return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                    "template.ring.taper",
                    "The shoulder taper must be between 0.4 and 3.0. Below that the shank pinches thinner than a " +
                    "wearable band; above it the shoulders grow heavier than the base.");

            var stoneDiameter = NumericOf(configuration, "centerStoneDiameter", 0d);
            var stoneCount = (int)Math.Round(NumericOf(configuration, "stoneCount", 0d));
            var headHeight = NumericOf(configuration, "headHeight", 0d);

            // A halo declares how many accent stones ring the centre; that count, not the generic stoneCount, is what
            // the accent row uses when it is present. Reading both would let the two disagree.
            var haloCount = (int)Math.Round(NumericOf(configuration, "accentStoneCount", 0d));
            var accentCount = haloCount > 0 ? haloCount : Math.Max(0, stoneCount - 1);

            // The halo spread widens the seam of accent stones relative to the centre stone.
            var haloSpread = NumericOf(configuration, "haloSpread", 1.4d);

            // A split shank lifts the head clear of the band by the gap it opens.
            var splitDistance = NumericOf(configuration, "splitDistance", 0d);
            var flatProfile = string.Equals(TextOf(configuration, "shankProfile", "round"), "flat",
                StringComparison.OrdinalIgnoreCase);

            // Stone shape stretches the seat along the band. Round and Cushion are near-circular; the brilliant cuts are
            // progressively longer. The renderer applies it as an elongation of the seat's along-band axis, which is what
            // a pear or marquise seat actually is, rather than drawing a different outline the head cannot support.
            var stoneAspect = TextOf(configuration, "stoneSeat", "Round") switch
            {
                "Oval" => 1.25d,
                "Pear" => 1.35d,
                "Marquise" => 1.75d,
                "Cushion" => 1.02d,
                "Heart" => 1.10d,
                _ => 1.0d
            };

            var centreRadius = (innerDiameter + shankThickness) / 2d;
            var sectionExponent = flatProfile ? FlatSectionExponent : RoundSectionExponent;
            var shank = BuildTaperedBand(centreRadius, shankThickness / 2d, shankWidth / 2d, taper, sectionExponent);
            EnsureClosed(shank, "shank");

            var parts = new List<TemplatePart> { new("Shank", shank) };

            if (headHeight > 0d && stoneDiameter > 0d)
            {
                // The head stands on the outside of the band at 12 o'clock, which is +X. A split shank opens a gap
                // between the band and the head, so the head starts that much further out.
                var headBaseX = centreRadius + shankThickness / 2d + splitDistance;
                var head = BuildHead(headBaseX, stoneDiameter, headHeight);
                EnsureClosed(head, "head");
                parts.Add(new TemplatePart("Head", head));

                var seat = BuildStoneSeat(headBaseX + headHeight, stoneDiameter, stoneAspect);
                EnsureClosed(seat, "stone seat");
                parts.Add(new TemplatePart("StoneSeat", seat));
            }
            else if (stoneDiameter > 0d)
            {
                issues.Add(new GeometryValidationIssue("template.ring.head_missing",
                    "A centre stone is configured but the head height is zero, so the stone would sit inside the shank. " +
                    "The design is rendered without a head.",
                    GeometryValidationSeverity.Warning));
            }

            if (accentCount > 0)
            {
                // The row's pitch follows the halo spread when a halo declares one, so a wider halo really does space its
                // stones further apart instead of silently ignoring the control.
                var pitch = shankWidth * (haloSpread / 1.4d);
                var accents = BuildAccentRow(centreRadius + shankThickness / 2d + splitDistance,
                    shankWidth, accentCount, pitch);
                if (accents is not null)
                {
                    EnsureClosed(accents, "accent stones");
                    parts.Add(new TemplatePart("AccentStones", accents));
                }
            }

            return new TemplateRenderResult(template.TemplateId, template.Metadata.Version, Engine,
                succeeded: true, parts, issues.AsReadOnly(), EngineVersion);
        }
        catch (DomainValidationException exception)
        {
            return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                "template.ring.invalid", exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
                "template.ring.geometry", exception.Message);
        }
    }

    /// <summary>
    /// A genuinely tapered band: the section's half-width varies with the angle around the finger, so the shank is full
    /// width at 12 o'clock and <c>taper x width</c> at 6 o'clock.
    ///
    /// <see cref="SettingMeshPrimitives.Revolve"/> cannot express this. A surface of revolution has one profile for the
    /// whole turn, so using it would either discard the taper or apply it as a uniform scale — and a uniform scale is not
    /// a taper, it is a wider band. Building the rings angle by angle and bridging each to the next, including the
    /// wrap-around from the last back to the first, is what makes the taper real while keeping the surface closed.
    ///
    /// The half-width is modulated by <c>(1 - blend) + taper * blend</c> with <c>blend = (1 - cos(theta)) / 2</c>: full
    /// width at theta = 0 (12 o'clock, +X) and exactly <c>taper</c> at theta = pi (6 o'clock). Because the modulation is a
    /// cosine, its derivative vanishes at both ends, so the band has no crease where the shoulders meet the base.
    /// </summary>
    private static SettingMesh BuildTaperedBand(
        double centreRadius, double halfThickness, double halfWidth, double taper, double sectionExponent)
    {
        var builder = new SettingMeshBuilder();
        var rings = new int[RingSegments][];

        for (var ring = 0; ring < RingSegments; ring++)
        {
            var angle = 2d * Math.PI * ring / RingSegments;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);

            // 0 at 12 o'clock, 1 at 6 o'clock.
            var blend = (1d - cos) / 2d;
            var halfWidthAt = halfWidth * (1d - blend) + halfWidth * taper * blend;

            // Superellipse section: |radial/a|^p + |across/b|^p = 1. p = 1 is a plain ellipse; a smaller p squares the
            // section off, which is what a flat-faced band actually is. Using an exponent rather than a piecewise
            // "flatten the top" formula keeps the section smooth all the way round, so the swept mesh has no crease
            // where the outer face meets the side and no near-zero-area triangles there.
            var section = new int[SectionSegments];
            for (var index = 0; index < SectionSegments; index++)
            {
                var phi = 2d * Math.PI * index / SectionSegments;
                var radial = halfThickness * SuperellipseComponent(Math.Cos(phi), SectionExponent);
                var across = halfWidthAt * SuperellipseComponent(Math.Sin(phi), SectionExponent);
                var radius = centreRadius + radial;
                section[index] = builder.Add(new SettingMesh.Vertex(radius * cos, radius * sin, across));
            }
            rings[ring] = section;
        }

        // Bridge every ring to the next, wrapping the last back to the first. This is the same wrap Revolve does
        // internally for a full turn; doing it here is what keeps the sweep closed.
        for (var ring = 0; ring < RingSegments; ring++)
        {
            var lower = rings[ring];
            var upper = rings[(ring + 1) % RingSegments];
            for (var index = 0; index < SectionSegments; index++)
            {
                var next = (index + 1) % SectionSegments;
                // Winding verified by signed volume against the analytic elliptical torus: because this sweep
                // advances along the section and around the band in the opposite order to Revolve's profile walk,
                // the triangle order is transposed relative to SettingMeshPrimitives.Bridge. Reusing Bridge's order
                // here produces an inside-out band that still closes perfectly, which is exactly the kind of defect
                // that survives every visual check and only shows up when someone tries to cut or boolean it.
                builder.Triangle(lower[index], upper[next], lower[next]);
                builder.Triangle(lower[index], upper[index], upper[next]);
            }
        }

        return builder.Build();
    }

    /// <summary>
    /// One axis of a superellipse: <c>sign(cos phi) * |cos phi|^p</c>.
    ///
    /// Raising the magnitude to a power below 1 pushes the value toward the corner value sooner, squaring the section
    /// off; the sign is preserved so the curve stays symmetric about both axes.
    /// </summary>
    private static double SuperellipseComponent(double value, double exponent)
    {
        var magnitude = Math.Pow(Math.Abs(value), exponent);
        return value < 0d ? -magnitude : magnitude;
    }

    /// <summary>A truncated cone standing on the band: the head a prong basket grows from.</summary>
    private static SettingMesh BuildHead(double baseX, double stoneDiameter, double height)
    {
        var baseRadius = stoneDiameter * 0.42;
        var rimRadius = stoneDiameter * 0.36;
        // A cone about its own axis, then rotated so the axis lies along +X (out of the band) and moved onto the band.
        // Profile order matters: traversing (r, z) counter-clockwise about the axis gives outward-facing normals,
        // matching the primitives' documented convention. The reversed order yields an inside-out solid whose volume
        // measures negative, which is how the first version of this was caught.
        var cone = SettingMeshPrimitives.Revolve(new[]
        {
            (0d, height),
            (0d, 0d),
            (baseRadius, 0d),
            (rimRadius, height)
        }, 48);
        var rotated = cone.RotateAboutY(Math.PI / 2d);
        return rotated.Translate(baseX, 0d, 0d);
    }

    /// <summary>
    /// The stone seat: a short annulus under the stone at its girdle. It is what tells the host where the stone sits and
    /// gives the setting engine a surface to build on.
    /// </summary>
    private static SettingMesh BuildStoneSeat(double baseX, double stoneDiameter, double alongBandAspect)
    {
        var outer = stoneDiameter * 0.46;
        var inner = stoneDiameter * 0.40;
        if (outer <= inner)
            throw new DomainValidationException("The stone seat has no wall thickness.");
        var annulus = SettingMeshPrimitives.Revolve(new[]
        {
            (inner, 0d),
            (outer, 0d),
            (outer, 0.42d),
            (inner, 0.42d)
        }, 48);
        var rotated = annulus.RotateAboutY(Math.PI / 2d);
        // Elongate along the band (Z) for a non-round stone, then move the seat into place under the head.
        return rotated.ScaleAboutOrigin(1d, 1d, alongBandAspect).Translate(baseX, 0d, 0d);
    }

    /// <summary>
    /// Accent stones for a multi-stone row, each a separate closed sphere so the host can label and regenerate them
    /// independently. A single merged blob would make per-stone editing impossible.
    /// </summary>
    private static SettingMesh? BuildAccentRow(double radius, double shankWidth, int count, double spacing)
    {
        // A template never asks for more than a row that still fits across the band; beyond nine the stones would
        // overlap and the row would stop reading as separate stones.
        var stones = Math.Min(count, 9);
        SettingMesh? merged = null;

        for (var index = 0; index < stones; index++)
        {
            var along = (index - (stones - 1) / 2d) * spacing;
            var sphere = SettingMeshPrimitives.Sphere(spacing * 0.32, radius, 0d, along);
            merged = merged is null ? sphere : SettingMeshPrimitives.Merge(merged, sphere);
        }

        return merged;
    }

    private static void EnsureClosed(SettingMesh mesh, string what)
    {
        if (!mesh.IsClosedManifold())
            throw new DomainValidationException($"The generated {what} geometry is not a closed manifold.");
        if (!mesh.HasNoDegenerateTriangles())
            throw new DomainValidationException($"The generated {what} geometry has degenerate triangles.");
    }

    private static double NumericOf(TemplateConfiguration configuration, string name, double fallback)
    {
        var parameter = configuration.Parameter(name);
        return parameter is null ? fallback : parameter.Value.Number;
    }

    private static string TextOf(TemplateConfiguration configuration, string name, string fallback)
    {
        var parameter = configuration.Parameter(name);
        return parameter?.Value.Text ?? fallback;
    }
}
