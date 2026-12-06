using System.Globalization;

namespace JJ.JewelCad.Domain.Text;

/// <summary>How text is placed, and the parameters the placement needs.</summary>
public sealed class TextPlacement
{
    public const double MinimumRadiusMillimeters = 2.0d;

    public TextPlacement(
        TextPlacementMode mode,
        double originX = 0d,
        double originY = 0d,
        double originZ = 0d,
        double planarRotationDegrees = 0d,
        double radiusMillimeters = 0d,
        double arcCentreAngleDegrees = 0d,
        double sweepDegrees = 0d,
        NurbsSurface4? surface = null,
        double uCentre = 0.5d,
        double vCentre = 0.5d,
        double widthMillimeters = 0d,
        double heightMillimeters = 0d)
    {
        if (!Enum.IsDefined(typeof(TextPlacementMode), mode))
            throw new DomainValidationException("The text placement mode is unsupported.", nameof(mode));
        if (!Guard.IsFiniteValue(originX) || !Guard.IsFiniteValue(originY) || !Guard.IsFiniteValue(originZ))
            throw new DomainValidationException("A placement origin must be finite.", nameof(originX));
        if (!Guard.IsFiniteValue(planarRotationDegrees) || Math.Abs(planarRotationDegrees) > 360d)
            throw new DomainValidationException("Rotation must be within +/-360 degrees.", nameof(planarRotationDegrees));

        if (mode is TextPlacementMode.Cylindrical or TextPlacementMode.Arc)
        {
            if (!Guard.IsFiniteValue(radiusMillimeters) || radiusMillimeters < MinimumRadiusMillimeters)
                throw new DomainValidationException(
                    $"Curved placement needs a radius of at least {MinimumRadiusMillimeters} mm.",
                    nameof(radiusMillimeters));
            if (!Guard.IsFiniteValue(arcCentreAngleDegrees) || Math.Abs(arcCentreAngleDegrees) > 360d)
                throw new DomainValidationException("The arc centre angle must be within +/-360 degrees.",
                    nameof(arcCentreAngleDegrees));
            if (!Guard.IsFiniteValue(sweepDegrees) || Math.Abs(sweepDegrees) > 360d)
                throw new DomainValidationException("An arc sweep must be within +/-360 degrees.", nameof(sweepDegrees));
            if (mode == TextPlacementMode.Arc && Math.Abs(sweepDegrees) < 1e-9d)
                throw new DomainValidationException(
                    "Arc placement requires a non-zero sweep, otherwise the text has no arc to follow.",
                    nameof(sweepDegrees));
        }

        if (mode == TextPlacementMode.Mapped)
        {
            if (surface is null)
                throw new DomainValidationException("Mapped placement requires a surface.", nameof(surface));
            if (!Guard.IsFiniteValue(uCentre) || uCentre is < 0d or > 1d)
                throw new DomainValidationException("The surface U parameter must be within [0, 1].", nameof(uCentre));
            if (!Guard.IsFiniteValue(vCentre) || vCentre is < 0d or > 1d)
                throw new DomainValidationException("The surface V parameter must be within [0, 1].", nameof(vCentre));
            if (!Guard.IsFiniteValue(widthMillimeters) || widthMillimeters <= 0d)
                throw new DomainValidationException("Mapped placement requires a positive width.", nameof(widthMillimeters));
            if (!Guard.IsFiniteValue(heightMillimeters) || heightMillimeters <= 0d)
                throw new DomainValidationException("Mapped placement requires a positive height.",
                    nameof(heightMillimeters));
        }

        Mode = mode;
        OriginX = originX;
        OriginY = originY;
        OriginZ = originZ;
        PlanarRotationDegrees = planarRotationDegrees;
        RadiusMillimeters = radiusMillimeters;
        ArcCentreAngleDegrees = arcCentreAngleDegrees;
        SweepDegrees = sweepDegrees;
        Surface = surface;
        UCentre = uCentre;
        VCentre = vCentre;
        WidthMillimeters = widthMillimeters;
        HeightMillimeters = heightMillimeters;
    }

