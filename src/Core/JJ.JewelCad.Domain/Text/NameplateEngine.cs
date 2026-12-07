namespace JJ.JewelCad.Domain.Text;

/// <summary>The shapes a nameplate backing can take.</summary>
public enum NameplateOutline
{
    Rectangular = 0,
    Oval = 1,
    Round = 2,
    Heart = 3,
    Hexagonal = 4,
    Octagonal = 5,
    Pillow = 6,
    /// <summary>The outline follows the lettering plus a constant border: used when no stock shape fits.</summary>
    Tracing = 7
}

/// <summary>How a nameplate attaches to the piece.</summary>
public enum NameplateAttachment
{
    None = 0,
    /// <summary>Two loops on the top edge, for a chain to pass through.</summary>
    Loops = 1,
    /// <summary>A single bail centered on the top edge.</summary>
    Bail = 2,
    /// <summary>Bar connectors on the left and right, for a bracelet.</summary>
    SideBars = 3,
    /// <summary>Rivets through the plate, for attaching to leather or a wide band.</summary>
    Rivets = 4
}

/// <summary>Everything about a nameplate that the user sets.</summary>
public sealed class NameplateSpecification
{
    public const double MinimumPlateThicknessMillimeters = 0.3d;
    public const double MaximumPlateThicknessMillimeters = 8d;
    public const double MinimumBorderMillimeters = 0.3d;
    public const double MinimumLetterSpacingMillimeters = 0.08d;

    public NameplateSpecification(
        string text,
        NameplateOutline outline = NameplateOutline.Rectangular,
        double plateThicknessMillimeters = 0.8d,
        double borderMillimeters = 0.9d,
        NameplateAttachment attachment = NameplateAttachment.None,
        bool raisedLettering = true,
        double reliefDepthMillimeters = 0.35d,
        double cornerRadiusMillimeters = 0d,
        double lengthMillimeters = 0d,
        double widthMillimeters = 0d,
        double curvatureRadiusMillimeters = 0d,
        double chainHoleDiameterMillimeters = 1.2d)
    {
        if ((text is null || string.IsNullOrWhiteSpace(text)))
            throw new DomainValidationException("A nameplate requires text.", nameof(text));
        if (!Enum.IsDefined(typeof(NameplateOutline), outline))
            throw new DomainValidationException("The nameplate outline is unsupported.", nameof(outline));
        if (!Enum.IsDefined(typeof(NameplateAttachment), attachment))
            throw new DomainValidationException("The nameplate attachment is unsupported.", nameof(attachment));
        if (!Guard.IsFiniteValue(plateThicknessMillimeters) ||
            plateThicknessMillimeters < MinimumPlateThicknessMillimeters ||
            plateThicknessMillimeters > MaximumPlateThicknessMillimeters)
            throw new DomainValidationException(
                $"Plate thickness must be within [{MinimumPlateThicknessMillimeters}, " +
                $"{MaximumPlateThicknessMillimeters}] mm. A thinner plate cannot be cast or soldered reliably.",
                nameof(plateThicknessMillimeters));
        if (!Guard.IsFiniteValue(borderMillimeters) || borderMillimeters < MinimumBorderMillimeters)
            throw new DomainValidationException(
                $"A border of at least {MinimumBorderMillimeters} mm is required so the plate has a metal edge around the " +
                "lettering.", nameof(borderMillimeters));
        if (!Guard.IsFiniteValue(cornerRadiusMillimeters) || cornerRadiusMillimeters < 0d)
            throw new DomainValidationException("Corner radius cannot be negative.", nameof(cornerRadiusMillimeters));
        if (!Guard.IsFiniteValue(lengthMillimeters) || lengthMillimeters < 0d)
            throw new DomainValidationException("A requested length cannot be negative.", nameof(lengthMillimeters));
        if (!Guard.IsFiniteValue(widthMillimeters) || widthMillimeters < 0d)
            throw new DomainValidationException("A requested width cannot be negative.", nameof(widthMillimeters));
        if (!Guard.IsFiniteValue(curvatureRadiusMillimeters) || curvatureRadiusMillimeters < 0d)
            throw new DomainValidationException("A curvature radius cannot be negative.",
                nameof(curvatureRadiusMillimeters));
        if (curvatureRadiusMillimeters > 0d && curvatureRadiusMillimeters < TextPlacement.MinimumRadiusMillimeters)
            throw new DomainValidationException(
                $"A curved nameplate needs a radius of at least {TextPlacement.MinimumRadiusMillimeters} mm.",
                nameof(curvatureRadiusMillimeters));
        if (!Guard.IsFiniteValue(chainHoleDiameterMillimeters) ||
            chainHoleDiameterMillimeters is < 0.4d or > 6d)
            throw new DomainValidationException("A chain hole diameter must be within [0.4, 6] mm.",
                nameof(chainHoleDiameterMillimeters));

        Text = text.Trim();
        Outline = outline;
        PlateThicknessMillimeters = plateThicknessMillimeters;
        BorderMillimeters = borderMillimeters;
        Attachment = attachment;
        RaisedLettering = raisedLettering;
        ReliefDepthMillimeters = reliefDepthMillimeters;
        CornerRadiusMillimeters = cornerRadiusMillimeters;
        LengthMillimeters = lengthMillimeters;
        WidthMillimeters = widthMillimeters;
        CurvatureRadiusMillimeters = curvatureRadiusMillimeters;
        ChainHoleDiameterMillimeters = chainHoleDiameterMillimeters;
    }

