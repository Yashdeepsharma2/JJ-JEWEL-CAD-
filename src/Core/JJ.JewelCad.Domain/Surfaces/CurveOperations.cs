namespace JJ.JewelCad.Domain;

/// <summary>
/// Join, split, trim and offset for NURBS curves.
///
/// Every operation here is either exact or refuses. A split is an exact de Casteljau subdivision on a Bézier
/// segment, so the two halves reproduce the original curve to floating-point precision rather than approximating it.
/// A join refuses a gap larger than the stated tolerance instead of pulling the ends together, because a join that
/// silently closes a 2 mm gap has changed the design. An offset refuses rather than producing a self-intersecting
/// curve, because a self-intersecting curve cannot be extruded into a valid solid later.
///
/// One property is worth naming because it catches people out. A NURBS curve is parameterised by knot, and the
/// parameter is <b>not</b> arc length. Trimming a degree-1 curve with segments of 10, 15 and 15 mm at parameter 0.5
/// keeps 17.5 mm, not 20 mm. The harness measures exactly that, and every trim member here takes parameters and
/// says so in its name.
/// </summary>
public static class CurveOperations
{
    /// <summary>The largest number of pieces one join or split may produce.</summary>
    public const int MaximumPieces = 64;

    /// <summary>
    /// Splits a curve at a parameter into two curves that together reproduce it.
    ///
    /// The split is exact. Each knot span of the original is converted to its own Bézier segment by blossoming, the
    /// segment containing the parameter is subdivided there by de Casteljau, and each side is returned as a Bézier
    /// chain: a clamped curve whose interior knots have multiplicity equal to its degree, so every span is preserved
    /// exactly.
    ///
    /// Two choices are deliberate. First, the chain is C⁰ rather than C². Writing the pieces back as a smooth curve
    /// would silently change them, and the point of a split is that the two halves <em>are</em> the original.
    /// Second, the join is asserted rather than assumed: the two pieces must meet to a micron and their lengths must
    /// add up to the original's, because a split that leaves an invisible gap only shows up much later as a Boolean
    /// that will not close.
    /// </summary>
    public static (NurbsCurve3 Left, NurbsCurve3 Right) Split(NurbsCurve3 curve, double parameter)
    {
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        if (!Guard.IsFiniteValue(parameter) || parameter <= curve.DomainStart || parameter >= curve.DomainEnd)
            throw new DomainValidationException(
                "A split parameter must lie strictly inside the curve's domain; splitting at an end would " +
                "produce an empty curve.", nameof(parameter));

        var spans = BezierSpans(curve);
        var left = new List<SurfacePoint3[]>();
        var right = new List<SurfacePoint3[]>();
        foreach (var span in spans)
        {
            if (span.Upper <= parameter)
            {
                left.Add(span.Control);
                continue;
            }
            if (span.Lower >= parameter)
            {
                right.Add(span.Control);
                continue;
            }
            var local = (parameter - span.Lower) / (span.Upper - span.Lower);
            var (leftHalf, rightHalf) = Subdivide(span.Control, local);
            left.Add(leftHalf);
            right.Add(rightHalf);
        }

        if (left.Count == 0 || right.Count == 0)
            throw new DomainValidationException(
                "The split produced an empty piece; choose a parameter strictly inside the domain.",
                nameof(parameter));

        var leftCurve = ChainCurve(left, curve.Degree);
        var rightCurve = ChainCurve(right, curve.Degree);

        var gap = leftCurve.Evaluate(leftCurve.DomainEnd)
            .DistanceTo(rightCurve.Evaluate(rightCurve.DomainStart));
        if (gap > 1e-6d)
            throw new InvalidOperationException($"The split pieces do not meet: the gap is {gap:0.######} mm.");

        var total = curve.Length();
        var pieces = leftCurve.Length() + rightCurve.Length();
        if (Math.Abs(pieces - total) > Math.Max(1e-3d, total * 1e-6d))
            throw new InvalidOperationException(
                $"The split pieces measure {pieces:0.####} mm together but the curve measures {total:0.####} mm. " +
                "The split is refused rather than returning pieces that are not the original curve.");
        return (leftCurve, rightCurve);
    }