    public TextPlacementMode Mode { get; }
    public double OriginX { get; }
    public double OriginY { get; }
    public double OriginZ { get; }
    public double PlanarRotationDegrees { get; }
    public double RadiusMillimeters { get; }
    public double ArcCentreAngleDegrees { get; }
    public double SweepDegrees { get; }
    public NurbsSurface4? Surface { get; }
    public double UCentre { get; }
    public double VCentre { get; }
    public double WidthMillimeters { get; }
    public double HeightMillimeters { get; }

    /// <summary>Text lying flat in the XY plane, the default for an engraved signet face or a flat tag.</summary>
    public static TextPlacement Planar(double x = 0d, double y = 0d, double z = 0d, double rotationDegrees = 0d) =>
        new(TextPlacementMode.Planar, x, y, z, rotationDegrees);

    /// <summary>Text arranged around a cylinder: the standard way a name goes round a ring band.</summary>
    public static TextPlacement OnCylinder(double radius, double centreAngleDegrees,
        double z = 0d, double sweepDegrees = 0d) =>
        new(TextPlacementMode.Cylindrical, radiusMillimeters: radius,
            arcCentreAngleDegrees: centreAngleDegrees, originZ: z, sweepDegrees: sweepDegrees);

    /// <summary>Text along an arc, offset outward by <paramref name="arcOffset"/> mm from the arc itself.</summary>
    public static TextPlacement OnArc(double radius, double centreAngleDegrees, double sweepDegrees,
        double arcOffset = 0d, double z = 0d) =>
        new(TextPlacementMode.Arc, radiusMillimeters: radius + arcOffset,
            arcCentreAngleDegrees: centreAngleDegrees, sweepDegrees: sweepDegrees, originZ: z);

    /// <summary>Text mapped onto a NURBS surface over a patch of the given size, centred on a parameter.</summary>
    public static TextPlacement OnSurface(NurbsSurface4 surface, double u, double v,
        double width, double height, double rotationDegrees = 0d) =>
        new(TextPlacementMode.Mapped, surface: surface, uCentre: u, vCentre: v,
            widthMillimeters: width, heightMillimeters: height, planarRotationDegrees: rotationDegrees);
}

