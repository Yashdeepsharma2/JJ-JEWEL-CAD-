namespace JJ.JewelCad.Domain;

/// <summary>A point on a gemstone outline in millimetres, centred on the girdle centre (x/y plane, +y toward the stone's "top").</summary>
public readonly struct OutlinePoint : IEquatable<OutlinePoint>
{
    public OutlinePoint(double x, double y)
    {
        X = x;
        Y = y;
    }

    public double X { get; }
    public double Y { get; }

    public bool Equals(OutlinePoint other) => X.Equals(other.X) && Y.Equals(other.Y);
    public override bool Equals(object? obj) => obj is OutlinePoint other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = hash * 31 + X.GetHashCode();
            hash = hash * 31 + Y.GetHashCode();
            return hash;
        }
    }
}

/// <summary>
/// Deterministic gemstone outline generator. Every shape produces its own outline family —
/// shapes are never handled as scaled circles: parametric arcs, Bézier-tapered silhouettes,
/// clipped-corner/stepped silhouettes, superellipse-rounded cushions, and the parametric heart.
/// All outlines are closed, centred at the origin, sized to the requested length (X) and width (Y),
/// and wound counter-clockwise.
/// </summary>
public static class GemstoneOutline
{
    public const int DefaultSamplesPerSide = 8;
    private const double TwoPi = Math.PI * 2d;

    /// <summary>Builds the CCW-wound outline for a built-in shape (or validates a custom one).</summary>
    public static IReadOnlyList<OutlinePoint> Generate(GemstoneShape shape, double lengthMillimeters, double widthMillimeters,
        IReadOnlyList<OutlinePoint>? customOutline = null)
    {
        if (!Guard.IsFiniteValue(lengthMillimeters) || lengthMillimeters <= 0d || lengthMillimeters > 80d)
            throw new DomainValidationException("Gemstone length must be finite and within (0, 80] mm.", nameof(lengthMillimeters));
        if (!Guard.IsFiniteValue(widthMillimeters) || widthMillimeters <= 0d || widthMillimeters > 80d)
            throw new DomainValidationException("Gemstone width must be finite and within (0, 80] mm.", nameof(widthMillimeters));

        List<OutlinePoint> points = shape switch
        {
            GemstoneShape.Round => RoundOutline(lengthMillimeters, widthMillimeters),
            GemstoneShape.Oval => Superellipse(lengthMillimeters, widthMillimeters, 2d),
            GemstoneShape.Princess => ClippedRectangle(lengthMillimeters, widthMillimeters, 0.06d, squarePreferred: true),
            GemstoneShape.Emerald => ClippedRectangle(lengthMillimeters, widthMillimeters, 0.16d, squarePreferred: false),
            GemstoneShape.Asscher => ClippedRectangle(lengthMillimeters, widthMillimeters, 0.22d, squarePreferred: true),
            GemstoneShape.Radiant => ClippedRectangle(lengthMillimeters, widthMillimeters, 0.26d, squarePreferred: false),
            GemstoneShape.Baguette => ClippedRectangle(lengthMillimeters, widthMillimeters, 0d, squarePreferred: false),
            GemstoneShape.Marquise => Marquise(lengthMillimeters, widthMillimeters),
            GemstoneShape.Pear => Pear(lengthMillimeters, widthMillimeters),
            GemstoneShape.Cushion => Superellipse(lengthMillimeters, widthMillimeters, 4d),
            GemstoneShape.Heart => Heart(lengthMillimeters, widthMillimeters),
            GemstoneShape.Trillion => RoundedRegularPolygon(lengthMillimeters, widthMillimeters, 3, cornerRadiusFraction: 0.16d, flatTop: false),
            GemstoneShape.Hexagonal => RoundedRegularPolygon(lengthMillimeters, widthMillimeters, 6, cornerRadiusFraction: 0.10d, flatTop: false),
            GemstoneShape.Octagonal => RoundedRegularPolygon(lengthMillimeters, widthMillimeters, 8, cornerRadiusFraction: 0.08d, flatTop: true),
            GemstoneShape.Custom => ValidateCustom(customOutline ?? throw new DomainValidationException(
                "A custom outline is required for the Custom shape.", nameof(customOutline))).ToList(),
            _ => throw new DomainValidationException("The gemstone shape is unsupported.", nameof(shape))
        };

        return EnsureCounterClockwise(points);
    }