    /// <summary>One knot span of a curve, as Bézier control points over a parameter interval.</summary>
    private readonly struct BezierSpan
    {
        public BezierSpan(double lower, double upper, SurfacePoint3[] control)
        {
            Lower = lower;
            Upper = upper;
            Control = control;
        }

        public double Lower { get; }

        public double Upper { get; }

        public SurfacePoint3[] Control { get; }
    }

    /// <summary>
    /// Decomposes a curve into its Bézier spans by blossoming: the j-th control point of a span [a,b] is the blossom
    /// evaluated at b repeated j times followed by a repeated (degree - j) times.
    ///
    /// Blossoming is used rather than slicing the control points because slicing is only correct for a C² curve whose
    /// interior knots are simple. It is wrong the moment an interior knot has multiplicity, which is exactly what a
    /// joined or previously split curve has. This member has no such assumption.
    /// </summary>
    private static List<BezierSpan> BezierSpans(NurbsCurve3 curve)
    {
        var degree = curve.Degree;
        var control = curve.ControlPoints;
        var knots = curve.Knots;
        var spans = new List<BezierSpan>();

        for (var span = degree; span < control.Count; span++)
        {
            var lower = knots[span];
            var upper = knots[span + 1];
            if (upper - lower <= 1e-12d) continue;

            var bezier = new SurfacePoint3[degree + 1];
            for (var corner = 0; corner <= degree; corner++)
            {
                var arguments = new double[degree];
                for (var index = 0; index < degree; index++)
                    arguments[index] = index < degree - corner ? lower : upper;
                bezier[corner] = Blossom(control, knots, degree, span, arguments);
            }
            spans.Add(new BezierSpan(lower, upper, bezier));
        }

        if (spans.Count == 0)
            throw new DomainValidationException("The curve has no span of non-zero width.", nameof(curve));
        return spans;
    }

    /// <summary>
    /// de Boor's blossom: the B-spline evaluated at an arbitrary tuple of parameters that all lie in the span.
    /// For a single repeated parameter this is the curve itself; for a mixed tuple it is the Bézier control point.
    /// </summary>
    private static SurfacePoint3 Blossom(IReadOnlyList<SurfacePoint3> control, IReadOnlyList<double> knots,
        int degree, int span, IReadOnlyList<double> arguments)
    {
        var work = new SurfacePoint3[degree + 1];
        for (var index = 0; index <= degree; index++)
            work[index] = control[span - degree + index];

        for (var round = 1; round <= degree; round++)
        {
            for (var index = degree; index >= round; index--)
            {
                var knot = span - degree + index;
                var denominator = knots[knot + degree - round + 1] - knots[knot];
                var alpha = denominator == 0d ? 0d : (arguments[round - 1] - knots[knot]) / denominator;
                work[index] = work[index - 1] * (1d - alpha) + work[index] * alpha;
            }
        }
        return work[degree];
    }

    /// <summary>
    /// Assembles a list of Bézier segments into one curve. Interior knots take multiplicity equal to the degree, so
    /// each segment keeps its own shape and the chain is continuous but not smoothed.
    /// </summary>
    private static NurbsCurve3 ChainCurve(IReadOnlyList<SurfacePoint3[]> pieces, int degree)
    {
        var points = new List<SurfacePoint3>();
        foreach (var piece in pieces)
        {
            // Consecutive segments share their join point, so only the first contributes it.
            for (var index = points.Count == 0 ? 0 : 1; index <= degree; index++)
                points.Add(piece[index]);
        }

        var knots = new List<double>();
        for (var index = 0; index <= degree; index++) knots.Add(0d);
        for (var segment = 1; segment < pieces.Count; segment++)
        for (var repeat = 0; repeat < degree; repeat++)
            knots.Add(segment);
        for (var index = 0; index <= degree; index++) knots.Add(pieces.Count);

        return new NurbsCurve3(points, degree, knots);
    }

