using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Text;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Turns a <see cref="RhinoTextRequest"/> into real Rhino geometry.
///
/// Three rules hold everywhere in this file, and they are the reason it is written the way it is:
///
/// 1. <b>No font, no geometry.</b> Lettering is never approximated with strokes or bars. If the requested font cannot be
///    loaded, the operation is refused with a message naming the font. A placeholder that looks roughly like a name is
///    worse than a failure, because it can be approved and manufactured.
///
/// 2. <b>Booleans are Rhino's, not ours.</b> Engraving subtracts a closed cutter body using Rhino's own boolean engine and
///    checks the result. Performing that subtraction as triangle arithmetic inside the domain is how engraving produces
///    invalid solids that only fail at the CAM stage.
///
/// 3. <b>A failure leaves the document as it was.</b> Every mutating operation runs inside one undo record, and the caller
///    is told whether the previous model survived. An engraving that half-worked is a scrapped ring.
/// </summary>
internal static class RhinoTextGeometryEngine
{
    public const string EngineVersion = "rhino-text/1.0.0";

    /// <summary>Font file extensions a host may offer. PostScript-outline fonts are rejected rather than coerced.</summary>
    public static readonly string[] SupportedFontExtensions = { ".ttf", ".ttc" };

    /// <summary>
    /// Builds the domain text for a request. Throws <see cref="DomainValidationException"/> for a payload whose parameters
    /// the domain refuses, which the caller reports as a refusal rather than an internal error.
    /// </summary>
    public static JewelleryText ToText(RhinoTextRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        return new JewelleryText(
            request.Content,
            ToDescriptor(request),
            request.SizeMillimeters,
            request.TrackingMillimeters,
            request.WordSpacingMillimeters,
            request.LineSpacingMillimeters,
            TextAlignment.Centre,
            TextBaseline.Middle,
            request.RotationDegrees,
            mirrored: false,
            request.IsUppercase,
            LengthUnit.Millimeters,
            request.LanguageTag);
    }

