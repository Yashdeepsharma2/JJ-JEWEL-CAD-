using System;
using System.Collections.Generic;
using System.Linq;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Phase 11 curve join, split, trim and offset tests.
///
/// These are AUTHORED AND NOT EXECUTED. There is no .NET SDK in the development sandbox, so nothing in this file has
/// run. Every claim here was first proved in the numerical harness .scratch/simset/t_curvesplit.py, which mirrors the
/// production blossoming algorithm exactly (de Boor blossom, de Casteljau subdivision, C⁰ chain assembly) and which
/// reports FAILURES 0 on a degree-3 curve with four spans at four split parameters.
///
/// The harness itself had to be corrected three times before it was right, and those corrections are the reason the
/// tests below are shaped the way they are:
///  1. A Bézier span's control points are NOT a window of the B-spline's control points. Slicing is correct only for a
///     C² curve with simple interior knots and is wrong the moment a knot has multiplicity. The production code
///     therefore blossoms, and <see cref="Split_OnAC1Curve_StillReproducesTheOriginal"/> covers the case slicing broke.
///  2. Two pieces written back as one smooth curve are a different curve. They must be written back as a C⁰ chain
///     whose interior knots have multiplicity equal to the degree, and the lengths then add up.
///  3. Trimming twice by parameter is wrong: the second parameter belongs to the original domain, not the piece's.
///     Trim is built from spans instead, and <see cref="Trim_TwiceAtParameters_MatchesASingleRange"/> pins that.
///
/// Expected numbers are analytic where possible, and where they are not, the tolerance is stated with its reason.
/// </summary>
public class CurveOperationsTests
{
    private static SurfacePoint3 P(double x, double y, double z) => new(x, y, z);

    /// <summary>A degree-3 curve with four spans, matching NurbsBasis.CreateUniformClampedKnots.</summary>
    private static NurbsCurve3 FourSpanCubic() => new(
        new[]
        {
            P(0, 0, 0), P(10, 20, 0), P(20, -20, 0), P(30, 20, 0),
            P(40, -20, 0), P(50, 20, 0), P(60, 0, 0)
        },
        degree: 3);

    // ------------------------------------------------------------------ split

    [Fact]
    public void Split_ReturnsTwoPiecesWhoseLengthsSumToTheOriginal()
    {
        var curve = FourSpanCubic();
        var total = curve.Length();

        foreach (var parameter in new[] { 0.5d, 1.5d, 2.4d, 3.75d })
        {
            var (left, right) = CurveOperations.Split(curve, parameter);

            // The two pieces together are the original, so their lengths add up. The tolerance is the length
            // integrator's own resolution (16 samples per span), not a geometric error.
            Assert.InRange(left.Length() + right.Length(), total - 5e-3, total + 5e-3);
        }
    }

    [Fact]
    public void Split_PiecesMeetExactly_AndAtTheRequestedParameter()
    {
        var curve = FourSpanCubic();
        foreach (var parameter in new[] { 0.5d, 1.5d, 2.4d, 3.75d })
        {
            var (left, right) = CurveOperations.Split(curve, parameter);

            var leftEnd = left.Evaluate(left.DomainEnd);
            var rightStart = right.Evaluate(right.DomainStart);
            Assert.True(leftEnd.DistanceTo(rightStart) < 1e-9,
                $"pieces do not meet at {parameter}: {leftEnd.DistanceTo(rightStart):E2} mm");

            // The join must be the curve's own point at that parameter, not merely two pieces agreeing with
            // each other. Two halves that both stop in the wrong place would pass a meeting check.
            Assert.True(leftEnd.DistanceTo(curve.Evaluate(parameter)) < 1e-9,
                $"the join is not on the curve at {parameter}");
        }
    }

    [Fact]
    public void Split_KeepsTheOriginalDomainEnds()
    {
        var curve = FourSpanCubic();
        var (left, right) = CurveOperations.Split(curve, 1.5);

        Assert.True(left.Evaluate(left.DomainStart).DistanceTo(curve.Evaluate(curve.DomainStart)) < 1e-9);
        Assert.True(right.Evaluate(right.DomainEnd).DistanceTo(curve.Evaluate(curve.DomainEnd)) < 1e-9);
    }

    [Fact]
    public void Split_OnAC1Curve_StillReproducesTheOriginal()
    {
        // This is the case control-point slicing gets wrong. Joining two curves produces a chain whose interior
        // knots have multiplicity equal to the degree; splitting that chain must still be exact.
        var a = new NurbsCurve3(new[] { P(0, 0, 0), P(5, 5, 0), P(10, 10, 0), P(15, 5, 0) }, degree: 3);
        var b = new NurbsCurve3(new[] { P(15, 5, 0), P(20, 0, 0), P(25, 5, 0), P(30, 10, 0) }, degree: 3);
        var joined = CurveOperations.Join(new[] { a, b });

        var total = joined.Length();
        var (left, right) = CurveOperations.Split(joined, 0.6);

        Assert.InRange(left.Length() + right.Length(), total - 5e-3, total + 5e-3);
        Assert.True(left.Evaluate(left.DomainEnd).DistanceTo(right.Evaluate(right.DomainStart)) < 1e-9);
    }

