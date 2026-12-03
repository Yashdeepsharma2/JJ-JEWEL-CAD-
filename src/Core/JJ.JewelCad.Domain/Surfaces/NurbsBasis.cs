namespace JJ.JewelCad.Domain;

/// <summary>
/// Cox–de Boor basis functions and knot-vector arithmetic.
///
/// This is deliberately arithmetic only: no RhinoCommon type appears here, so the exact numbers that decide a
/// curve's shape can be checked in isolation, away from any host. The Rhino bridge then builds the same curve with
/// <c>NurbsCurve.Create(periodic, degree, points, knots)</c> and compares its evaluated points against these.
///
/// A knot vector of n control points and degree p holds n + p + 1 values. A clamped (open) curve repeats its end
/// knot p+1 times; a uniform curve does not. Getting that count wrong is the most common NURBS defect: the curve
/// still evaluates, but it no longer passes through its end control points, so a design that looked right in a
/// viewport is the wrong size. <see cref="IsValidKnotVector"/> and <see cref="IsClampedKnotVector"/> exist so that
/// mistake is rejected at construction rather than discovered by measuring a finished ring.
/// </summary>
public static class NurbsBasis
{
    /// <summary>A degree above this produces control-point influence that is numerically useless at jewellery scale.</summary>
    public const int MaximumDegree = 9;

    /// <summary>Knot values must increase and stay finite; a repeated interior knot lowers continuity by one.</summary>
    public static bool IsValidKnotVector(IReadOnlyList<double> knots, int degree, int controlPointCount)
    {
        if (knots is null || degree < 1 || degree > MaximumDegree) return false;
        if (controlPointCount < degree + 1) return false;
        if (knots.Count != controlPointCount + degree + 1) return false;

        var previous = double.NegativeInfinity;
        foreach (var knot in knots)
        {
            if (!Guard.IsFiniteValue(knot)) return false;
            if (knot < previous) return false;
            previous = knot;
        }

        // A knot vector whose span is empty cannot parameterize anything.
        return knots[knots.Count - 1] > knots[0];
    }

    /// <summary>True when the first p+1 and last p+1 knots repeat, so the curve interpolates its end control points.</summary>
    public static bool IsClampedKnotVector(IReadOnlyList<double> knots, int degree)
    {
        if (knots is null || degree < 1 || knots.Count < 2 * (degree + 1)) return false;
        var first = knots[0];
        var last = knots[knots.Count - 1];
        for (var index = 0; index <= degree; index++)
        {
            if (Math.Abs(knots[index] - first) > 1e-12) return false;
            if (Math.Abs(knots[knots.Count - 1 - index] - last) > 1e-12) return false;
        }
        return true;
    }

    /// <summary>
    /// A clamped knot vector spanning [0, 1] for n control points of degree p.
    /// Interior knots are evenly spaced, which gives the standard Bezier-like end behaviour.
    /// </summary>
    public static double[] CreateUniformClampedKnots(int controlPointCount, int degree)
    {
        if (controlPointCount < degree + 1)
            throw new DomainValidationException(
                $"A degree-{degree} curve requires at least {degree + 1} control points.", nameof(controlPointCount));

        var knotCount = controlPointCount + degree + 1;
        var knots = new double[knotCount];
        var interior = knotCount - 2 * (degree + 1);
        for (var index = 0; index < knotCount; index++)
        {
            if (index <= degree) knots[index] = 0d;
            else if (index >= knotCount - degree - 1) knots[index] = 1d;
            else knots[index] = (index - degree) / (double)(interior + 1);
        }
        return knots;
    }