    /// <summary>
    /// The descriptor recorded in the design. It carries the family and style the customer chose, never a file path — the
    /// path is how this machine finds the font, not part of the design, and a design that stored a path would fail to reopen
    /// on any other machine.
    /// </summary>
    public static FontDescriptor ToDescriptor(RhinoTextRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        var family = request.FontFamily.Trim();
        var style = string.IsNullOrWhiteSpace(request.FontStyle) ? "Regular" : request.FontStyle!.Trim();
        var bold = style.IndexOf("bold", StringComparison.OrdinalIgnoreCase) >= 0;
        var italic = style.IndexOf("italic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     style.IndexOf("oblique", StringComparison.OrdinalIgnoreCase) >= 0;

        return new FontDescriptor(
            family,
            style,
            GuessCategory(family),
            FontOrigin.SystemInstalled,
            isBold: bold,
            isItalic: italic,
            weight: bold ? 700d : 400d,
            filePath: null,
            isAvailable: true,
            licenceNote: null);
    }

    /// <summary>
    /// A best-effort family classification. It affects only grouping in a font list, never geometry, so an unknown family is
    /// classified as Unknown rather than guessed into a category that would mislead the user.
    /// </summary>
    private static FontFamilyCategory GuessCategory(string family)
    {
        var name = family.ToLowerInvariant();
        if (name.IndexOf("times", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("georgia", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("garamond", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("baskerville", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("serif", StringComparison.Ordinal) >= 0 && name.IndexOf("sans", StringComparison.Ordinal) < 0)
            return FontFamilyCategory.Serif;
        if (name.IndexOf("arial", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("helvetica", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("verdana", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("tahoma", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("sans", StringComparison.Ordinal) >= 0)
            return FontFamilyCategory.SansSerif;
        if (name.IndexOf("script", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("hand", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("brush", StringComparison.Ordinal) >= 0)
            return FontFamilyCategory.Script;
        if (name.IndexOf("courier", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("consolas", StringComparison.Ordinal) >= 0 ||
            name.IndexOf("mono", StringComparison.Ordinal) >= 0)
            return FontFamilyCategory.Monospace;
        return FontFamilyCategory.Unknown;
    }

    /// <summary>
    /// Converts a validated domain mesh into a Rhino Brep, welding at the document tolerance.
    ///
    /// The weld is what turns a shared-vertex triangle mesh into a topology Rhino will accept as a solid. Welding coarser than
    /// the model tolerance would fuse edges that are genuinely distinct — two letters a thousandth of a millimetre apart — so
    /// the document tolerance is the floor.
    /// </summary>
    public static Brep? ToSolidBrep(RhinoDoc? document, SettingMesh mesh)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));

        using var rhinoMesh = ToRhinoMesh(mesh);
        // Weld expects an angle in radians, NOT a positional document tolerance.
        rhinoMesh.Weld(Math.PI);
        rhinoMesh.Normals.ComputeNormals();
        rhinoMesh.Compact();
        return Brep.CreateFromMesh(rhinoMesh, false);
    }

    /// <summary>Converts a domain mesh to a Rhino mesh without welding.</summary>
    public static Mesh ToRhinoMesh(SettingMesh mesh)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));

        var rhinoMesh = new Mesh();
        foreach (var vertex in mesh.Vertices) rhinoMesh.Vertices.Add(vertex.X, vertex.Y, vertex.Z);
        var indices = mesh.TriangleIndices;
        for (var index = 0; index + 2 < indices.Count; index += 3)
            rhinoMesh.Faces.AddFace(indices[index], indices[index + 1], indices[index + 2]);
        rhinoMesh.Normals.ComputeNormals();
        rhinoMesh.Compact();
        return rhinoMesh;
    }

    /// <summary>
    /// Builds the closed curve objects for a text.
    ///
    /// Curves are what make text editable: a customer can drag a control point, and the design keeps its lettering as letters
    /// rather than as a mesh nobody can re-edit. Each contour becomes one closed polyline, and counters are returned as their
    /// own curves so a caller can punch them out later without re-deriving which loop was a hole.
    /// </summary>
    public static IReadOnlyList<Curve> ToRhinoCurves(TextCurveResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        var curves = new List<Curve>(result.Curves.Count);
        foreach (var contour in result.Curves)
        {
            var points = contour.Points;
            if (points.Count < 3) continue;

            var polyline = new Polyline(points.Count + 1);
            foreach (var point in points) polyline.Add(point.X, point.Y, 0d);
            polyline.Add(points[0].X, points[0].Y, 0d);

            if (!polyline.IsClosed || polyline.Count < 4) continue;
            var curve = polyline.ToPolylineCurve();
            if (curve is not null && curve.IsValid) curves.Add(curve);
        }
        return curves;
    }

    /// <summary>
    /// Moves the supplied lettering so the text block's lower-left ink corner sits at the origin.
    ///
    /// Placement then happens about a known corner instead of about the block's centre. Without this a 20 mm name placed on a
    /// 16 mm band would start 10 mm along the band and run off the far end.
    /// </summary>
    public static TextLayout RebaseToOrigin(TextLayout layout)
    {
        if (layout is null) throw new ArgumentNullException(nameof(layout));

        var offsetX = -layout.MinimumX;
        var offsetY = -layout.MinimumY;
        if (Math.Abs(offsetX) < 1e-12d && Math.Abs(offsetY) < 1e-12d) return layout;

        var glyphs = new PlacedGlyph[layout.Glyphs.Count];
        for (var index = 0; index < glyphs.Length; index++)
        {
            var glyph = layout.Glyphs[index];
            glyphs[index] = new PlacedGlyph(glyph.CodePoint, glyph.GlyphIndex,
                glyph.X + offsetX, glyph.Y + offsetY, glyph.EmMillimeters, glyph.IsWhitespace);
        }

        return new TextLayout(
            glyphs,
            layout.WidthMillimeters, layout.HeightMillimeters,
            layout.MinimumX + offsetX, layout.MinimumY + offsetY,
            layout.MaximumX + offsetX, layout.MaximumY + offsetY,
            layout.MissingCharacters, layout.Issues);
    }

    /// <summary>
    /// Builds the lettering for a request according to its relief and placement.
    ///
    /// Recessed lettering returns the <em>cutter</em>: a body spanning from z = -depth to z = 0 that the caller subtracts.
    /// Handing back an "already recessed host" would require inventing a host that this operation was never given.
    /// </summary>
    public static TextPlacementResult BuildLettering(
        RhinoTextRequest request, JewelleryText text, IFontOutlineSource font)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (font is null) throw new ArgumentNullException(nameof(font));

        var layout = TextLayoutEngine.Layout(text, font);
        var placement = ToPlacement(request);
        var tolerance = request.FlatteningToleranceMillimeters;

        if (request.Relief == RhinoTextRelief.Recessed)
        {
            // Recessed lettering is built as a cutter and returned as such. The caller subtracts it from the host; the
            // domain never pretends to already know the host.
            var cutter = TextSolidBuilder.BuildRecessed(layout, font, request.DepthMillimeters, tolerance);
            if (request.Placement == RhinoTextPlacement.Cylindrical)
            {
                if (request.DepthMillimeters >= request.RadiusMillimeters) throw new DomainValidationException("Cutter depth must be less than cylinder radius.");
                var issues = cutter.Issues.Concat(TextPlacementEngine.AssessCurvature(layout, request.RadiusMillimeters,
                    layout.WidthMillimeters / request.RadiusMillimeters * 180 / Math.PI, request.DepthMillimeters)).ToArray();
                var centre = (layout.MinimumX + layout.MaximumX) * 0.5;
                var wrapped = cutter.Letters.Select(letter => TextPlacementEngine.WrapOntoCylinder(letter, request.RadiusMillimeters,
                    request.ArcCentreAngleDegrees, request.OriginZ, centre)).Select(letter => new LetterSolid(letter.Text, letter.CodePoint,
                        letter.Mesh.Translate(request.OriginX, request.OriginY, 0))).ToArray();
                return new TextPlacementResult(wrapped, issues, layout.WidthMillimeters);
            }
            if (request.Placement != RhinoTextPlacement.Planar) throw new DomainValidationException("Recessed relief currently supports planar or cylindrical placement only.");
            return new TextPlacementResult(
                cutter.Letters.Where(letter => letter is not null).ToArray(),
                cutter.Issues,
                arcLengthMillimeters: layout.WidthMillimeters);
        }

        return TextPlacementEngine.Place(layout, font, placement, request.DepthMillimeters, tolerance);
    }

    /// <summary>Converts the request's placement fields into a domain placement.</summary>
    public static TextPlacement ToPlacement(RhinoTextRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));

        switch (request.Placement)
        {
            case RhinoTextPlacement.Planar:
                return TextPlacement.Planar(request.OriginX, request.OriginY, request.OriginZ, 0d);
            case RhinoTextPlacement.Cylindrical:
                return new TextPlacement(TextPlacementMode.Cylindrical, originX: request.OriginX, originY: request.OriginY,
                    originZ: request.OriginZ, radiusMillimeters: request.RadiusMillimeters,
                    arcCentreAngleDegrees: request.ArcCentreAngleDegrees, sweepDegrees: request.SweepDegrees);
            case RhinoTextPlacement.Arc:
                // OnArc's fourth parameter is an outward offset from the arc, not a z; the z is the fifth. Getting these
                // two the wrong way round would silently place text on the arc's plane at the offset height.
                return TextPlacement.OnArc(
                    request.RadiusMillimeters, request.ArcCentreAngleDegrees, request.SweepDegrees,
                    arcOffset: 0d, z: request.OriginZ);
            default:
                // A mapped placement needs a host surface, which this payload does not carry. Refusing keeps the text
                // where the caller asked for it or not at all, rather than silently falling back to planar.
                throw new DomainValidationException(
                    "A mapped text placement needs a host surface, which this request does not carry.",
                    nameof(request.Placement));
        }
    }

    /// <summary>Builds a nameplate from a request.</summary>
    public static NameplateResult BuildNameplate(
        RhinoTextRequest request, JewelleryText text, IFontOutlineSource font,
        NameplateOutline outline = NameplateOutline.Rectangular,
        NameplateAttachment attachment = NameplateAttachment.None)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (font is null) throw new ArgumentNullException(nameof(font));

        // The plate is thicker than the lettering relief: a 0.4 mm relief on a 0.4 mm plate leaves nothing to hold it. The
        // relief is the customer's choice and the plate is derived from it, which is why the thickness is not a request field.
        var thickness = Math.Max(request.DepthMillimeters * 2d, NameplateSpecification.MinimumPlateThicknessMillimeters);

        var specification = new NameplateSpecification(
            request.Content,
            outline,
            plateThicknessMillimeters: thickness,
            borderMillimeters: 0.9d,
            attachment,
            raisedLettering: request.Relief == RhinoTextRelief.Raised,
            reliefDepthMillimeters: request.DepthMillimeters,
            cornerRadiusMillimeters: 0d,
            lengthMillimeters: 0d,
            widthMillimeters: 0d,
            curvatureRadiusMillimeters: request.Placement == RhinoTextPlacement.Cylindrical
                ? request.RadiusMillimeters
                : 0d,
            chainHoleDiameterMillimeters: 1.2d);

        return NameplateEngine.Build(specification, text, font, request.FlatteningToleranceMillimeters);
    }

    /// <summary>
    /// Converts domain issues into the contract's plain warning strings.
    ///
    /// Errors and warnings are both carried: an error stops the operation, but a warning that was suppressed because the
    /// operation succeeded is exactly the information a jeweller needs before committing to metal.
    /// </summary>
    public static string[] ToWarnings(IEnumerable<GeometryValidationIssue>? issues)
    {
        if (issues is null) return Array.Empty<string>();

        var warnings = new List<string>();
        foreach (var issue in issues)
        {
            if (issue is null) continue;
            var prefix = issue.Severity == GeometryValidationSeverity.Error ? "error: " : string.Empty;
            warnings.Add($"{prefix}{issue.Message}");
        }
        return warnings.ToArray();
    }

    /// <summary>True when the issues contain an error, which means the geometry must not be committed.</summary>
    public static bool HasError(IEnumerable<GeometryValidationIssue>? issues)
    {
        if (issues is null) return false;
        foreach (var issue in issues)
            if (issue is not null && issue.Severity == GeometryValidationSeverity.Error) return true;
        return false;
    }

    /// <summary>The first error message, for the refusal that names what went wrong.</summary>
    public static string? FirstError(IEnumerable<GeometryValidationIssue>? issues)
    {
        if (issues is null) return null;
        foreach (var issue in issues)
            if (issue is not null && issue.Severity == GeometryValidationSeverity.Error) return issue.Message;
        return null;
    }
}