    /// <summary>Validates a caller-provided outline; returns a cleaned CCW copy.</summary>
    public static IReadOnlyList<OutlinePoint> ValidateCustom(IReadOnlyList<OutlinePoint> points)
    {
        if (points is null || points.Count < 3)
            throw new DomainValidationException("A custom gemstone outline requires at least three points.", nameof(points));
        if (points.Count > 256)
            throw new DomainValidationException("A custom gemstone outline may not exceed 256 points.", nameof(points));
        foreach (var point in points)
            if (!Guard.IsFiniteValue(point.X) || !Guard.IsFiniteValue(point.Y) || Math.Abs(point.X) > 200d || Math.Abs(point.Y) > 200d)
                throw new DomainValidationException("A custom outline point is outside the supported bounds.", nameof(points));

        if (Math.Abs(SignedArea(points)) < 1e-6d)
            throw new DomainValidationException("A custom gemstone outline encloses no area.", nameof(points));
        if (HasSelfIntersection(points))
            throw new DomainValidationException("A custom gemstone outline self-intersects.", nameof(points));

        // Drop consecutive duplicates, then re-check.
        var cleaned = new List<OutlinePoint>(points.Count);
        foreach (var point in points)
            if (cleaned.Count == 0 || Math.Abs(cleaned[cleaned.Count - 1].X - point.X) > 1e-9d || Math.Abs(cleaned[cleaned.Count - 1].Y - point.Y) > 1e-9d)
                cleaned.Add(point);
        if (cleaned.Count >= 2
            && Math.Abs(cleaned[0].X - cleaned[cleaned.Count - 1].X) <= 1e-9d
            && Math.Abs(cleaned[0].Y - cleaned[cleaned.Count - 1].Y) <= 1e-9d)
            cleaned.RemoveAt(cleaned.Count - 1);
        if (cleaned.Count < 3)
            throw new DomainValidationException("A custom gemstone outline degenerates after removing duplicate points.", nameof(points));

        return EnsureCounterClockwise(cleaned);
    }

    /// <summary>Normalises a custom outline to the requested extents, centred on the origin.</summary>
    public static IReadOnlyList<OutlinePoint> NormaliseCustom(IReadOnlyList<OutlinePoint> points, double lengthMillimeters, double widthMillimeters)
    {
        var cleaned = ValidateCustom(points);
        var minX = cleaned.Min(p => p.X);
        var maxX = cleaned.Max(p => p.X);
        var minY = cleaned.Min(p => p.Y);
        var maxY = cleaned.Max(p => p.Y);
        var currentLength = maxY - minY; // length runs along Y for stone outlines
        var currentWidth = maxX - minX;
        if (currentLength <= 1e-9d || currentWidth <= 1e-9d)
            throw new DomainValidationException("A custom gemstone outline is degenerate.", nameof(points));

        var centreX = (minX + maxX) / 2d;
        var centreY = (minY + maxY) / 2d;
        return cleaned.Select(p => new OutlinePoint(
            (p.X - centreX) * (widthMillimeters / currentWidth),
            (p.Y - centreY) * (lengthMillimeters / currentLength))).ToList();
    }

    public static double ComputeAreaSquareMillimeters(IReadOnlyList<OutlinePoint> points) => Math.Abs(SignedArea(points));

    public static double ComputePerimeterMillimeters(IReadOnlyList<OutlinePoint> points)
    {
        var sum = 0d;
        for (var i = 0; i < points.Count; i++)
        {
            var j = (i + 1) % points.Count;
            sum += Math.Sqrt(Math.Pow(points[j].X - points[i].X, 2d) + Math.Pow(points[j].Y - points[i].Y, 2d));
        }
        return sum;
    }

    /// <summary>netstandard2.0-compatible clamp (Math.Clamp is unavailable there).</summary>
    private static double Clamp(double value, double min, double max) => value < min ? min : (value > max ? max : value);