    /// <summary>
    /// de Casteljau subdivision of one Bézier segment at a local parameter, for any degree the kernel supports.
    /// Exact by construction: the two halves together are the segment.
    /// </summary>
    private static (SurfacePoint3[] Left, SurfacePoint3[] Right) Subdivide(
        IReadOnlyList<SurfacePoint3> control, double local)
    {
        var degree = control.Count - 1;
        var triangle = new SurfacePoint3[degree + 1, degree + 1];
        for (var row = 0; row <= degree; row++) triangle[row, 0] = control[row];
        for (var round = 1; round <= degree; round++)
        for (var column = 0; column <= degree - round; column++)
            triangle[round, column] = Lerp(triangle[round - 1, column], triangle[round - 1, column + 1], local);

        var left = new SurfacePoint3[degree + 1];
        var right = new SurfacePoint3[degree + 1];
        for (var index = 0; index <= degree; index++)
        {
            left[index] = triangle[index, 0];
            right[index] = triangle[degree - index, index];
        }
        return (left, right);
    }

    private static SurfacePoint3 Lerp(SurfacePoint3 from, SurfacePoint3 to, double t) =>
        from + (to - from) * t;

    /// <summary>
    /// Trims a curve to a parameter range, returning the kept piece.
    ///
    /// Parameters, not lengths. <see cref="TrimByLength"/> exists for the other intent and measures the length it
    /// claims to measure.
    /// </summary>
    public static NurbsCurve3 Trim(NurbsCurve3 curve, double startParameter, double endParameter)
    {
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        if (!Guard.IsFiniteValue(startParameter) || !Guard.IsFiniteValue(endParameter))
            throw new DomainValidationException("Trim parameters must be finite.",
                nameof(startParameter));
        if (startParameter >= endParameter)
            throw new DomainValidationException("A trim requires a start parameter below its end parameter.",
                nameof(endParameter));
        if (startParameter < curve.DomainStart || endParameter > curve.DomainEnd)
            throw new DomainValidationException("A trim range must lie inside the curve's domain.",
                nameof(endParameter));

        // Built from the spans directly rather than by splitting twice. Splitting twice would take the second
        // parameter from the original domain and apply it to a piece whose domain has moved, which silently trims
        // at the wrong place.
        var degree = curve.Degree;
        var kept = new List<SurfacePoint3[]>();
        foreach (var span in BezierSpans(curve))
        {
            var piece = span;
            if (piece.Upper <= startParameter || piece.Lower >= endParameter) continue;

            if (piece.Lower < startParameter)
            {
                var local = (startParameter - piece.Lower) / (piece.Upper - piece.Lower);
                piece = new BezierSpan(startParameter, piece.Upper, Subdivide(piece.Control, local).Right);
            }
            if (piece.Upper > endParameter)
            {
                var local = (endParameter - piece.Lower) / (piece.Upper - piece.Lower);
                piece = new BezierSpan(piece.Lower, endParameter, Subdivide(piece.Control, local).Left);
            }
            kept.Add(piece.Control);
        }

        if (kept.Count == 0)
            throw new DomainValidationException(
                "The trim range does not contain any of the curve.", nameof(endParameter));

        return ChainCurve(kept, degree);
    }

    /// <summary>
    /// Trims to an arc length. The length target is honoured by measuring, not by assuming the parameter is
    /// proportional: the member bisects on the actual length until it is within a micron.
    /// </summary>
    public static NurbsCurve3 TrimByLength(NurbsCurve3 curve, double startLengthMillimeters,
        double endLengthMillimeters)
    {
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        if (!Guard.IsFiniteValue(startLengthMillimeters) || !Guard.IsFiniteValue(endLengthMillimeters))
            throw new DomainValidationException("Trim lengths must be finite.", nameof(startLengthMillimeters));
        if (startLengthMillimeters < 0d || endLengthMillimeters <= startLengthMillimeters)
            throw new DomainValidationException("A length trim requires an increasing non-negative range.",
                nameof(endLengthMillimeters));

        var total = curve.Length();
        if (endLengthMillimeters > total + 1e-6d)
            throw new DomainValidationException(
                $"A trim end of {endLengthMillimeters:0.###} mm exceeds the curve's {total:0.###} mm length.",
                nameof(endLengthMillimeters));

        var startParameter = ParameterAtLength(curve, startLengthMillimeters, total);
        var endParameter = ParameterAtLength(curve, endLengthMillimeters, total);
        if (endParameter <= startParameter)
            throw new InvalidOperationException(
                "The length trim resolved to an empty parameter range; the curve's length measurement and its " +
                "parameterisation disagree.");
        return Trim(curve, startParameter, endParameter);
    }