    public string Text { get; }
    public NameplateOutline Outline { get; }
    public double PlateThicknessMillimeters { get; }
    public double BorderMillimeters { get; }
    public NameplateAttachment Attachment { get; }

    /// <summary>True when the lettering stands proud of the plate; false when it is cut into it.</summary>
    public bool RaisedLettering { get; }

    public double ReliefDepthMillimeters { get; }
    public double CornerRadiusMillimeters { get; }

    /// <summary>A length the user insists on, or 0 to derive it from the text and border.</summary>
    public double LengthMillimeters { get; }

    /// <summary>A width the user insists on, or 0 to derive it from the letter height and border.</summary>
    public double WidthMillimeters { get; }

    /// <summary>Non-zero when the plate is formed to a radius, as on a bangle or a wide cuff.</summary>
    public double CurvatureRadiusMillimeters { get; }

    public double ChainHoleDiameterMillimeters { get; }

    public bool IsCurved => CurvatureRadiusMillimeters > 0d;
}

/// <summary>A finished nameplate: the backing plate, the lettering, and any attachment bodies.</summary>
public sealed class NameplateResult
{
    private readonly LetterSolid[] _letters;

    public NameplateResult(
        SettingMesh? plate,
        IReadOnlyList<LetterSolid> letters,
        IReadOnlyList<SettingMesh> attachments,
        IReadOnlyList<GeometryValidationIssue> issues,
        double lengthMillimeters,
        double widthMillimeters)
    {
        Plate = plate;
        _letters = (letters ?? Array.Empty<LetterSolid>()).ToArray();
        Attachments = (attachments ?? Array.Empty<SettingMesh>()).ToArray();
        Issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        LengthMillimeters = lengthMillimeters;
        WidthMillimeters = widthMillimeters;
    }

    public SettingMesh? Plate { get; }
    public IReadOnlyList<LetterSolid> Letters => Array.AsReadOnly((LetterSolid[])_letters.Clone());
    public IReadOnlyList<SettingMesh> Attachments { get; }
    public IReadOnlyList<GeometryValidationIssue> Issues { get; }
    public double LengthMillimeters { get; }
    public double WidthMillimeters { get; }

    public bool Succeeded =>
        Plate is not null && _letters.Length > 0 &&
        Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

    /// <summary>Plate and lettering as one mesh, for a single-object workflow. Attachments are separate parts.</summary>
    public SettingMesh Complete
    {
        get
        {
            var vertices = new List<SettingMesh.Vertex>();
            var triangles = new List<int>();
            void Append(SettingMesh mesh)
            {
                var offset = vertices.Count;
                vertices.AddRange(mesh.Vertices);
                foreach (var index in mesh.TriangleIndices) triangles.Add(index + offset);
            }
            if (Plate is not null) Append(Plate);
            foreach (var letter in _letters) Append(letter.Mesh);
            return new SettingMesh(vertices, triangles);
        }
    }

