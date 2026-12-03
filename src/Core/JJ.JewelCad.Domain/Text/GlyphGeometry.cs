namespace JJ.JewelCad.Domain.Text;

/// <summary>
/// Turns a glyph outline into closed planar contours in millimetres.
///
/// Two decisions here matter more than they look:
///
/// 1. Flattening tolerance is a parameter, not a constant. The document has a tolerance, and geometry that ignores it is
///    geometry Rhino will flag. A caller generating a preview passes a coarse tolerance; a caller generating the metal passes
///    the document's.
///
/// 2. Holes are resolved by nesting, not by winding order. Fonts disagree about contour direction — most make counters
///    clockwise, some do not, and a composite glyph can inherit a direction from a component — so trusting winding produces
///    letters whose counters are filled on some fonts and correct on others. Even-odd containment is what the format actually
///    specifies, and it is what makes A, B, D, O, P and R correct on every font rather than on the fonts that happened to be
///    tested.
/// </summary>
public static class GlyphGeometry
{
    public const int MinimumFlatteningSteps = 2;
    public const int MaximumFlatteningSteps = 64;
    public const double MinimumToleranceMillimeters = 0.0005d;
    public const double MaximumToleranceMillimeters = 0.5d;

    /// <summary>A contour plus the level at which it nests: 0 is an outer boundary, 1 a hole, 2 an island inside a hole.</summary>
    public sealed record NestedContour(IReadOnlyList<OutlinePoint> Points, int Depth, double SignedArea)
    {
        /// <summary>True when this contour encloses material: even depths are outer boundaries, odd depths are holes.</summary>
        public bool IsOuter => Depth % 2 == 0;
    }

    /// <summary>
    /// Flattens one glyph contour to a closed polyline in millimetres.
    ///
    /// Quadratic segments are subdivided adaptively: the number of steps for a segment is chosen from its control-point
    /// deviation, so a nearly straight stem costs one step while a bowl costs several. A fixed step count either over-samples
    /// straight segments into thousands of collinear points — which then fail Rhino's duplicate-point checks — or
    /// under-samples curves into visible facets.
    /// </summary>
    public static IReadOnlyList<OutlinePoint> Flatten(
        GlyphContour contour, double emMillimeters, double unitsPerEm, double originX, double originY, double tolerance)
    {
        if (contour is null) throw new ArgumentNullException(nameof(contour));
        if (unitsPerEm <= 0) throw new DomainValidationException("Units per em must be positive.", nameof(unitsPerEm));
        if (!Guard.IsFiniteValue(emMillimeters) || emMillimeters <= 0)
            throw new DomainValidationException("An em size must be positive and finite.", nameof(emMillimeters));
        if (!Guard.IsFiniteValue(tolerance) || tolerance < MinimumToleranceMillimeters ||
            tolerance > MaximumToleranceMillimeters)
            throw new DomainValidationException(
                $"A flattening tolerance must be within [{MinimumToleranceMillimeters}, {MaximumToleranceMillimeters}] mm.",
                nameof(tolerance));

        var scale = emMillimeters / unitsPerEm;
        var points = new List<OutlinePoint>(contour.Count * 2);

        void Add(GlyphPoint point)
        {
            var x = originX + point.X * scale;
            var y = originY + point.Y * scale;
            // Consecutive duplicates make an outline that Rhino rejects as degenerate; they are dropped here rather than
            // being reported, because they are an artefact of flattening and carry no design intent.
            if (points.Count > 0)
            {
                var last = points[points.Count - 1];
                if (Math.Abs(last.X - x) < 1e-9d && Math.Abs(last.Y - y) < 1e-9d) return;
            }
            points.Add(new OutlinePoint(x, y));
        }

        foreach (var (start, control, end) in contour.Segments())
        {
            Add(start);

            var ax = start.X * scale;
            var ay = start.Y * scale;
            var bx = control.X * scale;
            var by = control.Y * scale;
            var cx = end.X * scale;
            var cy = end.Y * scale;

            // The deviation of the control point from the chord bounds the error of a single step; steps scale with its
            // square root, which is the standard result for quadratic subdivision.
            var chordX = cx - ax;
            var chordY = cy - ay;
            var chordLength = Math.Sqrt(chordX * chordX + chordY * chordY);
            var controlOffset = Math.Abs((bx - ax) * chordY - (by - ay) * chordX);
            var deviation = chordLength > 1e-12d ? controlOffset / chordLength : 0d;

            var steps = MinimumFlatteningSteps;
            if (deviation > tolerance)
            {
                var ratio = deviation / tolerance;
                steps = (int)Math.Ceiling(MinimumFlatteningSteps * Math.Sqrt(ratio));
                if (steps > MaximumFlatteningSteps) steps = MaximumFlatteningSteps;
            }

            for (var step = 1; step < steps; step++)
            {
                var t = (double)step / steps;
                var inverse = 1d - t;
                var x = inverse * inverse * ax + 2d * inverse * t * bx + t * t * cx;
                var y = inverse * inverse * ay + 2d * inverse * t * by + t * t * cy;
                points.Add(new OutlinePoint(originX + x, originY + y));
            }
        }

        // The final point of the last segment repeats the first; a closed polygon must not store it.
        while (points.Count > 1)
        {
            var first = points[0];
            var last = points[points.Count - 1];
            if (Math.Abs(first.X - last.X) < 1e-9d && Math.Abs(first.Y - last.Y) < 1e-9d) points.RemoveAt(points.Count - 1);
            else break;
        }

        return points.AsReadOnly();
    }