    private static List<OutlinePoint> RoundOutline(double length, double width)
    {
        if (Math.Abs(length - width) > Math.Min(length, width) * 0.001d)
            throw new DomainValidationException("A round gemstone requires equal length and width within 0.1% tolerance.", nameof(length));
        const int samples = 64;
        var radius = (length + width) / 4d;
        var points = new List<OutlinePoint>(samples);
        for (var i = 0; i < samples; i++)
        {
            var angle = TwoPi * i / samples;
            points.Add(new OutlinePoint(radius * Math.Cos(angle), radius * Math.Sin(angle)));
        }
        return points;
    }

    private static List<OutlinePoint> Superellipse(double length, double width, double exponent)
    {
        const int samples = 72;
        var a = width / 2d;   // sample along X with semi-axis = width/2? No: X is stone width axis.
        var b = length / 2d;  // Y is stone length axis.
        var points = new List<OutlinePoint>(samples);
        for (var i = 0; i < samples; i++)
        {
            var angle = TwoPi * i / samples;
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            var x = a * Math.Sign(cos) * Math.Pow(Math.Abs(cos), 2d / exponent);
            var y = b * Math.Sign(sin) * Math.Pow(Math.Abs(sin), 2d / exponent);
            points.Add(new OutlinePoint(x, y));
        }
        return points;
    }

    private static List<OutlinePoint> ClippedRectangle(double length, double width, double cornerFraction, bool squarePreferred)
    {
        var effectiveLength = length;
        var effectiveWidth = width;
        if (squarePreferred)
            effectiveLength = effectiveWidth = Math.Min(length, width);

        var a = effectiveWidth / 2d;  // half-extent X
        var b = effectiveLength / 2d; // half-extent Y
        var clip = Math.Min(a, b) * Clamp(cornerFraction, 0d, 0.45d);
        if (clip < 1e-9d)
        {
            return EnsureCounterClockwise(new List<OutlinePoint>
            {
                new(-a, -b), new(a, -b), new(a, b), new(-a, b)
            });
        }
        return EnsureCounterClockwise(new List<OutlinePoint>
        {
            new(-a + clip, -b), new(a - clip, -b), new(a, -b + clip), new(a, b - clip),
            new(a - clip, b), new(-a + clip, b), new(-a, b - clip), new(-a, -b + clip)
        });
    }

    private static List<OutlinePoint> Marquise(double length, double width)
    {
        // Two circular arcs passing through the tips (0, ±length/2) and the widest points (±width/2, 0).
        var halfLength = length / 2d;
        var halfWidth = width / 2d;
        // Circle centre lies on the X axis at (0? no—on the long axis)… derive: centre (0, cy) with cy on the Y axis
        // since arcs bulge sideways. Points (halfWidth, 0), (-halfWidth, 0) and tip (0, halfLength) all on circle (0, cy).
        // halfWidth² + cy² = (halfLength - cy)²  →  halfWidth² = halfLength² - 2·halfLength·cy  →  cy = (halfLength² - halfWidth²) / (2·halfLength).
        var cy = (halfLength * halfLength - halfWidth * halfWidth) / (2d * halfLength);
        var radius = halfLength - cy;
        var points = new List<OutlinePoint>();
        const int samples = 40;
        // Right side arc: from tip (0, +halfLength) down to tip (0, -halfLength) passing through (halfWidth, 0).
        for (var i = 0; i <= samples; i++)
        {
            var t = (double)i / samples;
            var angleStart = Math.Atan2(halfLength - cy, 0d - 0d);      // angle of top tip seen from (0, cy) = π/2
            var angleEnd = Math.Atan2(0d - cy, halfWidth);              // angle of (halfWidth, 0)
            var angle = angleStart + t * (angleEnd - angleStart);
            points.Add(new OutlinePoint(cy * 0d + radius * Math.Cos(angle), cy + radius * Math.Sin(angle)));
        }
        for (var i = 1; i <= samples; i++)
        {
            var t = (double)i / samples;
            var angleStart = Math.Atan2(0d - cy, halfWidth);
            var angleEnd = -Math.PI / 2d; // angle of bottom tip = -π/2
            var angle = angleStart + t * (angleEnd - angleStart);
            points.Add(new OutlinePoint(radius * Math.Cos(angle), cy + radius * Math.Sin(angle)));
        }
        // Mirror for the left side (negative X), reversed so the loop swims CCW.
        var rightSide = new List<OutlinePoint>(points);
        var leftSide = rightSide.Select(p => new OutlinePoint(-p.X, p.Y)).Reverse().ToList();
        var result = new List<OutlinePoint>(points.Count * 2);
        result.AddRange(rightSide);
        result.AddRange(leftSide.Skip(1).Take(Math.Max(0, leftSide.Count - 2)));
        return EnsureCounterClockwise(result);
    }