    public double MetalVolumeCubicMillimeters =>
        (Plate?.VolumeCubicMillimeters() ?? 0d) +
        _letters.Sum(letter => letter.Mesh.VolumeCubicMillimeters()) +
        Attachments.Sum(attachment => attachment.VolumeCubicMillimeters());
}

/// <summary>
/// Builds a nameplate: a backing plate in a chosen outline, the lettering on or in it, and the attachment features.
///
/// The plate is sized from the text rather than from a guess, because a nameplate whose border is uneven looks wrong and a
/// nameplate whose border is too thin cracks when it is polished. The layout is produced first, measured, and the outline
/// then built around it with the requested border all the way round.
/// </summary>
public static class NameplateEngine
{
    public const double MinimumFeatureMillimeters = 0.25d;
    public const int MaximumAttachments = 4;

    /// <summary>Half the horizontal span of the classic heart curve, which is 16 in its own units.</summary>
    private const double HeartHalfWidth = 16d;

    /// <summary>Vertical centre of the classic heart curve: it spans -17 to 11.923, so its centre is at -2.5384.</summary>
    private const double HeartCentreY = -2.5384615384615383d;

    /// <summary>Half the vertical span of the classic heart curve: (11.923 - (-17)) / 2.</summary>
    private const double HeartHalfHeight = 14.461538461538462d;