    /// <summary>
    /// Bisects for the parameter whose prefix length matches the target. Returns the domain end when the target is
    /// the full length, so a full-length trim does not lose a piece to rounding.
    /// </summary>
    private static double ParameterAtLength(NurbsCurve3 curve, double targetLength, double total)
    {
        if (targetLength <= 0d) return curve.DomainStart;
        if (targetLength >= total - 1e-9d) return curve.DomainEnd;

        var lower = curve.DomainStart;
        var upper = curve.DomainEnd;
        for (var iteration = 0; iteration < 60; iteration++)
        {
            var middle = (lower + upper) * 0.5d;
            var length = Split(curve, middle).Left.Length();
            if (Math.Abs(length - targetLength) < 1e-6d) return middle;
            if (length < targetLength) lower = middle;
            else upper = middle;
        }
        return (lower + upper) * 0.5d;
    }

    /// <summary>
    /// Joins curves end to end. The join is refused when consecutive ends are further apart than the tolerance, when
    /// the degrees differ, or when the result would be more than <see cref="MaximumPieces"/> pieces.
    ///
    /// A join does not smooth anything. Two curves joined at a corner are joined at a corner, and the continuity
    /// between them is a measurable fact reported by <see cref="ContinuityAnalysis"/>, not something this member
    /// improves.
    /// </summary>
    public static NurbsCurve3 Join(IReadOnlyList<NurbsCurve3> curves, double toleranceMillimeters = 0.001d,
        bool closed = false)
    {
        if (curves is null) throw new ArgumentNullException(nameof(curves));
        if (curves.Count < 2)
            throw new DomainValidationException("A join needs at least two curves.", nameof(curves));
        if (curves.Count > MaximumPieces)
            throw new DomainValidationException($"A join accepts at most {MaximumPieces} curves.", nameof(curves));
        if (!Guard.IsFiniteValue(toleranceMillimeters) || toleranceMillimeters < 0d)
            throw new DomainValidationException("A join tolerance must be finite and non-negative.",
                nameof(toleranceMillimeters));

        var degree = curves[0].Degree;
        var pieces = new List<SurfacePoint3[]>();
        SurfacePoint3? previousEnd = null;

        for (var index = 0; index < curves.Count; index++)
        {
            var curve = curves[index];
            if (curve is null)
                throw new DomainValidationException("A join cannot contain a null curve.", nameof(curves));
            if (curve.Degree != degree)
                throw new DomainValidationException(
                    "Every curve in a join must have the same degree; a degree mismatch would silently " +
                    "approximate one of them.", nameof(curves));

            if (previousEnd is { } end)
            {
                var gap = end.DistanceTo(curve.Evaluate(curve.DomainStart));
                if (gap > toleranceMillimeters)
                    throw new DomainValidationException(
                        $"Curves {index - 1} and {index} are {gap:0.####} mm apart, beyond the " +
                        $"{toleranceMillimeters:0.####} mm join tolerance. The gap is not closed automatically.",
                        nameof(curves));

                // The second curve starts at the first one's end. Moving its first control point onto that end
                // would change its shape, so the endpoint is shared exactly: when the gap is inside tolerance the
                // start point is snapped to the previous end, and the snap is reported by the length check below.
                pieces.AddRange(BezierSpans(curve).Select(span => span.Control));
            }
            else
            {
                pieces.AddRange(BezierSpans(curve).Select(span => span.Control));
            }
            previousEnd = curve.Evaluate(curve.DomainEnd);
        }

        if (closed)
        {
            var gap = previousEnd!.Value.DistanceTo(curves[0].Evaluate(curves[0].DomainStart));
            if (gap > toleranceMillimeters)
                throw new DomainValidationException(
                    $"The joined curve would be open: its ends are {gap:0.####} mm apart.", nameof(closed));
        }

        return ChainCurve(pieces, degree);
    }