/// <summary>One placed vertex of the lettering: a point in the piece's own coordinates plus its surface normal.</summary>
public readonly struct PlacedLetterPoint
{
    public PlacedLetterPoint(double x, double y, double z, double nx = 0d, double ny = 0d, double nz = 1d)
    {
        X = x;
        Y = y;
        Z = z;
        Nx = nx;
        Ny = ny;
        Nz = nz;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public double Nx { get; }
    public double Ny { get; }
    public double Nz { get; }
}

/// <summary>The outcome of placing text on a host: the geometry, plus everything the user must be told about it.</summary>
public sealed class TextPlacementResult
{
    private readonly LetterSolid[] _letters;

    public TextPlacementResult(
        IReadOnlyList<LetterSolid> letters,
        IReadOnlyList<GeometryValidationIssue> issues,
        double arcLengthMillimeters = 0d)
    {
        if (letters is null) throw new ArgumentNullException(nameof(letters));
        _letters = letters.ToArray();
        Issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        ArcLengthMillimeters = arcLengthMillimeters;
    }

    public IReadOnlyList<LetterSolid> Letters => Array.AsReadOnly((LetterSolid[])_letters.Clone());

    public IReadOnlyList<GeometryValidationIssue> Issues { get; }

    /// <summary>How much of the host's curvature the text occupies. For a cylinder this is the arc length.</summary>
    public double ArcLengthMillimeters { get; }

    public bool Succeeded =>
        _letters.Length > 0 && Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

    public SettingMesh Combined
    {
        get
        {
            var vertices = new List<SettingMesh.Vertex>();
            var triangles = new List<int>();
            foreach (var letter in _letters)
            {
                var offset = vertices.Count;
                vertices.AddRange(letter.Mesh.Vertices);
                foreach (var index in letter.Mesh.TriangleIndices) triangles.Add(index + offset);
            }
            return new SettingMesh(vertices, triangles);
        }
    }
}

/// <summary>
/// Places laid-out text on a host: flat, round a cylinder, along an arc, or mapped onto a NURBS surface.
///
/// The curvature handling is the whole point of this class. Flat text pressed onto a band is wrong twice: the letters
/// stretch on the outside of the bend and converge on the inside, and a shape that reads correctly at 6 mm reads as a
/// smudge at 3 mm because the inner edges have merged. So curved placement measures the text against the radius and reports
/// when readability or manufacture will suffer, rather than producing geometry that looks fine in a preview and is
/// unengravable.
/// </summary>
public static class TextPlacementEngine
{
    /// <summary>
    /// Below this radius-to-size ratio the inner edges of neighbouring letters converge enough to merge. Empirically a
    /// 1.6 mm text needs about a 6 mm radius (ratio 3.75); a ratio under 3 is where engraved names stop being legible.
    /// </summary>
    public const double MinimumReadableRadiusRatio = 3.0d;

    /// <summary>Above this the curvature is gentle enough that wrapping changes nothing a customer would notice.</summary>
    public const double GentleRadiusRatio = 12.0d;

    /// <summary>A letter must not wrap more than this fraction of a full turn; beyond it the letter is inside out.</summary>
    public const double MaximumLetterSweepDegrees = 90d;

    /// <summary>
    /// Wraps a planar letter onto a cylinder.
    ///
    /// The mapping is not a projection: each contour point keeps its arc length along the band, so letter widths are
    /// preserved on the neutral surface and the metal is not stretched. A radial projection would make wide letters wider
    /// and narrow letters narrower, which is exactly the distortion that makes wrapped names look wrong.
    /// </summary>
    public static LetterSolid WrapOntoCylinder(
        LetterSolid letter, double radius, double centreAngleDegrees, double zOffset, double textCentreX)
    {
        if (letter is null) throw new ArgumentNullException(nameof(letter));
        if (!Guard.IsFiniteValue(radius) || radius < TextPlacement.MinimumRadiusMillimeters)
            throw new DomainValidationException(
                $"A cylinder radius must be at least {TextPlacement.MinimumRadiusMillimeters} mm.", nameof(radius));

        if (!Guard.IsFiniteValue(centreAngleDegrees) || Math.Abs(centreAngleDegrees) > 360 ||
            !Guard.IsFiniteValue(zOffset) || !Guard.IsFiniteValue(textCentreX))
            throw new DomainValidationException("Cylinder angle/offset/centre must be finite and angle within ±360 degrees.");
        var centre = centreAngleDegrees * Math.PI / 180d;
        var vertices = new List<SettingMesh.Vertex>(letter.Mesh.Vertices.Count);

        foreach (var vertex in letter.Mesh.Vertices)
        {
            // Arc length -> angle. The letter's own x is measured from the text's centre so the block stays centred on the
            // band rather than on the cylinder's seam.
            var arcLength = vertex.X - textCentreX;
            var angle = centre + arcLength / radius;
            // x is arc length, y is axial height, z is radial relief. Ignoring local y collapses every
            // glyph to a zero-volume strip; using local z as axial height loses its actual relief depth.
            var radial = radius + vertex.Z;
            if (!Guard.IsFiniteValue(radial) || radial <= 0d)
                throw new DomainValidationException("Relief crosses the cylinder axis; increase radius or reduce depth.");
            var x = radial * Math.Cos(angle);
            var y = radial * Math.Sin(angle);
            vertices.Add(new SettingMesh.Vertex(x, y, vertex.Y + zOffset));
        }

        return new LetterSolid(letter.Text, letter.CodePoint, new SettingMesh(vertices, letter.Mesh.TriangleIndices));
    }

    /// <summary>
    /// Wraps a planar letter onto an arc, optionally tilting each letter to follow the arc's tangent.
    ///
    /// Letters are rotated individually by their own angle when <paramref name="followArc"/> is set, which is what makes arc
    /// text read as arc text. Without it the letters stay upright and the text reads as a straight name bent into a curve —
    /// a difference a customer sees immediately on a necklace.
    /// </summary>
    public static LetterSolid WrapOntoArc(
        LetterSolid letter, double radius, double centreAngleDegrees, double sweepDegrees,
        double zOffset, double textCentreX, bool followArc)
    {
        if (letter is null) throw new ArgumentNullException(nameof(letter));
        if (!Guard.IsFiniteValue(radius) || radius < TextPlacement.MinimumRadiusMillimeters)
            throw new DomainValidationException(
                $"An arc radius must be at least {TextPlacement.MinimumRadiusMillimeters} mm.", nameof(radius));

        var centre = centreAngleDegrees * Math.PI / 180d;
        var vertices = new List<SettingMesh.Vertex>(letter.Mesh.Vertices.Count);

        foreach (var vertex in letter.Mesh.Vertices)
        {
            var angle = centre + (vertex.X - textCentreX) / radius;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);

            if (followArc)
            {
                // The letter's local axes are rotated onto the arc: local x goes along the tangent, local y along the
                // radial direction, and local z (the extrusion) along the arc's own axis. So the letter stands on the arc,
                // leaning with it, rather than lying flat and merely bent.
                var radial = radius + vertex.Y;
                vertices.Add(new SettingMesh.Vertex(radial * cos, radial * sin, zOffset + vertex.Z));
            }
            else
            {
                // Upright letters on a circular baseline: the base follows the arc, the letter stays vertical.
                vertices.Add(new SettingMesh.Vertex(radius * cos, radius * sin, zOffset + vertex.Y));
            }
        }

        return new LetterSolid(letter.Text, letter.CodePoint, new SettingMesh(vertices, letter.Mesh.TriangleIndices));
    }

    /// <summary>
    /// Maps a planar letter onto a NURBS surface by normalising its position in the text's bounding box and evaluating the
    /// surface there, then offsetting along the surface normal.
    ///
    /// The letter's own z becomes the offset above the surface, so a raised letter is a real extrusion of the surface rather
    /// than a flat plate pressed onto it. That is what keeps a mapped letter tangent to a curved locket face.
    /// </summary>
    public static LetterSolid MapOntoSurface(
        LetterSolid letter, NurbsSurface4 surface, TextLayout layout,
        double uCentre, double vCentre, double widthMillimeters, double heightMillimeters,
        double rotationDegrees = 0d)
    {
        if (letter is null) throw new ArgumentNullException(nameof(letter));
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (layout is null) throw new ArgumentNullException(nameof(layout));

        var rotation = rotationDegrees * Math.PI / 180d;
        var cos = Math.Cos(rotation);
        var sin = Math.Sin(rotation);

        // The surface's own size in millimetres, sampled once, so a millimetre patch maps to a sensible parameter span.
        var (surfaceExtentU, surfaceExtentV) = SurfaceExtents(surface);

        // Normalise into the text's own bounding box, centred, then into the requested patch on the surface.
        var boxWidth = Math.Max(layout.WidthMillimeters, 1e-6d);
        var boxHeight = Math.Max(layout.HeightMillimeters, 1e-6d);

        var vertices = new List<SettingMesh.Vertex>(letter.Mesh.Vertices.Count);
        foreach (var vertex in letter.Mesh.Vertices)
        {
            var localX = vertex.X - layout.MinimumX;
            var localY = vertex.Y - layout.MinimumY;

            // Rotate within the plane before mapping, so a rotated nameplate is rotated on the surface, not off it.
            var rotatedX = localX * cos - localY * sin;
            var rotatedY = localX * sin + localY * cos;

            // A patch of the requested size in millimetres, converted to parameter space by the surface's own extents.
            // Dividing by the surface area was meaningless: it is not a length, so the parameter span changed with the
            // piece's size instead of with the patch the user asked for.
            var uHalf = 0.5d * widthMillimeters / Math.Max(surfaceExtentU, 1e-6d);
            var vHalf = 0.5d * heightMillimeters / Math.Max(surfaceExtentV, 1e-6d);
            var u = uCentre + (rotatedX / boxWidth - 0.5d) * 2d * uHalf;
            var v = vCentre + (rotatedY / boxHeight - 0.5d) * 2d * vHalf;

            u = Clamp(u, 0d, 1d);
            v = Clamp(v, 0d, 1d);

            var point = surface.Evaluate(u, v);
            var normal = surface.Normal(u, v);
            var nx = normal?.X ?? 0d;
            var ny = normal?.Y ?? 0d;
            var nz = normal?.Z ?? 1d;
            var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (length > 1e-12d)
            {
                nx /= length;
                ny /= length;
                nz /= length;
            }
            else
            {
                nx = 0d;
                ny = 0d;
                nz = 1d;
            }

            vertices.Add(new SettingMesh.Vertex(
                point.X + nx * vertex.Z,
                point.Y + ny * vertex.Z,
                point.Z + nz * vertex.Z));
        }

        return new LetterSolid(letter.Text, letter.CodePoint, new SettingMesh(vertices, letter.Mesh.TriangleIndices));
    }

    /// <summary>
    /// Judges whether a text can be placed on a host of the given radius, and says so in terms a jeweller can act on.
    ///
    /// The warnings are the deliverable here as much as the geometry. A 3 mm name on a 7 mm ring band has an inner edge
    /// circumference ratio low enough that the letters touch; the customer needs to be told before the piece is made, not
    /// after they cannot read it.
    /// </summary>
    public static IReadOnlyList<GeometryValidationIssue> AssessCurvature(
        TextLayout layout, double radiusMillimeters, double sweepDegrees, double depthMillimeters)
    {
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        var issues = new List<GeometryValidationIssue>();

        if (!Guard.IsFiniteValue(radiusMillimeters) || radiusMillimeters <= 0d)
        {
            issues.Add(new GeometryValidationIssue("text.placement.invalid_radius",
                "Curved placement needs a positive host radius.", GeometryValidationSeverity.Error));
            return issues.AsReadOnly();
        }

        var size = layout.Glyphs.Count == 0 ? 0d : layout.Glyphs[0].EmMillimeters;
        if (size <= 0d) return issues.AsReadOnly();

        var ratio = radiusMillimeters / size;
        var arcLength = Math.Abs(sweepDegrees) * Math.PI / 180d * radiusMillimeters;

        if (ratio < MinimumReadableRadiusRatio)
        {
            // The inner surface of the band is shorter than the outer, so letters converge. Report the actual convergence.
            var innerRadius = radiusMillimeters - depthMillimeters;
            var convergence = innerRadius > 0d ? (1d - innerRadius / radiusMillimeters) * 100d : 100d;
            issues.Add(new GeometryValidationIssue("text.placement.too_tight",
                $"A {size:0.##} mm text on a {radiusMillimeters:0.##} mm radius converges by {convergence:0.#}% at the base " +
                "of the engraving, so neighbouring letters will touch. Reduce the text size, or place the text on a larger " +
                "radius.", GeometryValidationSeverity.Warning));
        }
        else if (ratio < GentleRadiusRatio)
        {
            issues.Add(new GeometryValidationIssue("text.placement.curved",
                $"The text follows a {radiusMillimeters:0.##} mm radius over {Math.Abs(sweepDegrees):0.#} degrees " +
                $"({arcLength:0.##} mm of arc). Check the preview for even spacing around the band.",
                GeometryValidationSeverity.Information));
        }

        var letterSweep = size / radiusMillimeters * 180d / Math.PI;
        if (letterSweep > MaximumLetterSweepDegrees)
        {
            issues.Add(new GeometryValidationIssue("text.placement.letter_sweep",
                $"A {size:0.##} mm letter spans {letterSweep:0.#} degrees of a {radiusMillimeters:0.##} mm radius, which " +
                "wraps the letter around the host and turns it inside out. Increase the radius or reduce the text size.",
                GeometryValidationSeverity.Error));
        }

        if (arcLength > 2d * Math.PI * radiusMillimeters * 0.95d)
        {
            issues.Add(new GeometryValidationIssue("text.placement.wraps_around",
                $"The text needs {arcLength:0.##} mm of arc but the host circumference is " +
                $"{2d * Math.PI * radiusMillimeters:0.##} mm, so the ends would meet and overlap.",
                GeometryValidationSeverity.Error));
        }

        return issues.AsReadOnly();
    }

    /// <summary>
    /// Places a laid-out text on its host according to the placement, returning the placed letters and every issue found.
    /// The original layout and letters are not modified, so the caller can undo by discarding the result.
    /// </summary>
    public static TextPlacementResult Place(
        TextLayout layout, IFontOutlineSource font, TextPlacement placement, double depthMillimeters,
        double tolerance = 0.01d)
    {
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        if (font is null) throw new ArgumentNullException(nameof(font));
        if (placement is null) throw new ArgumentNullException(nameof(placement));

        var planar = TextSolidBuilder.BuildRaised(layout, font, depthMillimeters, tolerance);
        var issues = new List<GeometryValidationIssue>(planar.Issues);
        var letters = new List<LetterSolid>(planar.Letters.Count);
        var textCentreX = (layout.MinimumX + layout.MaximumX) / 2d;
        var arcLength = 0d;

        switch (placement.Mode)
        {
            case TextPlacementMode.Planar:
            {
                var radians = placement.PlanarRotationDegrees * Math.PI / 180d;
                var cos = Math.Cos(radians);
                var sin = Math.Sin(radians);
                foreach (var letter in planar.Letters)
                {
                    var vertices = new List<SettingMesh.Vertex>(letter.Mesh.Vertices.Count);
                    foreach (var vertex in letter.Mesh.Vertices)
                    {
                        var x = vertex.X * cos - vertex.Y * sin + placement.OriginX;
                        var y = vertex.X * sin + vertex.Y * cos + placement.OriginY;
                        vertices.Add(new SettingMesh.Vertex(x, y, vertex.Z + placement.OriginZ));
                    }
                    letters.Add(new LetterSolid(letter.Text, letter.CodePoint,
                        new SettingMesh(vertices, letter.Mesh.TriangleIndices)));
                }
                break;
            }

            case TextPlacementMode.Cylindrical:
            case TextPlacementMode.Arc:
            {
                arcLength = layout.WidthMillimeters;
                var sweep = layout.WidthMillimeters / placement.RadiusMillimeters * 180d / Math.PI;
                issues.AddRange(AssessCurvature(layout, placement.RadiusMillimeters, sweep, depthMillimeters));

                foreach (var letter in planar.Letters)
                {
                    var wrapped = placement.Mode == TextPlacementMode.Arc
                        ? WrapOntoArc(letter, placement.RadiusMillimeters, placement.ArcCentreAngleDegrees,
                            placement.SweepDegrees, placement.OriginZ, textCentreX, followArc: true)
                        : WrapOntoCylinder(letter, placement.RadiusMillimeters, placement.ArcCentreAngleDegrees,
                            placement.OriginZ, textCentreX);

                    // The wrap functions place the text around the host's own axis, which assumes the host is centred on the
                    // origin. A host that sits somewhere else in the document - a bangle modelled at x = 30 - would otherwise
                    // receive its engraving at the origin instead. The placement origin is applied here, once, for both modes.
                    letters.Add(Translate(wrapped, placement.OriginX, placement.OriginY));
                }
                break;
            }

            case TextPlacementMode.Mapped:
            {
                var surface = placement.Surface!;
                if (surface.IsDegenerate())
                {
                    issues.Add(new GeometryValidationIssue("text.placement.degenerate_surface",
                        "The surface has no area, so text cannot be mapped onto it.", GeometryValidationSeverity.Error));
                    break;
                }
                foreach (var letter in planar.Letters)
                {
                    letters.Add(MapOntoSurface(letter, surface, layout, placement.UCentre, placement.VCentre,
                        placement.WidthMillimeters, placement.HeightMillimeters, placement.PlanarRotationDegrees));
                }
                break;
            }
        }

        // Every placed letter must still be a closed body, or the operation has produced something that cannot be made.
        foreach (var letter in letters)
        {
            if (!letter.Mesh.IsClosedManifold())
                issues.Add(new GeometryValidationIssue("text.placement.open_solid",
                    $"The placed letter '{letter.Text}' is not a closed body.", GeometryValidationSeverity.Error));
        }

        return new TextPlacementResult(letters, issues, arcLength);
    }

    /// <summary>
    /// Approximate width and height of a surface in millimetres, measured along its own parameter directions.
    ///
    /// Measured rather than taken from control points, because control points extend beyond the surface they define and
    /// using them would make the text sit in the wrong place on a curved face.
    /// </summary>
    private static (double Width, double Height) SurfaceExtents(NurbsSurface4 surface)
    {
        const int samples = 8;
        var points = new (double X, double Y, double Z)[samples + 1, samples + 1];
        for (var u = 0; u <= samples; u++)
        {
            for (var v = 0; v <= samples; v++)
            {
                var point = surface.Evaluate((double)u / samples, (double)v / samples);
                points[u, v] = (point.X, point.Y, point.Z);
            }
        }

        double width = 0d, height = 0d;
        for (var u = 0; u <= samples; u++)
        {
            for (var v = 0; v <= samples; v++)
            {
                if (u + 1 <= samples)
                {
                    var dx = points[u + 1, v].X - points[u, v].X;
                    var dy = points[u + 1, v].Y - points[u, v].Y;
                    var dz = points[u + 1, v].Z - points[u, v].Z;
                    width += Math.Sqrt(dx * dx + dy * dy + dz * dz) / samples;
                }
                if (v + 1 <= samples)
                {
                    var dx = points[u, v + 1].X - points[u, v].X;
                    var dy = points[u, v + 1].Y - points[u, v].Y;
                    var dz = points[u, v + 1].Z - points[u, v].Z;
                    height += Math.Sqrt(dx * dx + dy * dy + dz * dz) / samples;
                }
            }
        }

        // Width is the total along u (summed over each v row) divided by the row count, and likewise for height.
        return (width / (samples + 1), height / (samples + 1));
    }

    private static double Clamp(double value, double minimum, double maximum) =>
        value < minimum ? minimum : (value > maximum ? maximum : value);

    /// <summary>
    /// Moves a placed letter in the plane, leaving z alone. Used to apply the placement origin to wrapped text, whose
    /// geometry is generated around the host axis rather than around the requested point.
    /// </summary>
    private static LetterSolid Translate(LetterSolid letter, double deltaX, double deltaY)
    {
        if (!Guard.IsFiniteValue(deltaX) || !Guard.IsFiniteValue(deltaY))
            throw new DomainValidationException("A placement offset must be finite.", nameof(deltaX));
        if (Math.Abs(deltaX) < 1e-12d && Math.Abs(deltaY) < 1e-12d) return letter;

        var vertices = new List<SettingMesh.Vertex>(letter.Mesh.Vertices.Count);
        foreach (var vertex in letter.Mesh.Vertices)
            vertices.Add(new SettingMesh.Vertex(vertex.X + deltaX, vertex.Y + deltaY, vertex.Z));
        return new LetterSolid(letter.Text, letter.CodePoint, new SettingMesh(vertices, letter.Mesh.TriangleIndices));
    }
}