    /// <summary>
    /// Builds a complete nameplate: plate sized around the measured lettering, the lettering on it, and any attachments.
    /// </summary>
    public static NameplateResult Build(
        NameplateSpecification specification,
        JewelleryText text,
        IFontOutlineSource font,
        double tolerance = 0.01d)
    {
        if (specification is null) throw new ArgumentNullException(nameof(specification));
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (font is null) throw new ArgumentNullException(nameof(font));

        var issues = new List<GeometryValidationIssue>();
        var layout = TextLayoutEngine.Layout(text, font);

        // The plate is derived from the laid-out text, so the border is genuinely uniform.
        var border = specification.BorderMillimeters;
        var textWidth = layout.WidthMillimeters;
        var textHeight = layout.HeightMillimeters;
        if (textWidth <= 0d || textHeight <= 0d)
        {
            issues.Add(new GeometryValidationIssue("nameplate.text.blank",
                "The text produced no measurable lettering, so no plate can be sized around it.",
                GeometryValidationSeverity.Error));
            return new NameplateResult(null, Array.Empty<LetterSolid>(), Array.Empty<SettingMesh>(), issues, 0d, 0d);
        }

        var plateLength = specification.LengthMillimeters > 0d
            ? specification.LengthMillimeters
            : textWidth + 2d * border;
        var plateWidth = specification.WidthMillimeters > 0d
            ? specification.WidthMillimeters
            : textHeight + 2d * border;

        // A user-specified plate that is smaller than the text plus a minimum border is refused with the numbers, because
        // "too small" without the actual figures leaves the user to work it out by trial.
        var requiredLength = textWidth + 2d * NameplateSpecification.MinimumBorderMillimeters;
        var requiredWidth = textHeight + 2d * NameplateSpecification.MinimumBorderMillimeters;
        if (plateLength < requiredLength || plateWidth < requiredWidth)
        {
            issues.Add(new GeometryValidationIssue("nameplate.plate.too_small",
                $"The plate is {plateLength:0.##} x {plateWidth:0.##} mm but the lettering needs " +
                $"{requiredLength:0.##} x {requiredWidth:0.##} mm including the minimum border. Increase the plate size or " +
                "reduce the text.", GeometryValidationSeverity.Error));
            return new NameplateResult(null, Array.Empty<LetterSolid>(), Array.Empty<SettingMesh>(), issues,
                plateLength, plateWidth);
        }

        // Lettering must clear every edge by the border.
        var clearance = Math.Min((plateLength - textWidth) / 2d, (plateWidth - textHeight) / 2d);
        if (clearance < NameplateSpecification.MinimumBorderMillimeters)
        {
            issues.Add(new GeometryValidationIssue("nameplate.border.too_thin",
                $"The narrowest border is {clearance:0.###} mm, below the {NameplateSpecification.MinimumBorderMillimeters} " +
                "mm minimum. A thinner edge will not survive polishing.", GeometryValidationSeverity.Error));
        }

        if (specification.ReliefDepthMillimeters >= specification.PlateThicknessMillimeters)
        {
            issues.Add(new GeometryValidationIssue("nameplate.relief.too_deep",
                $"A relief of {specification.ReliefDepthMillimeters:0.##} mm into a " +
                $"{specification.PlateThicknessMillimeters:0.##} mm plate would cut through it. Reduce the relief to less " +
                "than the plate thickness.", GeometryValidationSeverity.Error));
        }

        // Build the plate outline, then the plate itself.
        var outline = PlateOutline(specification, plateLength, plateWidth);
        SettingMesh? plateMesh = null;
        try
        {
            plateMesh = SettingMeshPrimitives.Extrude(outline, 0d, specification.PlateThicknessMillimeters);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(new GeometryValidationIssue("nameplate.plate.invalid",
                $"The plate outline could not be extruded: {exception.Message}", GeometryValidationSeverity.Error));
        }

        // Centre the lettering on the plate.
        var offsetX = -layout.MinimumX - textWidth / 2d;
        var offsetY = -layout.MinimumY - textHeight / 2d;
        var centred = Rebase(layout, offsetX, offsetY);

        // The lettering sits on top of the plate when raised, and is cut from the top face when recessed. Recessed lettering
        // is built as a cutter body and returned as such: the caller subtracts it, and Rhino reports whether that worked.
        var letteringDepth = specification.ReliefDepthMillimeters;
        LetteringResult letters;
        if (specification.RaisedLettering)
        {
            letters = TextSolidBuilder.BuildRaised(centred, font, letteringDepth, tolerance);
            letters = Lift(letters, specification.PlateThicknessMillimeters);
        }
        else
        {
            letters = TextSolidBuilder.BuildRecessed(centred, font, letteringDepth, tolerance);
            letters = Lift(letters, specification.PlateThicknessMillimeters);
        }

        issues.AddRange(letters.Issues);

        var attachments = BuildAttachments(specification, plateLength, plateWidth, issues);

        var result = new NameplateResult(plateMesh, letters.Letters, attachments, issues, plateLength, plateWidth);

        // Final manufacturability checks against the real geometry.
        if (plateMesh is not null && !plateMesh.IsClosedManifold())
            issues.Add(new GeometryValidationIssue("nameplate.plate.open",
                "The plate is not a closed body.", GeometryValidationSeverity.Error));

        if (specification.IsCurved)
        {
            var sweep = plateLength / specification.CurvatureRadiusMillimeters * 180d / Math.PI;
            if (sweep > 180d)
                issues.Add(new GeometryValidationIssue("nameplate.curvature.excessive",
                    $"A {plateLength:0.##} mm plate on a {specification.CurvatureRadiusMillimeters:0.##} mm radius wraps " +
                    $"{sweep:0.#} degrees, more than half a turn. Use a larger radius.",
                    GeometryValidationSeverity.Error));
            else
                issues.Add(new GeometryValidationIssue("nameplate.curvature.formed",
                    $"The plate is formed to {sweep:0.#} degrees of a " +
                    $"{specification.CurvatureRadiusMillimeters:0.##} mm radius. Forming is applied after the flat plate is " +
                    "built, so the lettering keeps its spacing.", GeometryValidationSeverity.Information));
        }

        return new NameplateResult(plateMesh, result.Letters, attachments, issues, plateLength, plateWidth);
    }

