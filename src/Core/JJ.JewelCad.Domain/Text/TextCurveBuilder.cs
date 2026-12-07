namespace JJ.JewelCad.Domain.Text;

/// <summary>
/// A closed planar curve produced from text, carrying the parameters that made it.
///
/// This is the object that makes text *editable* in Rhino. It records the letter, the font, the characters and every
/// typographic setting alongside the geometry, so reopening a design can regenerate the curve from its source instead of
/// treating it as an anonymous polyline. Without the source parameters a saved design can be scaled and moved but never
/// corrected, which is exactly what makes text unusable in a CAD workflow.
/// </summary>
public sealed class TextCurve
{
    private readonly OutlinePoint[] _points;

    public TextCurve(
        string letter,
        int codePoint,
        IReadOnlyList<OutlinePoint> points,
        int depth,
        TextCurveSource source,
        double minimumZ = 0d,
        double maximumZ = 0d)
    {
        if ((letter is null || string.IsNullOrEmpty(letter))) throw new DomainValidationException("A text curve needs its source letter.",
            nameof(letter));
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count < 3)
            throw new DomainValidationException("A closed text curve needs at least three points.", nameof(points));

        Letter = letter;
        CodePoint = codePoint;
        _points = points.ToArray();
        Depth = depth;
        Source = source ?? throw new ArgumentNullException(nameof(source));
        MinimumZ = minimumZ;
        MaximumZ = maximumZ;
    }

    /// <summary>The character this contour belongs to, so a user can select one letter of a name.</summary>
    public string Letter { get; }

    public int CodePoint { get; }

    public IReadOnlyList<OutlinePoint> Points => Array.AsReadOnly((OutlinePoint[])_points.Clone());

    /// <summary>Nesting depth: 0 is an outer boundary, 1 a counter, 2 an island inside a counter.</summary>
    public int Depth { get; }

    /// <summary>True when this contour encloses metal rather than a hole.</summary>
    public bool IsOuter => Depth % 2 == 0;

    /// <summary>The typography that produced this curve. Regenerating from it must reproduce the same curve.</summary>
    public TextCurveSource Source { get; }

    public double MinimumZ { get; }

    public double MaximumZ { get; }

    public double Area => Math.Abs(OutlineGeometry.SignedArea(_points));

    public bool IsCounterClockwise => OutlineGeometry.SignedArea(_points) > 0d;

    /// <summary>Describes the contour for diagnostics and the design tree.</summary>
    public override string ToString() => $"{Letter} contour, depth {Depth}, {_points.Length} points";
}

/// <summary>
/// The parameters a text curve was generated from.
///
/// Deliberately a value type of plain data: it references the font by identity rather than holding an outline source, so a
/// curve can be persisted into a document and reopened on a machine that renders the font differently.
/// </summary>
public sealed record TextCurveSource(
    string Content,
    string FontId,
    string FontFaceName,
    double SizeMillimeters,
    double TrackingMillimeters,
    double WordSpacingMillimeters,
    double LineSpacingMillimeters,
    TextAlignment Alignment,
    TextBaseline Baseline,
    double RotationDegrees,
    bool Mirrored,
    double Tolerance)
{
    /// <summary>Captures the source parameters of a laid-out text.</summary>
    public static TextCurveSource From(JewelleryText text, double tolerance) => new(
        text.Content, text.Font.FontId, text.Font.FamilyName, text.SizeMillimeters, text.TrackingMillimeters,
        text.WordSpacingMillimeters, text.LineSpacingMillimeters, text.Alignment, text.Baseline, text.RotationDegrees,
        text.Mirrored, tolerance);
}

/// <summary>The result of generating curves from text: the curves, the per-letter groups, and every defect found.</summary>
public sealed class TextCurveResult
{
    private readonly TextCurve[] _curves;

    public TextCurveResult(
        IReadOnlyList<TextCurve> curves,
        IReadOnlyList<GeometryValidationIssue> issues,
        TextLayout layout)
    {
        if (curves is null) throw new ArgumentNullException(nameof(curves));
        _curves = curves.ToArray();
        Issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
    }