    private static List<OutlinePoint> Pear(double length, double width)
    {
        // Teardrop silhouette: a broad arc on one half transitioning to a point on the other (tip toward -Y),
        // built from a top arc plus symmetric quadratic Bézier flanks meeting at the tip.
        var halfLength = length / 2d;
        var halfWidth = width / 2d;
        var points = new List<OutlinePoint>();
        const int arcSamples = 28;
        const int flankSamples = 28;
        var widestY = halfLength * 0.10d;
        var tip = new OutlinePoint(0d, -halfLength);
        // Top arc from (-halfWidth, widestY) over (0, +halfLength) to (+halfWidth, widestY).
        for (var i = 0; i <= arcSamples; i++)
        {
            var angle = Math.PI - Math.PI * i / arcSamples; // π → 0
            var x = halfWidth * Math.Cos(angle);
            var y = widestY + (halfLength - widestY) * Math.Sin(angle);
            points.Add(new OutlinePoint(x, y));
        }
        // Right flank: from (halfWidth, widestY) to the tip via a quadratic Bézier.
        var rightControl = new OutlinePoint(halfWidth * 1.02d, -halfLength * 0.45d);
        for (var i = 1; i <= flankSamples; i++)
        {
            var t = (double)i / flankSamples;
            var u = 1d - t;
            var start = new OutlinePoint(halfWidth, widestY);
            var x = u * u * start.X + 2d * u * t * rightControl.X + t * t * tip.X;
            var y = u * u * start.Y + 2d * u * t * rightControl.Y + t * t * tip.Y;
            points.Add(new OutlinePoint(x, y));
        }
        // Left flank: mirror of the right flank, from the tip back up to (-halfWidth, widestY).
        var leftControl = new OutlinePoint(-halfWidth * 1.02d, -halfLength * 0.45d);
        for (var i = 1; i <= flankSamples; i++)
        {
            var t = (double)i / flankSamples;
            var u = 1d - t;
            var end = new OutlinePoint(-halfWidth, widestY);
            var x = u * u * tip.X + 2d * u * t * leftControl.X + t * t * end.X;
            var y = u * u * tip.Y + 2d * u * t * leftControl.Y + t * t * end.Y;
            points.Add(new OutlinePoint(x, y));
        }
        return EnsureCounterClockwise(points);
    }

    private static List<OutlinePoint> Heart(double length, double width)
    {
        // Classic parametric heart curve, normalised to the requested extents.
        const int samples = 96;
        var raw = new List<(double X, double Y)>(samples);
        var maxAbsX = 0d;
        var minY = double.MaxValue;
        var maxY = double.MinValue;
        for (var i = 0; i < samples; i++)
        {
            var t = TwoPi * i / samples;
            var x = 16d * Math.Pow(Math.Sin(t), 3d);
            var y = 13d * Math.Cos(t) - 5d * Math.Cos(2d * t) - 2d * Math.Cos(3d * t) - Math.Cos(4d * t);
            raw.Add((x, y));
            maxAbsX = Math.Max(maxAbsX, Math.Abs(x));
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
        }
        var yMid = (minY + maxY) / 2d;
        var halfSpanY = (maxY - minY) / 2d;
        var points = new List<OutlinePoint>(samples);
        foreach (var (x, y) in raw)
            points.Add(new OutlinePoint(x / maxAbsX * (width / 2d), (y - yMid) / halfSpanY * (length / 2d)));
        return EnsureCounterClockwise(points);
    }