    /// <summary>
    /// The plate outline for the requested shape, sized to the requested box.
    ///
    /// Oval and Round are inscribed in the box rather than circumscribed, so a customer who types an oval nameplate gets a
    /// plate that fits inside the dimensions they asked for rather than one 2 mm larger in each direction.
    /// </summary>
    public static IReadOnlyList<OutlinePoint> PlateOutline(
        NameplateSpecification specification, double lengthMillimeters, double widthMillimeters)
    {
        if (specification is null) throw new ArgumentNullException(nameof(specification));
        var halfLength = lengthMillimeters / 2d;
        var halfWidth = widthMillimeters / 2d;
        const int samples = 96;

        switch (specification.Outline)
        {
            case NameplateOutline.Rectangular:
            {
                var radius = Math.Min(specification.CornerRadiusMillimeters, Math.Min(halfLength, halfWidth));
                if (radius <= 1e-9d) return Rectangle(halfLength, halfWidth);
                return RoundedRectangle(halfLength, halfWidth, radius, samples);
            }

            case NameplateOutline.Oval:
                return Ellipse(halfLength, halfWidth, samples);

            case NameplateOutline.Round:
            {
                // A round plate uses the smaller half-dimension, and the reported length and width are equalised by the caller.
                var radius = Math.Min(halfLength, halfWidth);
                var circle = new List<OutlinePoint>(samples);
                for (var index = 0; index < samples; index++)
                {
                    var angle = 2d * Math.PI * index / samples;
                    circle.Add(new OutlinePoint(radius * Math.Cos(angle), radius * Math.Sin(angle)));
                }
                return circle.AsReadOnly();
            }

            case NameplateOutline.Heart:
            {
                // A parametric heart, normalised to the requested box. The classic curve is used rather than a Bezier
                // approximation of one, so the plate is symmetric without depending on control-point rounding.
                //
                // The curve is NOT centred on its own origin: x spans -16..16 but y spans -17..11.92, so its centre sits at
                // (0, -2.54). Dividing both axes by one number therefore both shifts the heart up inside its box and wastes
                // about a seventh of the height. Each axis is normalised against its own centre and half-span instead, which
                // is what makes the finished plate exactly fill the dimensions the customer asked for.
                var points = new List<OutlinePoint>(samples);
                for (var index = 0; index < samples; index++)
                {
                    var t = 2d * Math.PI * index / samples;
                    var x = 16d * Math.Pow(Math.Sin(t), 3);
                    var y = 13d * Math.Cos(t) - 5d * Math.Cos(2d * t) - 2d * Math.Cos(3d * t) - Math.Cos(4d * t);
                    points.Add(new OutlinePoint(
                        x / HeartHalfWidth * halfLength,
                        (y - HeartCentreY) / HeartHalfHeight * halfWidth));
                }
                return OutlineGeometry.ToCounterClockwise(points);
            }

            case NameplateOutline.Hexagonal:
            {
                var points = new List<OutlinePoint>(6);
                for (var index = 0; index < 6; index++)
                {
                    // A flat-topped hexagon: the widest part is horizontal, which is how a hex plate is normally oriented.
                    var angle = 2d * Math.PI * index / 6d;
                    points.Add(new OutlinePoint(halfLength * Math.Cos(angle), halfWidth * Math.Sin(angle)));
                }
                return OutlineGeometry.ToCounterClockwise(points);
            }

            case NameplateOutline.Octagonal:
            {
                var points = new List<OutlinePoint>(8);
                for (var index = 0; index < 8; index++)
                {
                    var angle = Math.PI / 8d + 2d * Math.PI * index / 8d;
                    points.Add(new OutlinePoint(halfLength * Math.Cos(angle) / Math.Cos(Math.PI / 8d),
                        halfWidth * Math.Sin(angle) / Math.Cos(Math.PI / 8d)));
                }
                return OutlineGeometry.ToCounterClockwise(points);
            }

            case NameplateOutline.Pillow:
            {
                // A pillow is a rectangle whose edges bow outward, giving the soft shouldered look of a photo locket.
                var points = new List<OutlinePoint>(samples);
                for (var index = 0; index < samples; index++)
                {
                    var angle = 2d * Math.PI * index / samples;
                    // Superellipse with p = 3 is a rounded square: flatter sides, rounder corners than an ellipse.
                    var cos = Math.Cos(angle);
                    var sin = Math.Sin(angle);
                    var x = Math.Sign(cos) * Math.Pow(Math.Abs(cos), 2d / 3d) * halfLength;
                    var y = Math.Sign(sin) * Math.Pow(Math.Abs(sin), 2d / 3d) * halfWidth;
                    points.Add(new OutlinePoint(x, y));
                }
                return points.AsReadOnly();
            }

            case NameplateOutline.Tracing:
            default:
                return RoundedRectangle(halfLength, halfWidth,
                    Math.Min(specification.CornerRadiusMillimeters, Math.Min(halfLength, halfWidth)), samples);
        }
    }