    /// <summary>
    /// Flattens every contour of a glyph and classifies each by nesting depth.
    ///
    /// A contour's depth is how many other contours contain it. That is the even-odd rule the font format specifies, and it
    /// is what makes a counter a hole regardless of which way the font wound it.
    /// </summary>
    public static IReadOnlyList<NestedContour> FlattenGlyph(
        GlyphOutline glyph, double emMillimeters, double unitsPerEm, double originX, double originY, double tolerance)
    {
        if (glyph is null) throw new ArgumentNullException(nameof(glyph));

        var contours = new List<(IReadOnlyList<OutlinePoint> Points, double Area)>();
        foreach (var contour in glyph.Contours)
        {
            var flattened = Flatten(contour, emMillimeters, unitsPerEm, originX, originY, tolerance);
            if (flattened.Count < 3) continue;
            var area = OutlineGeometry.SignedArea(flattened);
            // A contour with no area is a degenerate sliver: it cannot be a hole and cannot be extruded, so it is dropped.
            if (Math.Abs(area) < 1e-12d) continue;
            contours.Add((flattened, area));
        }

        var nested = new List<NestedContour>(contours.Count);
        for (var index = 0; index < contours.Count; index++)
        {
            var depth = 0;
            for (var other = 0; other < contours.Count; other++)
            {
                if (other == index) continue;
                // Only a *larger* contour can contain this one. Comparing areas first avoids a full point-in-polygon test for
                // most pairs on a glyph with many contours, which matters on CJK faces with dozens of strokes.
                if (Math.Abs(contours[other].Area) <= Math.Abs(contours[index].Area)) continue;
                var probe = contours[index].Points[0];
                if (OutlineGeometry.Contains(contours[other].Points, probe.X, probe.Y)) depth++;
            }
            nested.Add(new NestedContour(contours[index].Points, depth, contours[index].Area));
        }

        // Outermost first, so a builder consuming the list meets boundaries before the holes they contain.
        nested.Sort((left, right) =>
        {
            var byDepth = left.Depth.CompareTo(right.Depth);
            return byDepth != 0 ? byDepth : Math.Abs(right.SignedArea).CompareTo(Math.Abs(left.SignedArea));
        });
        return nested.AsReadOnly();
    }
}