    /// <summary>
    /// The non-zero basis values N_{i,p}(t) for the span containing t, written into <paramref name="basis"/>.
    /// Returns the index of the first non-zero basis function. This is the standard triangular scheme from
    /// Piegl &amp; Tiller, "The NURBS Book", algorithm A2.2, which avoids recomputing the whole basis per evaluation.
    /// </summary>
    public static int EvaluateBasis(IReadOnlyList<double> knots, int degree, int controlPointCount,
        double parameter, double[] basis)
    {
        if (basis is null || basis.Length < degree + 1)
            throw new DomainValidationException("A basis buffer must hold at least degree+1 values.", nameof(basis));

        var u = ClampParameter(knots, controlPointCount, degree, parameter);
        var span = FindSpan(knots, controlPointCount, degree, u);
        for (var index = 0; index <= degree; index++) basis[index] = 0d;
        basis[0] = 1d;

        var left = new double[degree + 1];
        var right = new double[degree + 1];
        for (var j = 1; j <= degree; j++)
        {
            left[j] = u - knots[span + 1 - j];
            right[j] = knots[span + j] - u;
            var saved = 0d;
            for (var r = 0; r < j; r++)
            {
                var denominator = right[r + 1] + left[j - r];
                // A zero-length span contributes nothing; skipping it is what keeps a repeated knot from dividing by zero.
                var temp = denominator > 1e-15 ? basis[r] / denominator : 0d;
                basis[r] = saved + right[r + 1] * temp;
                saved = left[j - r] * temp;
            }
            basis[j] = saved;
        }

        return span - degree;
    }

    /// <summary>Evaluates the basis and the first derivative factors (N_{i,p}' as a pair of lower-degree bases).</summary>
    public static int EvaluateBasisWithDerivative(IReadOnlyList<double> knots, int degree, int controlPointCount,
        double parameter, double[] basis, double[] derivative)
    {
        var first = EvaluateBasis(knots, degree, controlPointCount, parameter, basis);
        if (degree == 0)
        {
            if (derivative is not null && derivative.Length > 0) derivative[0] = 0d;
            return first;
        }

        var span = FindSpan(knots, controlPointCount, degree, ClampParameter(knots, controlPointCount, degree, parameter));
        for (var r = 0; r <= degree - 1; r++)
        {
            var length = knots[span + r + 1] - knots[span - degree + r + 1];
            // The derivative of a degree-p curve is a degree-(p-1) curve scaled by p / span length.
            derivative[r] = length > 1e-15 ? degree * basis[r] / length : 0d;
        }
        return first;
    }

    /// <summary>The knot span index k such that knots[k] &lt;= t &lt; knots[k+1].</summary>
    public static int FindSpan(IReadOnlyList<double> knots, int controlPointCount, int degree, double parameter)
    {
        if (parameter >= knots[controlPointCount]) return controlPointCount - 1;
        if (parameter <= knots[degree]) return degree;

        var low = degree;
        var high = controlPointCount;
        var middle = (low + high) / 2;
        while (parameter < knots[middle] || parameter >= knots[middle + 1])
        {
            if (parameter < knots[middle]) high = middle;
            else low = middle;
            middle = (low + high) / 2;
            if (middle <= degree) return degree;
            if (middle >= controlPointCount - 1) return controlPointCount - 1;
        }
        return middle;
    }

    /// <summary>Clamps a parameter into the evaluated domain, so a caller cannot silently extrapolate.</summary>
    public static double ClampParameter(IReadOnlyList<double> knots, int controlPointCount, int degree, double parameter)
    {
        if (!Guard.IsFiniteValue(parameter)) return knots[degree];
        var minimum = knots[degree];
        var maximum = knots[controlPointCount];
        if (parameter < minimum) return minimum;
        // The upper bound is exclusive in the span search, so step back by a hair rather than return an out-of-range knot.
        if (parameter >= maximum) return maximum - (maximum - minimum) * 1e-12;
        return parameter;
    }

    /// <summary>
    /// Continuity between two adjacent spans, in the G-sense used by this module: G0 where the curve is merely
    /// continuous, G1 where the first derivative direction agrees, G2 where curvature agrees too.
    ///
    /// A knot repeated k times reduces parametric continuity to C^(p-k). This reports the *achievable* level, which
    /// is a property of the knot vector rather than of the shape.
    /// </summary>
    public static int SpanContinuity(IReadOnlyList<double> knots, int spanIndex)
    {
        if (knots is null || spanIndex <= 0 || spanIndex >= knots.Count) return 0;
        var multiplicity = 1;
        for (var index = spanIndex - 1; index >= 0 && Math.Abs(knots[index] - knots[spanIndex]) <= 1e-12; index--)
            multiplicity++;
        return multiplicity;
    }
}