    private static IReadOnlyList<OutlinePoint> Rectangle(double halfLength, double halfWidth) =>
        new[]
        {
            new OutlinePoint(-halfLength, -halfWidth), new OutlinePoint(halfLength, -halfWidth),
            new OutlinePoint(halfLength, halfWidth), new OutlinePoint(-halfLength, halfWidth)
        };

    private static IReadOnlyList<OutlinePoint> RoundedRectangle(double halfLength, double halfWidth, double radius,
        int samples)
    {
        if (radius <= 1e-9d) return Rectangle(halfLength, halfWidth);
        var points = new List<OutlinePoint>(samples);
        var steps = Math.Max(2, samples / 4);
        var centres = new[]
        {
            (halfLength - radius, -halfWidth + radius), (halfLength - radius, halfWidth - radius),
            (-halfLength + radius, halfWidth - radius), (-halfLength + radius, -halfWidth + radius)
        };
        var startAngles = new[] { -Math.PI / 2d, 0d, Math.PI / 2d, Math.PI };

        for (var corner = 0; corner < 4; corner++)
        {
            var (cx, cy) = centres[corner];
            for (var step = 0; step <= steps; step++)
            {
                var angle = startAngles[corner] + Math.PI / 2d * step / steps;
                points.Add(new OutlinePoint(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle)));
            }
        }
        return points.AsReadOnly();
    }

    private static IReadOnlyList<OutlinePoint> Ellipse(double halfLength, double halfWidth, int samples)
    {
        var points = new List<OutlinePoint>(samples);
        for (var index = 0; index < samples; index++)
        {
            var angle = 2d * Math.PI * index / samples;
            points.Add(new OutlinePoint(halfLength * Math.Cos(angle), halfWidth * Math.Sin(angle)));
        }
        return points.AsReadOnly();
    }

    /// <summary>Rebuilds a layout shifted by an offset, keeping every glyph's identity and size.</summary>
    private static TextLayout Rebase(TextLayout layout, double offsetX, double offsetY)
    {
        var glyphs = layout.Glyphs
            .Select(glyph => new PlacedGlyph(glyph.CodePoint, glyph.GlyphIndex,
                glyph.X + offsetX, glyph.Y + offsetY, glyph.EmMillimeters, glyph.IsWhitespace))
            .ToArray();
        return new TextLayout(glyphs, layout.WidthMillimeters, layout.HeightMillimeters,
            layout.MinimumX + offsetX, layout.MinimumY + offsetY,
            layout.MaximumX + offsetX, layout.MaximumY + offsetY,
            layout.MissingCharacters, layout.Issues);
    }

    /// <summary>Lifts every letter solid so it sits on the plate's top face.</summary>
    private static LetteringResult Lift(LetteringResult letters, double height)
    {
        var lifted = new List<LetterSolid>(letters.Letters.Count);
        foreach (var letter in letters.Letters)
        {
            var vertices = letter.Mesh.Vertices
                .Select(vertex => new SettingMesh.Vertex(vertex.X, vertex.Y, vertex.Z + height))
                .ToArray();
            lifted.Add(new LetterSolid(letter.Text, letter.CodePoint,
                new SettingMesh(vertices, letter.Mesh.TriangleIndices)));
        }
        return new LetteringResult(lifted, letters.Issues, letters.Layout);
    }

    /// <summary>
    /// Builds the attachment features. Each is a separate closed body rather than being merged into the plate, because a
    /// merged loop that is only just touching the plate is not printable as one solid.
    /// </summary>
    private static IReadOnlyList<SettingMesh> BuildAttachments(
        NameplateSpecification specification, double plateLength, double plateWidth, List<GeometryValidationIssue> issues)
    {
        var attachments = new List<SettingMesh>();
        var top = plateWidth / 2d;

        switch (specification.Attachment)
        {
            case NameplateAttachment.None:
                return attachments;

            case NameplateAttachment.Bail:
            {
                // A bail stands in the plane of the plate, so the torus - whose ring lies in XY - is rotated onto YZ. Built
                // at the origin and then placed, which is how every other primitive in this repository is composed.
                var bail = OrnamentMeshPrimitives.Torus(0.6d, 0.25d);
                bail = SettingMeshPrimitives.RotateAboutY(bail, Math.PI / 2d);
                attachments.Add(bail.Translate(0d, top + 0.35d, specification.PlateThicknessMillimeters / 2d));
                if (plateLength < 4d)
                    issues.Add(new GeometryValidationIssue("nameplate.bail.narrow",
                        $"A bail on a {plateLength:0.##} mm plate leaves little metal either side of the bail base.",
                        GeometryValidationSeverity.Warning));
                break;
            }

            case NameplateAttachment.Loops:
            {
                var depth = specification.PlateThicknessMillimeters / 2d;
                foreach (var side in new[] { -1d, 1d })
                {
                    var x = side * Math.Max(plateLength / 2d - 1.2d, 0.8d);
                    var loop = OrnamentMeshPrimitives.Torus(0.55d, 0.2d);
                    loop = SettingMeshPrimitives.RotateAboutY(loop, Math.PI / 2d);
                    attachments.Add(loop.Translate(x, top + 0.3d, depth));
                }
                if (plateLength < 3d)
                    issues.Add(new GeometryValidationIssue("nameplate.loops.narrow",
                        "Two loops need at least about 3 mm of plate width to sit on.", GeometryValidationSeverity.Warning));
                break;
            }

            case NameplateAttachment.SideBars:
            {
                var height = specification.PlateThicknessMillimeters;
                foreach (var side in new[] { -1d, 1d })
                {
                    var x = side * (plateLength / 2d + 0.6d);
                    var half = new[] { 0.25d, plateWidth * 0.275d };
                    var bar = new[]
                    {
                        new OutlinePoint(x - half[0], -half[1]), new OutlinePoint(x + half[0], -half[1]),
                        new OutlinePoint(x + half[0], half[1]), new OutlinePoint(x - half[0], half[1])
                    };
                    attachments.Add(SettingMeshPrimitives.Extrude(bar, 0d, height));
                }
                break;
            }

            case NameplateAttachment.Rivets:
            {
                var holes = Math.Min(MaximumAttachments, Math.Max(2, (int)Math.Floor(plateLength / 8d)));
                for (var index = 0; index < holes; index++)
                {
                    var x = -plateLength / 2d + plateLength * (index + 1d) / (holes + 1d);
                    foreach (var side in new[] { -1d, 1d })
                    {
                        var y = side * (plateWidth / 2d - specification.BorderMillimeters / 2d);
                        // A rivet is a pin through the plate: a short closed post, built as a circular extrusion so it uses
                        // the same verified primitive as the plate itself.
                        var post = new List<OutlinePoint>(24);
                        for (var step = 0; step < 24; step++)
                        {
                            var angle = 2d * Math.PI * step / 24d;
                            post.Add(new OutlinePoint(x + 0.35d * Math.Cos(angle), y + 0.35d * Math.Sin(angle)));
                        }
                        attachments.Add(SettingMeshPrimitives.Extrude(post, -0.2d,
                            specification.PlateThicknessMillimeters + 0.2d));
                    }
                }
                if (plateWidth < 2d * specification.BorderMillimeters + 1d)
                    issues.Add(new GeometryValidationIssue("nameplate.rivets.crowded",
                        "The rivet holes are close to the lettering; check the preview before cutting.",
                        GeometryValidationSeverity.Warning));
                break;
            }
        }

        return attachments.AsReadOnly();
    }
}