    private static List<OutlinePoint> RoundedRegularPolygon(double length, double width, int sides, double cornerRadiusFraction, bool flatTop)
    {
        // Regular n-gon vertices, elliptically stretched to the requested extents, corners rounded
        // by quadratic Bézier arcs with control at the original vertex. Returned points are CCW.
        var rotation = sides == 3
            ? -Math.PI / 2d
            : (flatTop ? Math.PI / sides : -Math.PI / 2d);
        var corners = new List<OutlinePoint>(sides);
        for (var i = 0; i < sides; i++)
        {
            var angle = rotation + TwoPi * i / sides;
            corners.Add(new OutlinePoint(Math.Cos(angle), Math.Sin(angle)));
        }
        // Normalise so the polygon spans exactly the requested bounding box.
        var maxX = corners.Max(c => Math.Abs(c.X));
        var maxY = corners.Max(c => Math.Abs(c.Y));
        corners = corners
            .Select(c => new OutlinePoint(c.X / maxX * (width / 2d), c.Y / maxY * (length / 2d)))
            .ToList();

        var cut = Clamp(cornerRadiusFraction, 0d, 0.45d);
        const int arcSteps = 4;
        if (cut < 1e-9d)
            return EnsureCounterClockwise(corners);

        var points = new List<OutlinePoint>(sides * (arcSteps + 2));
        for (var i = 0; i < sides; i++)
        {
            var vertex = corners[i];
            var previous = corners[(i - 1 + sides) % sides];
            var next = corners[(i + 1) % sides];

            var toPrevious = new OutlinePoint(previous.X - vertex.X, previous.Y - vertex.Y);
            var toNext = new OutlinePoint(next.X - vertex.X, next.Y - vertex.Y);
            var previousLength = Math.Sqrt(toPrevious.X * toPrevious.X + toPrevious.Y * toPrevious.Y);
            var nextLength = Math.Sqrt(toNext.X * toNext.X + toNext.Y * toNext.Y);
            if (previousLength < 1e-9d || nextLength < 1e-9d)
                continue;

            var start = new OutlinePoint(vertex.X + toPrevious.X / previousLength * (previousLength * cut),
                                         vertex.Y + toPrevious.Y / previousLength * (previousLength * cut));
            var end = new OutlinePoint(vertex.X + toNext.X / nextLength * (nextLength * cut),
                                       vertex.Y + toNext.Y / nextLength * (nextLength * cut));
            for (var s = 0; s <= arcSteps; s++)
            {
                var t = (double)s / arcSteps;
                var u = 1d - t;
                var x = u * u * start.X + 2d * u * t * vertex.X + t * t * end.X;
                var y = u * u * start.Y + 2d * u * t * vertex.Y + t * t * end.Y;
                points.Add(new OutlinePoint(x, y));
            }
        }
        return EnsureCounterClockwise(points);
    }

    private static double SignedArea(IReadOnlyList<OutlinePoint> points)
    {
        var sum = 0d;
        for (var i = 0; i < points.Count; i++)
        {
            var j = (i + 1) % points.Count;
            sum += points[i].X * points[j].Y - points[j].X * points[i].Y;
        }
        return sum / 2d;
    }

    private static List<OutlinePoint> EnsureCounterClockwise(List<OutlinePoint> points)
    {
        if (points.Count > 2 && SignedArea(points) < 0d)
            points.Reverse();
        return points;
    }

    private static bool HasSelfIntersection(IReadOnlyList<OutlinePoint> points)
    {
        var n = points.Count;
        for (var i = 0; i < n; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % n];
            for (var j = i + 1; j < n; j++)
            {
                var isAdjacent = (i == 0 && j == n - 1) || j == i + 1;
                if (isAdjacent) continue;
                var c = points[j];
                var d = points[(j + 1) % n];
                if (SegmentsProperlyIntersect(a, b, c, d)) return true;
            }
        }
        return false;
    }

    private static bool SegmentsProperlyIntersect(OutlinePoint a, OutlinePoint b, OutlinePoint c, OutlinePoint d)
    {
        var r = new OutlinePoint(b.X - a.X, b.Y - a.Y);
        var s = new OutlinePoint(d.X - c.X, d.Y - c.Y);
        var rxs = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(rxs) < 1e-12d) return false; // parallel/collinear — not a proper crossing
        var cma = new OutlinePoint(c.X - a.X, c.Y - a.Y);
        var t = (cma.X * s.Y - cma.Y * s.X) / rxs;
        var u = (cma.X * r.Y - cma.Y * r.X) / rxs;
        return t > 1e-10d && t < 1d - 1e-10d && u > 1e-10d && u < 1d - 1e-10d;
    }
}