    [Fact]
    public void Split_RefusesAParameterAtOrOutsideTheDomain()
    {
        var curve = FourSpanCubic();
        Assert.Throws<DomainValidationException>(() => CurveOperations.Split(curve, curve.DomainStart));
        Assert.Throws<DomainValidationException>(() => CurveOperations.Split(curve, curve.DomainEnd));
        Assert.Throws<DomainValidationException>(() => CurveOperations.Split(curve, -1d));
        Assert.Throws<DomainValidationException>(() => CurveOperations.Split(curve, double.NaN));
    }

    // ------------------------------------------------------------------ join

    [Fact]
    public void Join_RefusesAGapLargerThanTheTolerance()
    {
        var a = new NurbsCurve3(new[] { P(0, 0, 0), P(10, 0, 0) }, degree: 1);
        var b = new NurbsCurve3(new[] { P(10.5, 0, 0), P(20, 0, 0) }, degree: 1);

        var refusal = Assert.Throws<DomainValidationException>(
            () => CurveOperations.Join(new[] { a, b }, toleranceMillimeters: 0.001));
        Assert.Contains("apart", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Join_AcceptsAGapInsideTheTolerance()
    {
        var a = new NurbsCurve3(new[] { P(0, 0, 0), P(10, 0, 0) }, degree: 1);
        var b = new NurbsCurve3(new[] { P(10.0005, 0, 0), P(20, 0, 0) }, degree: 1);

        var joined = CurveOperations.Join(new[] { a, b }, toleranceMillimeters: 0.001);
        Assert.Equal(1, joined.Degree);
    }

    [Fact]
    public void Join_RefusesMixedDegrees()
    {
        var a = new NurbsCurve3(new[] { P(0, 0, 0), P(10, 0, 0) }, degree: 1);
        var b = new NurbsCurve3(new[] { P(10, 0, 0), P(15, 5, 0), P(20, 0, 0) }, degree: 2);

        var refusal = Assert.Throws<DomainValidationException>(() => CurveOperations.Join(new[] { a, b }));
        Assert.Contains("same degree", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Join_DoesNotSmoothACorner()
    {
        // Two straight segments meeting at a right angle. A join that "improved" continuity would make the result
        // shorter than the two segments, so the length is the honest check.
        var a = new NurbsCurve3(new[] { P(0, 0, 0), P(10, 0, 0) }, degree: 1);
        var b = new NurbsCurve3(new[] { P(10, 0, 0), P(10, 10, 0) }, degree: 1);
        var joined = CurveOperations.Join(new[] { a, b });

        Assert.InRange(joined.Length(), 19.99, 20.01);
    }

    [Fact]
    public void SplitThenJoin_RestoresTheOriginalLength()
    {
        var curve = FourSpanCubic();
        var total = curve.Length();
        var (left, right) = CurveOperations.Split(curve, 1.7);
        var rejoined = CurveOperations.Join(new[] { left, right });

        Assert.InRange(rejoined.Length(), total - 5e-3, total + 5e-3);
    }

    // ------------------------------------------------------------------ trim

    [Fact]
    public void Trim_KeepsThePartInsideTheRange()
    {
        var curve = FourSpanCubic();
        var trimmed = CurveOperations.Trim(curve, 0.75, 3.0);

        Assert.True(trimmed.Evaluate(trimmed.DomainStart)
            .DistanceTo(curve.Evaluate(0.75)) < 1e-6);
        Assert.True(trimmed.Evaluate(trimmed.DomainEnd)
            .DistanceTo(curve.Evaluate(3.0)) < 1e-6);
        Assert.True(trimmed.Length() < curve.Length());
    }

    [Fact]
    public void Trim_TwiceAtParameters_MatchesASingleRange()
    {
        // Trimming by splitting twice is the mistake this test exists to catch: the second parameter belongs to the
        // original domain, so applying it to the already-trimmed piece would cut in the wrong place.
        var curve = FourSpanCubic();
        var direct = CurveOperations.Trim(curve, 0.8, 3.2);
        var viaFirst = CurveOperations.Split(curve, 3.2).Left;
        var second = CurveOperations.Trim(viaFirst, 0.8, 3.2);

        Assert.Equal(direct.Length(), second.Length(), 3);
    }

    [Fact]
    public void Trim_RefusesAReversedOrNonFiniteRange()
    {
        var curve = FourSpanCubic();
        Assert.Throws<DomainValidationException>(() => CurveOperations.Trim(curve, 2d, 1d));
        Assert.Throws<DomainValidationException>(() => CurveOperations.Trim(curve, double.NaN, 1d));
        Assert.Throws<DomainValidationException>(() => CurveOperations.Trim(curve, -1d, 1d));
        Assert.Throws<DomainValidationException>(() => CurveOperations.Trim(curve, 0d, 99d));
    }

    [Fact]
    public void TrimByLength_TrimsByLengthNotByParameter()
    {
        // A degree-1 curve with segments of 10, 15 and 15 mm. The parameter midpoint falls at 17.5 mm along, so a
        // trim to half the LENGTH must be 20 mm, not 17.5. This is the distinction the member names carry.
        var line = new NurbsCurve3(
            new[] { P(0, 0, 0), P(10, 0, 0), P(25, 0, 0), P(40, 0, 0) }, degree: 1);
        var total = line.Length();
        Assert.InRange(total, 39.9, 40.1);

        var half = CurveOperations.TrimByLength(line, 0d, total / 2d);
        Assert.InRange(half.Length(), total / 2d - 1e-3, total / 2d + 1e-3);

        // And the parameter trim at 0.5 must NOT be the same thing: it keeps 17.5 mm.
        var byParameter = CurveOperations.Trim(line, 0d, 0.5);
        Assert.InRange(byParameter.Length(), 17.4, 17.6);
    }

    [Fact]
    public void TrimByLength_RefusesALengthBeyondTheCurve()
    {
        var line = new NurbsCurve3(new[] { P(0, 0, 0), P(40, 0, 0) }, degree: 1);
        Assert.Throws<DomainValidationException>(() => CurveOperations.TrimByLength(line, 0d, 100d));
        Assert.Throws<DomainValidationException>(() => CurveOperations.TrimByLength(line, 10d, 5d));
    }

    // ------------------------------------------------------------------ offset

    [Fact]
    public void Offset_OfAStraightLineIsAParallelLineAtTheRequestedDistance()
    {
        var line = new NurbsCurve3(new[] { P(0, 0, 0), P(20, 0, 0) }, degree: 1);
        var offset = CurveOperations.Offset(line, 1.5d, P(0, 0, 1));

        // Every sample must be 1.5 mm from the source, and the length must be preserved.
        foreach (var point in offset.Sample(9))
        {
            var nearest = line.Sample(200)
                .Min(source => Math.Sqrt(Math.Pow(point.X - source.X, 2) + Math.Pow(point.Y - source.Y, 2)));
            Assert.InRange(nearest, 1.45, 1.55);
        }
        Assert.InRange(offset.Length(), 19.8, 20.2);
    }

    [Fact]
    public void Offset_RefusesWhenItWouldFoldThroughItself()
    {
        // An arc whose radius is 20 mm cannot be offset inward by 20 mm: the offset collapses to a point and then
        // folds. The refusal quotes the measured radius rather than assuming one.
        var arc = NurbsCurve3.Interpolate(
            Enumerable.Range(0, 9)
                .Select(index =>
                {
                    var angle = Math.PI / 2d * index / 8d;
                    return P(20d * Math.Cos(angle), 20d * Math.Sin(angle), 0);
                })
                .ToArray(),
            degree: 3);

        var refusal = Assert.Throws<DomainValidationException>(
            () => CurveOperations.Offset(arc, -20d, P(0, 0, 1)));
        Assert.Contains("curvature radius", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Offset_RefusesAZeroDistance()
    {
        var line = new NurbsCurve3(new[] { P(0, 0, 0), P(20, 0, 0) }, degree: 1);
        Assert.Throws<DomainValidationException>(() => CurveOperations.Offset(line, 0d, P(0, 0, 1)));
    }

    // ------------------------------------------------------------------ knots

    [Fact]
    public void Split_ProducesValidKnotVectors()
    {
        var curve = FourSpanCubic();
        foreach (var parameter in new[] { 0.5d, 1.5d, 2.4d, 3.75d })
        {
            var (left, right) = CurveOperations.Split(curve, parameter);
            AssertValidKnots(left);
            AssertValidKnots(right);
        }
    }

    private static void AssertValidKnots(NurbsCurve3 curve)
    {
        var knots = curve.Knots;
        Assert.Equal(curve.ControlPointCount + curve.Degree + 1, knots.Count);

        for (var index = 0; index < knots.Count - 1; index++)
            Assert.True(knots[index] <= knots[index + 1], "knots must be non-decreasing");

        // Clamped at both ends: the constructor accepts an unclamped vector, so this is asserted rather than assumed.
        for (var index = 0; index < curve.Degree; index++)
        {
            Assert.Equal(knots[0], knots[index], 12);
            Assert.Equal(knots[knots.Count - 1], knots[knots.Count - 1 - index], 12);
        }
    }
}