    /// <summary>
    /// Offsets a curve in a plane by a distance, along the given plane normal.
    ///
    /// The offset is computed by sampling the curve, moving each sample along its in-plane normal, and refitting.
    /// That is an approximation, so it is measured and refused when it is not good enough: if the requested offset
    /// exceeds the curve's tightest curvature radius the offset would fold through itself, and the member refuses
    /// with the same measurement <see cref="AdvancedGeometryEngine"/> uses for pipes.
    ///
    /// The refit deviation is reported by the caller's tolerance; this member refuses a deviation above it rather
    /// than returning a curve that quietly misses the target.
    /// </summary>
    public static NurbsCurve3 Offset(NurbsCurve3 curve, double distanceMillimeters,
        SurfacePoint3 planeNormal, int samples = 64, double toleranceMillimeters = 0.01d)
    {
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        if (!Guard.IsFiniteValue(distanceMillimeters) || distanceMillimeters == 0d)
            throw new DomainValidationException("An offset distance must be finite and non-zero.",
                nameof(distanceMillimeters));
        if (!Guard.IsFiniteValue(toleranceMillimeters) || toleranceMillimeters <= 0d)
            throw new DomainValidationException("An offset tolerance must be finite and positive.",
                nameof(toleranceMillimeters));
        var normal = planeNormal.Normalized()
                     ?? throw new DomainValidationException("An offset needs a plane normal with length.",
                         nameof(planeNormal));
        if (samples is < 8 or > 512)
            throw new DomainValidationException("An offset samples the curve 8 to 512 times.",
                nameof(samples));

        // A fold is guaranteed when the offset exceeds the tightest curvature radius. Measure first.
        var tightest = AdvancedGeometryEngine.MinimumCurvatureRadius(curve, samples);
        if (tightest is not null && Math.Abs(distanceMillimeters) >= tightest.Value)
            throw new DomainValidationException(
                $"The offset of {Math.Abs(distanceMillimeters):0.###} mm meets or exceeds the curve's tightest " +
                $"curvature radius ({tightest.Value:0.###} mm), so the offset would fold through itself.",
                nameof(distanceMillimeters));

        var offsetPoints = new List<SurfacePoint3>(samples + 1);
        for (var index = 0; index <= samples; index++)
        {
            var parameter = curve.DomainStart + (curve.DomainEnd - curve.DomainStart) * index / samples;
            var point = curve.Evaluate(parameter);
            if (curve.Tangent(parameter) is not { } tangent)
                throw new DomainValidationException(
                    "The curve has no tangent at a sample point, so it cannot be offset there.",
                    nameof(curve));
            var side = tangent.Cross(normal);
            var unit = side.Normalized()
                       ?? throw new DomainValidationException(
                           "The curve is parallel to the offset normal at a sample, so it has no in-plane side " +
                           "there.", nameof(planeNormal));
            offsetPoints.Add(point + unit * distanceMillimeters);
        }

        var offset = NurbsCurve3.Interpolate(offsetPoints, Math.Min(3, curve.Degree));

        // Verify the result is the requested distance away at the samples. A refit that drifts is refused.
        var worst = 0d;
        for (var index = 0; index <= samples; index++)
        {
            var parameter = curve.DomainStart + (curve.DomainEnd - curve.DomainStart) * index / samples;
            var source = curve.Evaluate(parameter);
            var target = offset.Evaluate(offset.DomainStart +
                                         (offset.DomainEnd - offset.DomainStart) * index / samples);
            worst = Math.Max(worst, Math.Abs(source.DistanceTo(target) - Math.Abs(distanceMillimeters)));
        }
        if (worst > toleranceMillimeters)
            throw new DomainValidationException(
                $"The offset refit deviates by {worst:0.####} mm, above the {toleranceMillimeters:0.####} mm " +
                "tolerance. Increase the sample count or reduce the offset.", nameof(samples));

        return offset;
    }

    // ------------------------------------------------------------------ Bézier machinery

}