    public IReadOnlyList<TextCurve> Curves => Array.AsReadOnly((TextCurve[])_curves.Clone());

    /// <summary>Curves grouped by the letter that produced them, which is the unit a user edits.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<TextCurve>> ByLetter
    {
        get
        {
            var grouped = new Dictionary<string, List<TextCurve>>(StringComparer.Ordinal);
            foreach (var curve in _curves)
            {
                if (!grouped.TryGetValue(curve.Letter, out var list)) grouped[curve.Letter] = list = new List<TextCurve>();
                list.Add(curve);
            }
            return grouped.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<TextCurve>)pair.Value.AsReadOnly(),
                StringComparer.Ordinal);
        }
    }

    public IReadOnlyList<GeometryValidationIssue> Issues { get; }

    public TextLayout Layout { get; }

    public int OuterCount => _curves.Count(curve => curve.IsOuter);

    public int CounterCount => _curves.Count(curve => !curve.IsOuter);

    /// <summary>True when every contour is closed, no two are duplicates, and none self-intersects.</summary>
    public bool IsClean => _curves.Length > 0 &&
                           Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

    public double TotalArea => _curves.Sum(curve => curve.IsOuter ? curve.Area : -curve.Area);
}

/// <summary>
/// Generates closed 2D curves from text and checks them the way a curve tool must before anything is extruded.
///
/// The checks are the valuable half. An open contour, a duplicated segment or a self-intersection all produce geometry that
/// looks right on screen and fails when it is offset, extruded or booleaned — and the failure surfaces much later, as an
/// invalid object the customer cannot trace back to the text.
/// </summary>
public static class TextCurveBuilder
{
    public const double MinimumSegmentMillimeters = 1e-4d;
    public const int MaximumCurves = 2000;

    /// <summary>Generates the closed curves for a text and validates them.</summary>
    public static TextCurveResult Build(JewelleryText text, IFontOutlineSource font, double tolerance = 0.01d)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (font is null) throw new ArgumentNullException(nameof(font));

        var layout = TextLayoutEngine.Layout(text, font);
        var issues = new List<GeometryValidationIssue>(layout.Issues);
        var curves = new List<TextCurve>();
        var source = TextCurveSource.From(text, tolerance);
        var unitsPerEm = font.Metrics.UnitsPerEm;

        foreach (var placed in layout.Glyphs)
        {
            if (placed.IsWhitespace) continue;

            var glyph = font.GetGlyph(placed.CodePoint);
            if (glyph is null || glyph.IsBlank) continue;

            var nested = GlyphGeometry.FlattenGlyph(
                glyph, placed.EmMillimeters, unitsPerEm, placed.X, placed.Y, tolerance);

            var letter = char.ConvertFromUtf32(placed.CodePoint);
            foreach (var contour in nested)
            {
                if (curves.Count >= MaximumCurves)
                {
                    issues.Add(new GeometryValidationIssue("text.curves.excessive",
                        $"This text produces more than {MaximumCurves} contours. Simplify the text or split it into " +
                        "separate objects.", GeometryValidationSeverity.Error));
                    return new TextCurveResult(curves, issues, layout);
                }
                curves.Add(new TextCurve(letter, placed.CodePoint, contour.Points, contour.Depth, source));
            }
        }

        issues.AddRange(Validate(curves));

        if (curves.Count == 0)
            issues.Add(new GeometryValidationIssue("text.curves.none",
                "The text produced no curves.", GeometryValidationSeverity.Error));

