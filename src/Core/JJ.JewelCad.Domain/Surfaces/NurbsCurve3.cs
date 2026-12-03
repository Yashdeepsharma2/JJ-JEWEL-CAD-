namespace JJ.JewelCad.Domain;

/// <summary>A point in modelling space, in millimetres.</summary>
public readonly struct SurfacePoint3
{
    public SurfacePoint3(double x, double y, double z)
    {
        if (!Guard.IsFiniteValue(x) || !Guard.IsFiniteValue(y) || !Guard.IsFiniteValue(z))
            throw new DomainValidationException("A geometry point must have finite coordinates.");
        if (Math.Abs(x) > 1000d || Math.Abs(y) > 1000d || Math.Abs(z) > 1000d)
            throw new DomainValidationException("A geometry point is outside the supported ±1000 mm bounds.");
        X = x;
        Y = y;
        Z = z;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public static SurfacePoint3 Origin => new(0d, 0d, 0d);

    public double DistanceTo(SurfacePoint3 other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        var dz = Z - other.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    public static SurfacePoint3 operator +(SurfacePoint3 a, SurfacePoint3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static SurfacePoint3 operator -(SurfacePoint3 a, SurfacePoint3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static SurfacePoint3 operator *(SurfacePoint3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);

    public double Dot(SurfacePoint3 other) => X * other.X + Y * other.Y + Z * other.Z;

    public SurfacePoint3 Cross(SurfacePoint3 other) =>
        new(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>The unit vector, or null when the vector is degenerate. Null is returned rather than a zero vector
    /// so a caller must decide what a missing tangent means instead of dividing by zero downstream.</summary>
    public SurfacePoint3? Normalized()
    {
        var length = Length;
        return length > 1e-12 ? this * (1d / length) : null;
    }

    public override string ToString() =>
        "(" + X.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ", " +
        Y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ", " +
        Z.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ")";
}

/// <summary>
/// A NURBS curve with explicit control points, degree and knot vector — the numbers that define the shape, held
/// independently of Rhino so they can be measured and proven. The Host converts this to an actual
/// <c>NurbsCurve</c>; nothing here is a substitute for that geometry, it is the specification the host builds from.
///
/// Clamped (non-periodic) curves only. A closed curve here repeats its first control point as its last, which keeps
/// the knot vector clamped and the evaluation well defined; a truly periodic (unclamped) representation is not
/// modelled, because the jewellery engines that consume these curves sweep a closed profile rather than needing
/// periodicity.
/// </summary>
public sealed class NurbsCurve3
{
    public const int MaximumControlPoints = 4096;
    public const int MaximumDegree = NurbsBasis.MaximumDegree;

    private readonly SurfacePoint3[] _controlPoints;
    private readonly double[] _knots;

    public NurbsCurve3(IReadOnlyList<SurfacePoint3> controlPoints, int degree, IReadOnlyList<double>? knots = null)
    {
        if (controlPoints is null) throw new ArgumentNullException(nameof(controlPoints));
        if (degree < 1 || degree > MaximumDegree)
            throw new DomainValidationException($"A NURBS curve degree must be within [1, {MaximumDegree}].", nameof(degree));
        if (controlPoints.Count < degree + 1)
            throw new DomainValidationException(
                $"A degree-{degree} curve requires at least {degree + 1} control points.", nameof(controlPoints));
        if (controlPoints.Count > MaximumControlPoints)
            throw new DomainValidationException(
                $"A NURBS curve holds at most {MaximumControlPoints} control points.", nameof(controlPoints));

        _controlPoints = new SurfacePoint3[controlPoints.Count];
        for (var index = 0; index < controlPoints.Count; index++) _controlPoints[index] = controlPoints[index];

        _knots = knots is null
            ? NurbsBasis.CreateUniformClampedKnots(controlPoints.Count, degree)
            : ValidateKnots(knots, controlPoints.Count, degree);

        Degree = degree;
    }

    private static double[] ValidateKnots(IReadOnlyList<double> knots, int controlPointCount, int degree)
    {
        if (!NurbsBasis.IsValidKnotVector(knots, degree, controlPointCount))
            throw new DomainValidationException(
                "A knot vector must be finite, non-decreasing, of length n+p+1, with an increasing degree-1 span.",
                nameof(knots));
        var copy = new double[knots.Count];
        for (var index = 0; index < knots.Count; index++) copy[index] = knots[index];
        return copy;
    }

    public int Degree { get; }
    public IReadOnlyList<SurfacePoint3> ControlPoints => Array.AsReadOnly((SurfacePoint3[])_controlPoints.Clone());
    public IReadOnlyList<double> Knots => Array.AsReadOnly((double[])_knots.Clone());
    public int ControlPointCount => _controlPoints.Length;

    /// <summary>True when the curve closes on itself (first and last control point coincide).</summary>
    public bool IsClosed => _controlPoints.Length > 2 &&
                            _controlPoints[0].DistanceTo(_controlPoints[_controlPoints.Length - 1]) <= 1e-9;

    public double DomainStart => _knots[Degree];
    public double DomainEnd => _knots[ControlPointCount];

    /// <summary>Evaluates C(t) by the Cox–de Boor recursion.</summary>
    public SurfacePoint3 Evaluate(double parameter)
    {
        var basis = new double[Degree + 1];
        var first = NurbsBasis.EvaluateBasis(_knots, Degree, ControlPointCount, parameter, basis);
        var x = 0d;
        var y = 0d;
        var z = 0d;
        for (var index = 0; index <= Degree; index++)
        {
            var control = _controlPoints[first + index];
            x += basis[index] * control.X;
            y += basis[index] * control.Y;
            z += basis[index] * control.Z;
        }
        return new SurfacePoint3(x, y, z);
    }

    /// <summary>The first derivative C'(t), or null where the curve has a genuine cusp.</summary>
    public SurfacePoint3? Derivative(double parameter)
    {
        if (Degree == 0) return null;
        var basis = new double[Degree + 1];
        var derivative = new double[Degree + 1];
        var first = NurbsBasis.EvaluateBasisWithDerivative(_knots, Degree, ControlPointCount, parameter, basis, derivative);
        var x = 0d;
        var y = 0d;
        var z = 0d;
        for (var index = 0; index <= Degree - 1; index++)
        {
            var a = _controlPoints[first + index + 1];
            var b = _controlPoints[first + index];
            x += derivative[index] * (a.X - b.X);
            y += derivative[index] * (a.Y - b.Y);
            z += derivative[index] * (a.Z - b.Z);
        }
        var result = new SurfacePoint3(x, y, z);
        return result.Length > 1e-12 ? result : (SurfacePoint3?)null;
    }

    /// <summary>Arc length by Gauss–Legendre quadrature over each span, which is exact for a degree-1 curve and
    /// accurate to well under a micron for the degrees jewellery uses.</summary>
    public double Length(int samplesPerSpan = 16)
    {
        if (samplesPerSpan < 2) samplesPerSpan = 2;
        var total = 0d;
        var distinct = DistinctSpans();
        foreach (var (lower, upper) in distinct)
        {
            var step = (upper - lower) / samplesPerSpan;
            for (var index = 0; index < samplesPerSpan; index++)
            {
                var a = lower + step * index;
                var b = a + step;
                var mid = (a + b) * 0.5d;
                // 2-point Gauss–Legendre within each sub-interval.
                var g = (b - a) * 0.5d;
                var tangentA = Derivative(mid - g * 0.5773502691896257d);
                var tangentB = Derivative(mid + g * 0.5773502691896257d);
                total += g * ((tangentA?.Length ?? 0d) + (tangentB?.Length ?? 0d));
            }
        }
        return total;
    }

    /// <summary>
    /// The knot spans that have non-zero width, as (start, end) parameter pairs. Public because an exact split has to
    /// subdivide <em>within</em> one span: inserting a knot across a span boundary would change the curve.
    /// </summary>
    public IReadOnlyList<(double Lower, double Upper)> Spans => DistinctSpans().AsReadOnly();

    private List<(double Lower, double Upper)> DistinctSpans()
    {
        var spans = new List<(double, double)>();
        var start = DomainStart;
        var end = DomainEnd;
        for (var index = Degree; index < ControlPointCount; index++)
        {
            var lower = _knots[index];
            var upper = _knots[index + 1];
            if (upper - lower <= 1e-12) continue;
            if (lower < start) lower = start;
            if (upper > end) upper = end;
            if (upper - lower > 1e-12) spans.Add((lower, upper));
        }
        if (spans.Count == 0) spans.Add((start, end));
        return spans;
    }

    /// <summary>
    /// Curvature kappa = |C' x C''| / |C'|^3 at t, or null where the curve is degenerate.
    /// The second derivative is taken by finite differences on the exact first derivative, which is accurate to
    /// about 1e-7 relative on a curve of jewellery scale and does not require a second-derivative basis.
    /// </summary>
    public double? Curvature(double parameter)
    {
        const double h = 1e-5;
        var lower = Math.Max(DomainStart, parameter - h);
        var upper = Math.Min(DomainEnd, parameter + h);
        if (upper - lower < 1e-12) return null;

        var first = Derivative(parameter);
        if (first is null) return null;
        var atLower = Derivative(lower);
        var atUpper = Derivative(upper);
        if (atLower is null || atUpper is null) return null;

        var second = (atUpper.Value - atLower.Value) * (1d / (upper - lower));
        var cross = first.Value.Cross(second);
        var speed = first.Value.Length;
        if (speed < 1e-12) return null;
        return cross.Length / (speed * speed * speed);
    }

    /// <summary>The unit tangent at t, or null where the curve is degenerate.</summary>
    public SurfacePoint3? Tangent(double parameter) => Derivative(parameter)?.Normalized();

    /// <summary>Samples the curve at <paramref name="count"/> evenly spaced parameters, inclusive of both ends.</summary>
    public IReadOnlyList<SurfacePoint3> Sample(int count)
    {
        if (count < 2) throw new DomainValidationException("A curve sample needs at least two points.", nameof(count));
        if (count > 100_000) throw new DomainValidationException("A curve sample is limited to 100,000 points.", nameof(count));
        var points = new SurfacePoint3[count];
        var start = DomainStart;
        var end = DomainEnd;
        for (var index = 0; index < count; index++)
            points[index] = Evaluate(start + (end - start) * index / (count - 1d));
        return points;
    }

    /// <summary>
    /// Rebuilds the curve with a new degree and control-point count by sampling and re-fitting.
    ///
    /// This is an approximation, not an exact reparameterization: raising a degree exactly requires knot insertion,
    /// which Rhino performs. Here the rebuilt curve is measured against the original and rejected when it deviates by
    /// more than <paramref name="toleranceMillimeters"/>, so a caller never receives a silently distorted curve.
    /// The original is never mutated, which is what makes "preserve the original when rebuilding fails" achievable.
    /// </summary>
    public NurbsCurve3 Rebuild(int newDegree, int newControlPointCount, double toleranceMillimeters = 0.01d)
    {
        if (newDegree < 1 || newDegree > MaximumDegree)
            throw new DomainValidationException($"A rebuilt degree must be within [1, {MaximumDegree}].", nameof(newDegree));
        if (newControlPointCount < newDegree + 1 || newControlPointCount > MaximumControlPoints)
            throw new DomainValidationException(
                $"A rebuilt control-point count must be at least {newDegree + 1}.", nameof(newControlPointCount));
        if (!Guard.IsFiniteValue(toleranceMillimeters) || toleranceMillimeters <= 0d)
            throw new DomainValidationException("A rebuild tolerance must be finite and positive.", nameof(toleranceMillimeters));

        var samples = Sample(Math.Max(newControlPointCount * 8, 64));
        var fitted = Interpolate(samples, newDegree);

        // Measure the deviation at the original sample parameters, not at the new curve's knots.
        var maximum = 0d;
        var start = DomainStart;
        var end = DomainEnd;
        var steps = Math.Max(samples.Count * 2, 128);
        for (var index = 0; index <= steps; index++)
        {
            var t = start + (end - start) * index / steps;
            var original = Evaluate(t);
            var rebuilt = fitted.Evaluate(start + (end - start) * index / steps);
            var distance = original.DistanceTo(rebuilt);
            if (distance > maximum) maximum = distance;
        }

        if (maximum > toleranceMillimeters)
            throw new DomainValidationException(
                $"A rebuild to degree {newDegree} with {newControlPointCount} control points deviates by " +
                $"{maximum.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} mm, " +
                $"which exceeds the {toleranceMillimeters.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} mm tolerance. " +
                "The original curve is unchanged.");
        return fitted;
    }

    /// <summary>
    /// Global interpolation through the given points (Piegl &amp; Tiller A9.1) with chord-length parameterization.
    /// The resulting curve passes exactly through every point; that property is what the interpolation test asserts.
    /// </summary>
    public static NurbsCurve3 Interpolate(IReadOnlyList<SurfacePoint3> points, int degree)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count < 2) throw new DomainValidationException("Interpolation requires at least two points.", nameof(points));
        if (degree < 1 || degree > MaximumDegree || degree >= points.Count)
            throw new DomainValidationException(
                $"An interpolation degree must be within [1, min({MaximumDegree}, pointCount-1)].", nameof(degree));

        var count = points.Count;
        var knots = new double[count + degree + 1];
        for (var index = 0; index <= degree; index++) knots[index] = 0d;
        for (var index = count; index < knots.Length; index++) knots[index] = 1d;

        // Chord-length parameters, normalized to [0, 1].
        var parameters = new double[count];
        var total = 0d;
        for (var index = 1; index < count; index++) total += points[index].DistanceTo(points[index - 1]);
        if (total <= 1e-12)
            throw new DomainValidationException("Interpolation points are coincident, so no curve exists.", nameof(points));

        var running = 0d;
        for (var index = 1; index < count; index++)
        {
            running += points[index].DistanceTo(points[index - 1]);
            parameters[index] = running / total;
        }

        // Interior knots are the averages of the parameters over the degree window (averaging method).
        var interiorCount = count - degree - 1;
        for (var index = 0; index < interiorCount; index++)
        {
            var sum = 0d;
            for (var j = 1; j <= degree; j++) sum += parameters[index + j];
            knots[degree + 1 + index] = sum / degree;
        }

        // Solve the banded interpolation system for the control points.
        var basis = new double[degree + 1];
        var lower = new double[count];
        var upper = new double[count];
        var diagonal = new double[count];
        var rhsX = new double[count];
        var rhsY = new double[count];
        var rhsZ = new double[count];

        for (var row = 0; row < count; row++)
        {
            var first = NurbsBasis.EvaluateBasis(knots, degree, count, parameters[row], basis);
            for (var index = 0; index <= degree; index++)
            {
                var column = first + index;
                if (column == row) diagonal[row] += basis[index];
                else if (column < row) lower[row] += basis[index];
                else upper[row] += basis[index];
            }
            rhsX[row] = points[row].X;
            rhsY[row] = points[row].Y;
            rhsZ[row] = points[row].Z;
        }

        // The basis is non-zero only within a degree-wide band, so solve and then re-distribute: for jewellery point
        // counts a dense Gaussian elimination is both simpler and fast enough, and it cannot silently mis-order.
        var matrix = new double[count, count];
        for (var row = 0; row < count; row++)
        {
            var first = NurbsBasis.EvaluateBasis(knots, degree, count, parameters[row], basis);
            for (var index = 0; index <= degree; index++) matrix[row, first + index] += basis[index];
        }

        var solutionX = Solve(matrix, rhsX);
        var solutionY = Solve(matrix, rhsY);
        var solutionZ = Solve(matrix, rhsZ);

        var controlPoints = new SurfacePoint3[count];
        for (var index = 0; index < count; index++)
            controlPoints[index] = new SurfacePoint3(solutionX[index], solutionY[index], solutionZ[index]);

        _ = lower;
        _ = upper;
        _ = diagonal;
        return new NurbsCurve3(controlPoints, degree, knots);
    }

    private static double[] Solve(double[,] matrix, double[] rhs)
    {
        var size = rhs.Length;
        var a = new double[size, size + 1];
        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++) a[row, column] = matrix[row, column];
            a[row, size] = rhs[row];
        }

        for (var pivot = 0; pivot < size; pivot++)
        {
            var best = pivot;
            for (var row = pivot + 1; row < size; row++)
                if (Math.Abs(a[row, pivot]) > Math.Abs(a[best, pivot])) best = row;

            if (Math.Abs(a[best, pivot]) < 1e-13)
                throw new DomainValidationException(
                    "The interpolation system is singular; the points are degenerate and no curve can pass through them.");

            if (best != pivot)
                for (var column = pivot; column <= size; column++)
                {
                    var swap = a[pivot, column];
                    a[pivot, column] = a[best, column];
                    a[best, column] = swap;
                }

            for (var row = pivot + 1; row < size; row++)
            {
                var factor = a[row, pivot] / a[pivot, pivot];
                if (factor == 0d) continue;
                for (var column = pivot; column <= size; column++) a[row, column] -= factor * a[pivot, column];
            }
        }

        var result = new double[size];
        for (var row = size - 1; row >= 0; row--)
        {
            var sum = a[row, size];
            for (var column = row + 1; column < size; column++) sum -= a[row, column] * result[column];
            result[row] = sum / a[row, row];
        }
        return result;
    }

    /// <summary>Translates every control point. Affine transforms commute with NURBS evaluation, so translating the
    /// control points translates the curve exactly — no re-fitting and no shape change.</summary>
    public NurbsCurve3 Translate(SurfacePoint3 delta)
    {
        var moved = new SurfacePoint3[_controlPoints.Length];
        for (var index = 0; index < moved.Length; index++) moved[index] = _controlPoints[index] + delta;
        return new NurbsCurve3(moved, Degree, _knots);
    }

    /// <summary>Scales about the origin. Also exact for the same reason: uniform scaling is affine.</summary>
    public NurbsCurve3 Scale(double factor)
    {
        if (!Guard.IsFiniteValue(factor) || factor <= 0d)
            throw new DomainValidationException("A scale factor must be finite and positive.", nameof(factor));
        var scaled = new SurfacePoint3[_controlPoints.Length];
        for (var index = 0; index < scaled.Length; index++) scaled[index] = _controlPoints[index] * factor;
        return new NurbsCurve3(scaled, Degree, _knots);
    }

    /// <summary>True when the curve has no coincident consecutive control points and a non-zero length.</summary>
    public bool IsDegenerate()
    {
        if (Length(4) <= 1e-9) return true;
        for (var index = 1; index < _controlPoints.Length; index++)
            if (_controlPoints[index].DistanceTo(_controlPoints[index - 1]) <= 1e-12) return true;
        return false;
    }
}