        return new TextCurveResult(curves, issues, layout);
    }

    /// <summary>
    /// Checks a set of text curves for the four defects that make a contour unusable downstream: too few points, duplicate
    /// points, self-intersection, and a counter that is not inside its letter.
    /// </summary>
    public static IReadOnlyList<GeometryValidationIssue> Validate(IReadOnlyList<TextCurve> curves)
    {
        if (curves is null) throw new ArgumentNullException(nameof(curves));
        var issues = new List<GeometryValidationIssue>();

        foreach (var curve in curves)
        {
            var points = curve.Points;

            if (points.Count < 3)
            {
                issues.Add(new GeometryValidationIssue("text.curve.too_few_points",
                    $"The contour of '{curve.Letter}' has {points.Count} points and cannot be a closed region.",
                    GeometryValidationSeverity.Error));
                continue;
            }

            // Duplicate consecutive points. Rhino rejects these on join, and they make an offset fail.
            for (var index = 0; index < points.Count; index++)
            {
                var next = (index + 1) % points.Count;
                var distance = OutlineGeometry.Distance(points[index].X, points[index].Y, points[next].X, points[next].Y);
                if (distance < MinimumSegmentMillimeters)
                {
                    issues.Add(new GeometryValidationIssue("text.curve.duplicate_point",
                        $"The contour of '{curve.Letter}' has a segment of {distance:0.#######} mm between points " +
                        $"{index + 1} and {next + 1}. Such a segment cannot be offset or extruded reliably.",
                        GeometryValidationSeverity.Error));
                    break;
                }
            }

            if (SelfIntersects(points))
            {
                issues.Add(new GeometryValidationIssue("text.curve.self_intersection",
                    $"The contour of '{curve.Letter}' crosses itself. A self-intersecting region cannot be extruded into a " +
                    "valid solid; check the text and the font.", GeometryValidationSeverity.Error));
            }
        }

        // Counters must lie inside a boundary of the same letter. A counter found outside every boundary of its own letter
        // means the nesting classification was wrong, which would cut the hole in the wrong place.
        foreach (var counter in curves.Where(curve => !curve.IsOuter))
        {
            var siblings = curves.Where(curve => curve.IsOuter &&
                string.Equals(curve.Letter, counter.Letter, StringComparison.Ordinal)).ToArray();
            if (siblings.Length == 0)
            {
                issues.Add(new GeometryValidationIssue("text.curve.orphan_counter",
                    $"The counter of '{counter.Letter}' has no outer boundary in the same letter.",
                    GeometryValidationSeverity.Error));
                continue;
            }

            var probe = counter.Points[0];
            if (!siblings.Any(boundary => OutlineGeometry.Contains(boundary.Points, probe.X, probe.Y)))
            {
                issues.Add(new GeometryValidationIssue("text.curve.displaced_counter",
                    $"The counter of '{counter.Letter}' lies outside its letter, so the hole would be cut in the wrong " +
                    "place.", GeometryValidationSeverity.Error));
            }
        }

        // Two contours identical to within a tolerance are a double-cut waiting to happen.
        for (var first = 0; first < curves.Count; first++)
        {
            for (var second = first + 1; second < curves.Count; second++)
            {
                if (AreDuplicates(curves[first], curves[second]))
                {
                    issues.Add(new GeometryValidationIssue("text.curve.duplicate",
                        $"The contours of '{curves[first].Letter}' and '{curves[second].Letter}' are the same shape in the " +
                        "same place, which would cut twice.", GeometryValidationSeverity.Warning));
                }
            }
        }

        return issues.AsReadOnly();
    }

    /// <summary>
    /// Detects a self-intersecting contour.
    ///
    /// Adjacent edges share a vertex by definition, and the first edge shares one with the last, so those pairs are skipped.
    /// Everything else is a genuine crossing.
    /// </summary>
    public static bool SelfIntersects(IReadOnlyList<OutlinePoint> points)
    {
        if (points is null || points.Count < 4) return false;
        var count = points.Count;

        for (var first = 0; first < count; first++)
        {
            var firstNext = (first + 1) % count;
            for (var second = first + 1; second < count; second++)
            {
                var secondNext = (second + 1) % count;
                // Skip edges that share a vertex.
                if (first == second || firstNext == second || secondNext == first || firstNext == secondNext) continue;
                if (SegmentsProperlyIntersect(
                        points[first], points[firstNext], points[second], points[secondNext]))
                    return true;
            }
        }
        return false;
    }

    private static bool SegmentsProperlyIntersect(OutlinePoint a, OutlinePoint b, OutlinePoint c, OutlinePoint d)
    {
        double Orientation(OutlinePoint p, OutlinePoint q, OutlinePoint r) =>
            (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);

        var first = Orientation(a, b, c);
        var second = Orientation(a, b, d);
        var third = Orientation(c, d, a);
        var fourth = Orientation(c, d, b);

        // Proper crossing only: collinear touches are not flagged, because a font legitimately produces them at a stem's
        // junction and Rhino joins them without complaint.
        return ((first > 0d && second < 0d) || (first < 0d && second > 0d)) &&
               ((third > 0d && fourth < 0d) || (third < 0d && fourth > 0d));
    }

    private static bool AreDuplicates(TextCurve left, TextCurve right)
    {
        if (left.Points.Count != right.Points.Count) return false;
        if (Math.Abs(left.Area - right.Area) > 1e-6d) return false;

        // Compare starting from the same point, allowing the contour to be listed from any vertex.
        var count = left.Points.Count;
        for (var offset = 0; offset < count; offset++)
        {
            var matches = true;
            for (var index = 0; index < count; index++)
            {
                var a = left.Points[index];
                var b = right.Points[(index + offset) % count];
                if (Math.Abs(a.X - b.X) > 1e-6d || Math.Abs(a.Y - b.Y) > 1e-6d)
                {
                    matches = false;
                    break;
                }
            }
            if (matches) return true;
        }
        return false;
    }

    /// <summary>
    /// Joins curves whose endpoints coincide, returning how many joins were made.
    ///
    /// A font can store one visual contour as two abutting pieces — a stem and its serif are often separate contours that
    /// meet exactly. Extruding those separately gives two bodies that look like one letter until the boolean union is asked to
    /// handle them, so they are joined here and the count is reported rather than the change being made silently.
    /// </summary>
    public static (IReadOnlyList<TextCurve> Curves, int Joined) JoinCoincident(
        IReadOnlyList<TextCurve> curves, double tolerance = 1e-4d)
    {
        if (curves is null) throw new ArgumentNullException(nameof(curves));
        var remaining = curves.ToList();
        var result = new List<TextCurve>(curves.Count);
        var joined = 0;

        while (remaining.Count > 0)
        {
            var current = remaining[0];
            remaining.RemoveAt(0);
            var points = current.Points.ToList();
            var letter = current.Letter;
            var codePoint = current.CodePoint;
            var depth = current.Depth;
            var source = current.Source;

            var extended = true;
            while (extended)
            {
                extended = false;
                for (var candidateIndex = 0; candidateIndex < remaining.Count; candidateIndex++)
                {
                    var candidate = remaining[candidateIndex];
                    if (candidate.Depth != depth) continue;
                    if (!string.Equals(candidate.Letter, letter, StringComparison.Ordinal)) continue;

                    var candidatePoints = candidate.Points;
                    var start = points[0];
                    var end = points[points.Count - 1];
                    var candidateStart = candidatePoints[0];
                    var candidateEnd = candidatePoints[candidatePoints.Count - 1];

                    List<OutlinePoint>? combined = null;
                    if (Close(end, candidateStart)) combined = points.Concat(candidatePoints.Skip(1)).ToList();
                    else if (Close(end, candidateEnd)) combined = points.Concat(candidatePoints.Reverse().Skip(1)).ToList();
                    else if (Close(start, candidateEnd)) combined = candidatePoints.Concat(points.Skip(1)).ToList();
                    else if (Close(start, candidateStart))
                        combined = candidatePoints.Reverse().Concat(points.Skip(1)).ToList();

                    if (combined is null) continue;
                    points = combined;
                    remaining.RemoveAt(candidateIndex);
                    joined++;
                    extended = true;
                    break;
                }
            }

            // The final point repeats the first after a closed join.
            while (points.Count > 1 && Close(points[0], points[points.Count - 1])) points.RemoveAt(points.Count - 1);
            result.Add(new TextCurve(letter, codePoint, points, depth, source));
        }

        return (result.AsReadOnly(), joined);
    }

    private static bool Close(OutlinePoint a, OutlinePoint b) =>
        Math.Abs(a.X - b.X) <= 1e-4d && Math.Abs(a.Y - b.Y) <= 1e-4d;
}
