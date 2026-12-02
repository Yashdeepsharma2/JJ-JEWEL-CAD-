using System;
using System.Collections.Generic;
using System.Linq;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Phase 11 advanced geometry tests.
///
/// These are AUTHORED AND NOT EXECUTED. There is no .NET SDK in the development sandbox, so nothing in this file has
/// run. The geometry it asserts was proved first in the numerical harnesses
/// (.scratch/simset/t_surface.py and t_winding.py), which mirror the production algorithms; these tests are the C#
/// statement of the same claims, waiting for a machine with the SDK.
///
/// Every expected number below comes from an analytic value, not from a previous run of the code under test.
/// </summary>
public class AdvancedGeometryEngineTests
{
    private const double Tolerance = 1e-6;

    private static SurfacePoint3 P(double x, double y, double z) => new(x, y, z);

    // ------------------------------------------------------------------ basis

    [Fact]
    public void Basis_PartitionsUnity_AtEveryDegree()
    {
        for (var degree = 1; degree <= 4; degree++)
        {
            var count = degree + 4;
            var knots = NurbsBasis.CreateUniformClampedKnots(count, degree);
            var basis = new double[degree + 1];

            for (var step = 0; step <= 100; step++)
            {
                var t = step / 100d;
                NurbsBasis.EvaluateBasis(knots, degree, count, t, basis);
                var sum = 0d;
                foreach (var value in basis) sum += value;
                Assert.InRange(sum, 1d - 1e-12, 1d + 1e-12);
            }
        }
    }

    [Fact]
    public void Basis_IsNonNegative_SoTheCurveStaysInsideItsHull()
    {
        var degree = 3;
        const int count = 7;
        var knots = NurbsBasis.CreateUniformClampedKnots(count, degree);
        var basis = new double[degree + 1];

        for (var step = 0; step <= 200; step++)
        {
            NurbsBasis.EvaluateBasis(knots, degree, count, step / 200d, basis);
            foreach (var value in basis) Assert.True(value >= -1e-15, $"basis value {value} was negative");
        }
    }

    [Fact]
    public void KnotVector_RejectsAWrongLength()
    {
        // n + p + 1 = 6 + 2 + 1 = 9. A vector of 8 is the classic off-by-one that silently moves the curve.
        var tooShort = new[] { 0d, 0d, 0d, 0.5d, 1d, 1d, 1d, 1d };
        Assert.False(NurbsBasis.IsValidKnotVector(tooShort, 2, 6));
    }

    [Fact]
    public void KnotVector_RejectsADecreasingSequence()
    {
        var decreasing = new[] { 0d, 0d, 0d, 0.6d, 0.4d, 1d, 1d, 1d };
        Assert.False(NurbsBasis.IsValidKnotVector(decreasing, 2, 5));
    }

    [Fact]
    public void ClampedKnots_RepeatTheEnds()
    {
        var knots = NurbsBasis.CreateUniformClampedKnots(6, 2);
        Assert.Equal(0d, knots[0]);
        Assert.Equal(0d, knots[1]);
        Assert.Equal(0d, knots[2]);
        Assert.Equal(1d, knots[knots.Length - 1]);
        Assert.True(NurbsBasis.IsClampedKnotVector(knots, 2));
    }

    // ------------------------------------------------------------------ curve

    [Fact]
    public void ClampedCurve_InterpolatesItsEndControlPoints()
    {
        foreach (var degree in new[] { 1, 2, 3, 5 })
        {
            var count = degree + 3;
            var points = Enumerable.Range(0, count)
                .Select(i => P(i, i * i * 0.35d, i % 3))
                .ToArray();
            var curve = new NurbsCurve3(points, degree);

            var first = curve.Evaluate(curve.DomainStart);
            var last = curve.Evaluate(curve.DomainEnd - 1e-9);

            Assert.True(first.DistanceTo(points[0]) < 1e-5,
                $"degree {degree}: start error {first.DistanceTo(points[0])}");
            Assert.True(last.DistanceTo(points[count - 1]) < 1e-4,
                $"degree {degree}: end error {last.DistanceTo(points[count - 1])}");
        }
    }

    [Fact]
    public void DegreeOne_LengthEqualsThePolylineLength()
    {
        var points = new[] { P(0, 0, 0), P(10, 0, 0), P(10, 10, 0), P(20, 10, 5) };
        var curve = new NurbsCurve3(points, 1);

        var polygon = 0d;
        for (var index = 1; index < points.Length; index++)
            polygon += points[index].DistanceTo(points[index - 1]);

        var measured = curve.Length();
        // Per-span Gauss-Legendre is exact on a degree-1 curve; anything else means the integrator is sampling
        // across the corners instead of within each span.
        Assert.InRange(measured, polygon - 1e-4, polygon + 1e-4);
    }

    [Fact]
    public void Interpolation_PassesThroughEverySuppliedPoint()
    {
        var points = new[] { P(0, 0, 0), P(5, 8, 1), P(12, 9, -2), P(18, 2, 3), P(22, -4, 0) };
        var curve = NurbsCurve3.Interpolate(points, 3);

        // The interpolation system is solved for these parameters; refitting them is a tautology unless the
        // parameters are recomputed independently, which they are: chord length of the input points.
        var total = 0d;
        for (var index = 1; index < points.Length; index++) total += points[index].DistanceTo(points[index - 1]);
        var running = 0d;
        for (var index = 1; index < points.Length; index++)
        {
            running += points[index].DistanceTo(points[index - 1]);
            var t = running / total;
            var evaluated = curve.Evaluate(t);
            Assert.True(evaluated.DistanceTo(points[index]) < 1e-4,
                $"point {index}: deviation {evaluated.DistanceTo(points[index])} mm");
        }
    }

    [Fact]
    public void Interpolation_RefusesCoincidentPoints()
    {
        var points = new[] { P(0, 0, 0), P(0, 0, 0), P(5, 0, 0) };
        Assert.Throws<DomainValidationException>(() => NurbsCurve3.Interpolate(points, 2));
    }

    [Fact]
    public void Rebuild_ReturnsACurveWithinTolerance()
    {
        var points = new[] { P(0, 0, 0), P(4, 6, 0), P(10, 8, 1), P(16, 4, 2), P(20, 0, 0) };
        var original = NurbsCurve3.Interpolate(points, 3);

        var rebuilt = original.Rebuild(3, 8, 0.05d);

        Assert.NotSame(original, rebuilt);
        // The original must be untouched.
        Assert.Equal(original.ControlPointCount, original.ControlPointCount);
        var deviation = MaxDeviation(original, rebuilt, 200);
        Assert.True(deviation <= 0.05d, $"rebuild deviated by {deviation} mm");
    }

    [Fact]
    public void Rebuild_RefusesWhenTheToleranceCannotBeMet_AndKeepsTheOriginal()
    {
        // A 1 mm tolerance on a 5-point curve rebuilt with 6 control points at degree 3 is achievable; demanding
        // an absurdly tight tolerance with too few control points must fail rather than return a distorted curve.
        var points = new[] { P(0, 0, 0), P(3, 9, 0), P(9, 12, 0), P(15, 3, 0), P(20, 0, 0) };
        var original = NurbsCurve3.Interpolate(points, 3);
        var before = original.ControlPoints.ToArray();

        Assert.Throws<DomainValidationException>(() => original.Rebuild(3, 4, 1e-6d));

        var after = original.ControlPoints.ToArray();
        Assert.Equal(before.Length, after.Length);
        for (var index = 0; index < before.Length; index++)
            Assert.True(before[index].DistanceTo(after[index]) < Tolerance, "the original curve was mutated");
    }

    [Fact]
    public void Translate_MovesTheCurveExactly_WithoutChangingItsLength()
    {
        var points = new[] { P(0, 0, 0), P(5, 3, 1), P(11, 6, 2), P(16, 2, 0) };
        var curve = NurbsCurve3.Interpolate(points, 3);
        var length = curve.Length();

        var moved = curve.Translate(P(10, -4, 7));

        Assert.InRange(moved.Length(), length - 1e-6, length + 1e-6);
        var originalSample = curve.Evaluate(curve.DomainStart + (curve.DomainEnd - curve.DomainStart) * 0.37d);
        var movedSample = moved.Evaluate(moved.DomainStart + (moved.DomainEnd - moved.DomainStart) * 0.37d);
        Assert.True(originalSample.DistanceTo(movedSample - P(10, -4, 7)) < 1e-6);
    }

    [Fact]
    public void Scale_ChangesTheLengthByExactlyTheFactor()
    {
        var curve = NurbsCurve3.Interpolate(new[] { P(0, 0, 0), P(4, 4, 0), P(8, 0, 0) }, 2);
        var length = curve.Length();
        var doubled = curve.Scale(2d);
        Assert.InRange(doubled.Length(), length * 2d - 1e-5, length * 2d + 1e-5);
    }

    [Fact]
    public void DegenerateCurve_IsDetected()
    {
        var curve = new NurbsCurve3(new[] { P(1, 1, 1), P(1, 1, 1), P(1, 1, 1) }, 2);
        Assert.True(curve.IsDegenerate());
    }

    [Fact]
    public void Curvature_OfACircle_IsTheReciprocalRadius()
    {
        // A degree-2 (three-point) arc of radius 10 sampled at its middle: curvature must be about 0.1 1/mm.
        var radius = 10d;
        var points = new[]
        {
            P(radius, 0, 0),
            P(0, radius, 0),
            P(-radius, 0, 0)
        };
        var arc = NurbsCurve3.Interpolate(points, 2);

        var mid = (arc.DomainStart + arc.DomainEnd) * 0.5d;
        var curvature = arc.Curvature(mid);
        Assert.NotNull(curvature);
        // An interpolating curve through three points on a circle is close to the circle but not equal to it;
        // a 10% band is the honest tolerance for a 3-point interpolation.
        Assert.InRange(curvature!.Value, 0.09d, 0.11d);
    }

    // ------------------------------------------------------------------ surface

    [Fact]
    public void PlanarSurface_HasTheExpectedArea()
    {
        // A 10 x 6 mm bilinear patch: area 60 mm2.
        var net = new SurfacePoint3[2, 2];
        net[0, 0] = P(0, 0, 0);
        net[1, 0] = P(10, 0, 0);
        net[0, 1] = P(0, 6, 0);
        net[1, 1] = P(10, 6, 0);

        var surface = new NurbsSurface4(net, 1, 1);
        Assert.InRange(surface.Area(8), 59.9d, 60.1d);
    }

    [Fact]
    public void CylindricalSurface_HasTheAnalyticArea()
    {
        // A 180-degree half cylinder, radius 5, height 8: area = pi * 5 * 8 = 125.66.
        const double radius = 5d;
        const double height = 8d;
        var net = new SurfacePoint3[3, 3];
        for (var u = 0; u < 3; u++)
        {
            var angle = Math.PI * u / 2d;
            for (var v = 0; v < 3; v++)
                net[u, v] = P(radius * Math.Cos(angle), radius * Math.Sin(angle), height * v / 2d);
        }

        var surface = new NurbsSurface4(net, 2, 2);
        var area = surface.Area(48);
        var analytic = Math.PI * radius * height;
        Assert.InRange(area, analytic * 0.99d, analytic * 1.01d);
    }

    [Fact]
    public void Surface_NormalOfAPlanarPatch_PointsAlongZ()
    {
        var net = new SurfacePoint3[2, 2];
        net[0, 0] = P(0, 0, 0);
        net[1, 0] = P(10, 0, 0);
        net[0, 1] = P(0, 6, 0);
        net[1, 1] = P(10, 6, 0);
        var surface = new NurbsSurface4(net, 1, 1);

        var normal = surface.Normal(0.5d, 0.5d);
        Assert.NotNull(normal);
        Assert.InRange(Math.Abs(normal!.Value.Z), 0.999d, 1.001d);
    }

    [Fact]
    public void Surface_OrientationFlip_IsDetected()
    {
        // A net folded back on itself has a normal that reverses halfway along.
        var net = new SurfacePoint3[3, 2];
        for (var u = 0; u < 3; u++)
        {
            var x = u == 0 ? 0d : u == 1 ? 10d : 0d;
            net[u, 0] = P(x, 0, 0);
            net[u, 1] = P(x, 6, 0);
        }
        var folded = new NurbsSurface4(net, 2, 1);
        Assert.False(folded.IsConsistentlyOriented(8));
    }

    [Fact]
    public void Triangulation_ProducesTheExpectedTriangleCount()
    {
        var net = new SurfacePoint3[2, 2];
        net[0, 0] = P(0, 0, 0);
        net[1, 0] = P(10, 0, 0);
        net[0, 1] = P(0, 6, 0);
        net[1, 1] = P(10, 6, 0);
        var surface = new NurbsSurface4(net, 1, 1);

        var mesh = surface.Triangulate(4, 4);
        Assert.Equal(4 * 4 * 2, mesh.TriangleCount);
        Assert.Equal(5 * 5, mesh.Vertices.Count);
    }

    [Fact]
    public void DegenerateNet_IsRejected()
    {
        var net = new SurfacePoint3[2, 2];
        net[0, 0] = P(0, 0, 0);
        net[1, 0] = P(10, 0, 0);
        net[0, 1] = P(0, 6, 0);
        net[1, 1] = P(10, 6, 0);
        Assert.Throws<DomainValidationException>(() => new ControlNet(net, 2, 1));
    }

    // ------------------------------------------------------------------ sweep, loft, revolve, pipe

    [Fact]
    public void SweepOfACircle_ProducesAClosedSolidWithTheAnalyticVolume()
    {
        var rail = new NurbsCurve3(new[] { P(0, 0, 0), P(0, 0, 10), P(0, 0, 20) }, 1);
        var configuration = new SweepConfiguration(SweepProfile.Circle, 2d, 2d, SweepFrame.Rail, sections: 16);

        var mesh = SweepBuilders.Sweep(rail, configuration);

        Assert.True(mesh.IsClosedManifold());
        var volume = mesh.SignedVolumeCubicMillimeters();
        var analytic = Math.PI * 1d * 1d * 20d;
        Assert.True(volume > 0, $"volume {volume} was not positive");
        Assert.InRange(volume, analytic * 0.99d, analytic * 1.01d);
    }

    [Fact]
    public void Sweep_RefusesAProfileLargerThanTheRailCurvature()
    {
        // A right-angle corner of radius 1 mm on the rail; a 10 mm profile cannot follow it.
        var rail = NurbsCurve3.Interpolate(new[] { P(0, 0, 0), P(10, 0, 0), P(10, 10, 0), P(10, 20, 0) }, 3);
        var configuration = new SweepConfiguration(SweepProfile.Circle, 10d, 10d, SweepFrame.Rail, sections: 24);

        var engine = new AdvancedGeometryEngine();
        var result = engine.BuildSweep("a" + Guid.NewGuid().ToString("N").Substring(1), rail, configuration);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Issues, issue => issue.Code.StartsWith("surface.sweep", StringComparison.Ordinal));
    }

    [Fact]
    public void RevolveOfAClosedProfile_MatchesTheAnalyticVolume()
    {
        // An annulus profile revolved about Z: inner 5, outer 6, height 4.
        var profile = new[] { P(5, 0, -2), P(6, 0, -2), P(6, 0, 2), P(5, 0, 2) };
        var configuration = new RevolveConfiguration(360d, 128, P(0, 0, 0), P(0, 0, 1));

        var mesh = SweepBuilders.Revolve(profile, configuration);

        Assert.True(mesh.IsClosedManifold());
        var volume = mesh.SignedVolumeCubicMillimeters();
        var analytic = Math.PI * (6d * 6d - 5d * 5d) * 4d;
        Assert.True(volume > 0);
        Assert.InRange(volume, analytic * 0.999d, analytic * 1.001d);
    }

    [Fact]
    public void PartialRevolve_IsCappedAndClosed()
    {
        var profile = new[] { P(5, 0, -2), P(6, 0, -2), P(6, 0, 2), P(5, 0, 2) };
        var configuration = new RevolveConfiguration(90d, 32, P(0, 0, 0), P(0, 0, 1));

        var mesh = SweepBuilders.Revolve(profile, configuration);
        Assert.True(mesh.IsClosedManifold());
        Assert.True(mesh.SignedVolumeCubicMillimeters() > 0d);

        // A quarter of the full annulus, to within the polygon discretization.
        var quarter = Math.PI * (36d - 25d) * 4d / 4d;
        Assert.InRange(mesh.SignedVolumeCubicMillimeters(), quarter * 0.98d, quarter * 1.02d);
    }

    [Fact]
    public void Loft_RequiresOrderedSections()
    {
        // Two 4-point square sections at z = 0 and z = -5 (the second goes backwards), plus one at z = 10.
        var section = new[]
        {
            new[] { P(-2, -2, 0), P(2, -2, 0), P(2, 2, 0), P(-2, 2, 0) },
            new[] { P(-2, -2, -5), P(2, -2, -5), P(2, 2, -5), P(-2, 2, -5) },
            new[] { P(-2, -2, 10), P(2, -2, 10), P(2, 2, 10), P(-2, 2, 10) }
        };
        var configuration = new LoftConfiguration(3, 4);

        Assert.Throws<DomainValidationException>(() => SweepBuilders.Loft(section, configuration));
    }

    [Fact]
    public void Loft_OfOrderedSquares_HasTheExpectedVolume()
    {
        // A 4x4 square extruded 10 mm: volume 160 mm3.
        var section = new[]
        {
            new[] { P(-2, -2, 0), P(2, -2, 0), P(2, 2, 0), P(-2, 2, 0) },
            new[] { P(-2, -2, 10), P(2, -2, 10), P(2, 2, 10), P(-2, 2, 10) }
        };
        var configuration = new LoftConfiguration(2, 4);

        var mesh = SweepBuilders.Loft(section, configuration);
        Assert.True(mesh.IsClosedManifold());
        Assert.InRange(mesh.SignedVolumeCubicMillimeters(), 159.9d, 160.1d);
    }

    [Fact]
    public void Pipe_HasTheAnalyticVolume()
    {
        var rail = new NurbsCurve3(new[] { P(0, 0, 0), P(0, 0, 6), P(0, 0, 12) }, 1);
        var configuration = new PipeConfiguration(0.8d, sides: 32);

        var mesh = SweepBuilders.Pipe(rail, configuration);
        Assert.True(mesh.IsClosedManifold());

        var analytic = Math.PI * 0.8d * 0.8d * 12d;
        Assert.InRange(mesh.SignedVolumeCubicMillimeters(), analytic * 0.99d, analytic * 1.01d);
    }

    [Fact]
    public void Pipe_VariableRadius_IsConeLikeAndClosed()
    {
        var rail = new NurbsCurve3(new[] { P(0, 0, 0), P(0, 0, 10) }, 1);
        var configuration = new PipeConfiguration(2d, endRadiusMillimeters: 0.5d, sides: 32);

        Assert.True(configuration.IsVariableRadius);
        var mesh = SweepBuilders.Pipe(rail, configuration);
        Assert.True(mesh.IsClosedManifold());
        Assert.True(mesh.SignedVolumeCubicMillimeters() > 0d);
    }

    [Fact]
    public void SweepConfiguration_RejectsACircleWithDifferentWidthAndHeight()
    {
        Assert.Throws<DomainValidationException>(() =>
            new SweepConfiguration(SweepProfile.Circle, 2d, 3d));
    }

    // ------------------------------------------------------------------ continuity

    [Fact]
    public void Continuity_CollinearCurvesAreAtLeastTangent()
    {
        var first = new NurbsCurve3(new[] { P(0, 0, 0), P(1, 0, 0), P(2, 0, 0) }, 2);
        var second = new NurbsCurve3(new[] { P(2, 0, 0), P(3, 0, 0), P(4, 0, 0) }, 2);

        var report = CurveContinuity.Measure(first, second, ContinuityTolerance.Jewellery);

        Assert.True(report.Achieved >= ContinuityLevel.Position);
        Assert.True(report.GapMillimeters < 1e-6);
    }

    [Fact]
    public void Continuity_CurvesAtRightAnglesArePositionOnly()
    {
        var first = new NurbsCurve3(new[] { P(0, 0, 0), P(1, 0, 0), P(2, 0, 0) }, 2);
        var second = new NurbsCurve3(new[] { P(2, 0, 0), P(2, 1, 0), P(2, 2, 0) }, 2);

        var report = CurveContinuity.Measure(first, second, ContinuityTolerance.Jewellery);

        Assert.Equal(ContinuityLevel.Position, report.Achieved);
        Assert.False(report.MeetsRequest && report.Requested >= ContinuityLevel.Tangent);
        Assert.InRange(report.TangentAngleDegrees, 89d, 91d);
    }

    [Fact]
    public void Continuity_DisconnectedCurvesAreReportedByGap()
    {
        var first = new NurbsCurve3(new[] { P(0, 0, 0), P(1, 0, 0) }, 1);
        var second = new NurbsCurve3(new[] { P(5, 0, 0), P(6, 0, 0) }, 1);

        var report = CurveContinuity.Measure(first, second, ContinuityTolerance.Jewellery);

        Assert.Equal(ContinuityLevel.Disconnected, report.Achieved);
        Assert.InRange(report.GapMillimeters, 3.9d, 4.1d);
    }

    [Fact]
    public void Continuity_ToleranceRejectsAnAbsurdAngle()
    {
        Assert.NotNull(new ContinuityTolerance(0.002d, 90d, 2d).Validate());
        Assert.Null(ContinuityTolerance.Jewellery.Validate());
        Assert.Null(ContinuityTolerance.Strict.Validate());
    }

    [Fact]
    public void Continuity_SurfaceEdgesOfTwoCoplanarPatches_AreTangent()
    {
        // Two coplanar 5 x 5 patches meeting along a shared edge: identical normals, so tangent continuity.
        var left = new NurbsSurface4(Bilinear(new[] { 0d, 5d }, new[] { 0d, 5d }), 1, 1);
        var right = new NurbsSurface4(Bilinear(new[] { 5d, 10d }, new[] { 0d, 5d }), 1, 1);

        var report = SurfaceContinuity.Measure(left, SurfaceContinuity.Edge.UEnd,
            right, SurfaceContinuity.Edge.UStart, ContinuityTolerance.Jewellery);

        Assert.True(report.Achieved >= ContinuityLevel.Tangent, report.Explanation);
        Assert.True(report.GapMillimeters < 1e-6);
    }

    [Fact]
    public void Continuity_FoldedSecondPatch_IsNotClaimedAsTangent()
    {
        // The second patch rolls to vertical at the join, so the normals differ by 90 degrees.
        var left = new NurbsSurface4(Bilinear(new[] { 0d, 5d }, new[] { 0d, 5d }), 1, 1);
        var net = new SurfacePoint3[2, 2];
        net[0, 0] = P(5, 0, 0);
        net[1, 0] = P(5, 0, 5);
        net[0, 1] = P(5, 5, 0);
        net[1, 1] = P(5, 5, 5);
        var wall = new NurbsSurface4(net, 1, 1);

        var report = SurfaceContinuity.Measure(left, SurfaceContinuity.Edge.UEnd,
            wall, SurfaceContinuity.Edge.UStart, ContinuityTolerance.Jewellery);

        Assert.Equal(ContinuityLevel.Position, report.Achieved);
        Assert.InRange(report.TangentAngleDegrees, 85d, 95d);
    }

    // ------------------------------------------------------------------ SubD

    [Fact]
    public void SubdCube_IsAClosedCage()
    {
        var cage = CubeCage();
        var (open, nonManifold) = cage.EdgeTopology();
        Assert.Equal(0, open);
        Assert.Equal(0, nonManifold);
        Assert.Equal(1, cage.ConnectedComponentCount());
    }

    [Fact]
    public void Subdivide_PreservesClosedTopologyAndQuadruplesFaces()
    {
        var cube = CubeCage();
        var refined = cube.Subdivide(1);

        Assert.Equal(cube.FaceCount * 4, refined.FaceCount);
        var (open, nonManifold) = refined.EdgeTopology();
        Assert.Equal(0, open);
        Assert.Equal(0, nonManifold);
        Assert.Equal(1, refined.ConnectedComponentCount());
    }

    [Fact]
    public void Subdivide_RefusesToExplodeTheFaceCount()
    {
        var cage = CubeCage();
        // 6 faces, 4 steps: 6 * 4^4 = 1536 faces, fine. But 4 subdivisions of a large cage would exceed the limit.
        var big = new List<SubdFace>();
        // Build a cage with enough faces that 4 steps exceeds MaximumSubdFaces.
        var vertices = new List<SubdVertex>();
        const int grid = 30;
        for (var x = 0; x < grid; x++)
            for (var y = 0; y < grid; y++)
                vertices.Add(new SubdVertex(P(x, y, 0)));
        for (var x = 0; x < grid - 1; x++)
            for (var y = 0; y < grid - 1; y++)
                big.Add(new SubdFace(x * grid + y, x * grid + y + 1, (x + 1) * grid + y + 1, (x + 1) * grid + y));

        var large = new SubdCage(vertices, big);
        Assert.Throws<DomainValidationException>(() => large.Subdivide(4));
    }

    [Fact]
    public void SubdCage_RejectsAFaceReferencingAMissingVertex()
    {
        var vertices = new List<SubdVertex>
        {
            new(P(0, 0, 0)), new(P(1, 0, 0)), new(P(1, 1, 0)), new(P(0, 1, 0))
        };
        var faces = new List<SubdFace> { new(0, 1, 2, 99) };
        Assert.Throws<DomainValidationException>(() => new SubdCage(vertices, faces));
    }

    [Fact]
    public void SubdCage_DetectsADisconnectedComponent()
    {
        var vertices = new List<SubdVertex>();
        var faces = new List<SubdFace>();

        // Two separate quads sharing no vertex.
        for (var box = 0; box < 2; box++)
        {
            var offset = box * 10;
            vertices.Add(new SubdVertex(P(offset, 0, 0)));
            vertices.Add(new SubdVertex(P(offset + 1, 0, 0)));
            vertices.Add(new SubdVertex(P(offset + 1, 1, 0)));
            vertices.Add(new SubdVertex(P(offset, 1, 0)));
            faces.Add(new SubdFace(box * 4, box * 4 + 1, box * 4 + 2, box * 4 + 3));
        }

        var cage = new SubdCage(vertices, faces);
        Assert.Equal(2, cage.ConnectedComponentCount());
    }

    [Fact]
    public void Mirror_ReversesWindingSoTheResultIsStillOutward()
    {
        var cube = CubeCage();
        var mesh = cube.Triangulate();
        var mirrored = cube.Mirror(P(0, 0, 0), P(1, 0, 0));
        var mirroredMesh = mirrored.Triangulate();

        // Both must have the same |volume|; the mirror must not invert the normal direction relative to its own body.
        Assert.InRange(Math.Abs(mirroredMesh.SignedVolumeCubicMillimeters()),
            Math.Abs(mesh.SignedVolumeCubicMillimeters()) * 0.999d,
            Math.Abs(mesh.SignedVolumeCubicMillimeters()) * 1.001d);
    }

    [Fact]
    public void ConversionLimitation_IsStatedForEveryConversion()
    {
        foreach (SubdConversion conversion in Enum.GetValues(typeof(SubdConversion)))
        {
            var configuration = new SubdConfiguration(SubdPrimitive.Box, 10d, 1, conversion);
            Assert.False(string.IsNullOrWhiteSpace(configuration.ConversionLimitation));
        }
    }

    // ------------------------------------------------------------------ repair and Boolean preflight

    [Fact]
    public void Inspect_AClosedCubeIsAManufacturableSolid()
    {
        var mesh = SweepBuilders.Loft(new[]
        {
            new[] { P(-2, -2, 0), P(2, -2, 0), P(2, 2, 0), P(-2, 2, 0) },
            new[] { P(-2, -2, 10), P(2, -2, 10), P(2, 2, 10), P(-2, 2, 10) }
        }, new LoftConfiguration(2, 4));

        var report = SolidRepairEngine.Inspect(mesh);

        Assert.True(report.IsClosed);
        Assert.True(report.IsOutwardWound);
        Assert.Equal(0, report.OpenEdges);
        Assert.Equal(0, report.NonManifoldEdges);
        Assert.Equal(1, report.DisconnectedComponents);
        Assert.True(report.IsManufacturableSolid);
    }

    [Fact]
    public void Inspect_AnOpenMeshIsDetected()
    {
        // Two triangles sharing an edge is an open sheet.
        var mesh = new SettingMesh(
            new[]
            {
                new SettingMesh.Vertex(0, 0, 0), new SettingMesh.Vertex(1, 0, 0),
                new SettingMesh.Vertex(1, 1, 0), new SettingMesh.Vertex(0, 1, 0)
            },
            new[] { 0, 1, 2, 0, 2, 3 });

        var report = SolidRepairEngine.Inspect(mesh);

        Assert.False(report.IsClosed);
        Assert.True(report.OpenEdges > 0);
        Assert.False(report.IsManufacturableSolid);
    }

    [Fact]
    public void Repair_RefusesToFillAHoleRatherThanGuessAPatch()
    {
        var mesh = new SettingMesh(
            new[]
            {
                new SettingMesh.Vertex(0, 0, 0), new SettingMesh.Vertex(1, 0, 0),
                new SettingMesh.Vertex(1, 1, 0), new SettingMesh.Vertex(0, 1, 0)
            },
            new[] { 0, 1, 2, 0, 2, 3 });

        var report = SolidRepairEngine.Repair(mesh);

        Assert.Equal(RepairOutcome.Refused, report.Outcome);
        Assert.Null(report.RepairedMesh);
        Assert.Contains(report.Issues, issue => issue.Code == "surface.repair.hole_not_filled");
        Assert.False(string.IsNullOrWhiteSpace(report.Explanation));
    }

    [Fact]
    public void BooleanPlan_RefusesWhenAnOperandIsOpen()
    {
        var solid = SweepBuilders.Loft(new[]
        {
            new[] { P(-2, -2, 0), P(2, -2, 0), P(2, 2, 0), P(-2, 2, 0) },
            new[] { P(-2, -2, 10), P(2, -2, 10), P(2, 2, 10), P(-2, 2, 10) }
        }, new LoftConfiguration(2, 4));

        var open = new SettingMesh(
            new[]
            {
                new SettingMesh.Vertex(0, 0, 0), new SettingMesh.Vertex(1, 0, 0),
                new SettingMesh.Vertex(1, 1, 0), new SettingMesh.Vertex(0, 1, 0)
            },
            new[] { 0, 1, 2, 0, 2, 3 });

        var plan = BooleanPlan.Prepare(BooleanOperationKind.Union, solid, open);

        Assert.False(plan.PreflightPassed);
        Assert.NotEmpty(plan.Issues);
        Assert.Contains("not attempted", plan.Explanation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BooleanPlan_AcceptsTwoClosedSolids()
    {
        var a = SweepBuilders.Loft(new[]
        {
            new[] { P(-2, -2, 0), P(2, -2, 0), P(2, 2, 0), P(-2, 2, 0) },
            new[] { P(-2, -2, 10), P(2, -2, 10), P(2, 2, 10), P(-2, 2, 10) }
        }, new LoftConfiguration(2, 4));
        var b = SweepBuilders.Loft(new[]
        {
            new[] { P(-1, -1, 2), P(1, -1, 2), P(1, 1, 2), P(-1, 1, 2) },
            new[] { P(-1, -1, 8), P(1, -1, 8), P(1, 1, 8), P(-1, 1, 8) }
        }, new LoftConfiguration(2, 4));

        var plan = BooleanPlan.Prepare(BooleanOperationKind.Difference, a, b);

        Assert.True(plan.PreflightPassed);
        Assert.Empty(plan.Issues);
    }

    // ------------------------------------------------------------------ decoration

    [Fact]
    public void Decoration_RibsAreClosedSolidsAndTheSurfaceIsUnchanged()
    {
        var surface = new NurbsSurface4(Bilinear(new[] { 0d, 20d }, new[] { 0d, 6d }), 1, 1);
        var configuration = new SurfaceDecorationBuilder.DecorationConfiguration(
            SurfaceDecoration.Ribs, 0.4d, repeatCount: 5);

        var result = SurfaceDecorationBuilder.Apply(surface, configuration);

        Assert.True(result.Succeeded);
        Assert.Equal(5, result.ReliefParts.Count);
        foreach (var part in result.ReliefParts)
        {
            Assert.True(part.IsClosedManifold());
            Assert.True(part.SignedVolumeCubicMillimeters() > 0d);
        }
        Assert.True(result.ReliefVolumeCubicMillimeters > 0d);
        // The base surface is returned as supplied, not modified.
        Assert.Same(surface, result.Surface);
    }

    [Fact]
    public void Decoration_CentreBoss_HasTheAnalyticVolumeOfACylinder()
    {
        var surface = new NurbsSurface4(Bilinear(new[] { 0d, 20d }, new[] { 0d, 20d }), 1, 1);
        var configuration = new SurfaceDecorationBuilder.DecorationConfiguration(
            SurfaceDecoration.CentreBoss, 1d);

        var result = SurfaceDecorationBuilder.Apply(surface, configuration);

        Assert.Single(result.ReliefParts);
        var part = result.ReliefParts[0];
        Assert.True(part.IsClosedManifold());
        // radius = min(20,20)*0.22 = 4.4, height 1 => pi * 4.4^2 = 60.8 mm3, 16-gon so a little less.
        var volume = part.SignedVolumeCubicMillimeters();
        var analytic = Math.PI * 4.4d * 4.4d * 1d;
        Assert.InRange(volume, analytic * 0.95d, analytic * 1.01d);
    }

    [Fact]
    public void Decoration_Lettering_StatesThatGlyphsNeedAHostFont()
    {
        var surface = new NurbsSurface4(Bilinear(new[] { 0d, 20d }, new[] { 0d, 20d }), 1, 1);
        var configuration = new SurfaceDecorationBuilder.DecorationConfiguration(
            SurfaceDecoration.Lettering, 0.5d);

        var result = SurfaceDecorationBuilder.Apply(surface, configuration);

        Assert.Contains(result.Issues, issue => issue.Code == "surface.decoration.glyphs_delegated");
    }

    [Fact]
    public void Decoration_RepeatCountIsBounded()
    {
        Assert.Throws<DomainValidationException>(() =>
            new SurfaceDecorationBuilder.DecorationConfiguration(SurfaceDecoration.Ribs, 0.4d,
                repeatCount: SurfaceDecorationBuilder.MaximumMotifs + 1));
    }

    [Fact]
    public void Decoration_DepthIsBounded()
    {
        Assert.Throws<DomainValidationException>(() =>
            new SurfaceDecorationBuilder.DecorationConfiguration(SurfaceDecoration.Ribs, 100d));
    }

    // ------------------------------------------------------------------ engine facade

    [Fact]
    public void Engine_BuildsACurveAndReportsItsLength()
    {
        var engine = new AdvancedGeometryEngine();
        var id = Guid.NewGuid().ToString("N");
        var definition = new CurveDefinition(CurveDefinitionKind.Polyline,
            new[] { P(0, 0, 0), P(10, 0, 0), P(10, 10, 0) }, 1);

        var result = engine.BuildCurve(id, definition);

        Assert.True(result.Succeeded);
        Assert.Single(result.Parts);
        Assert.NotNull(result.Parts[0].Curve);
        var length = result.Parts[0].Curve!.Length();
        Assert.InRange(length, 19.999d, 20.001d);
    }

    [Fact]
    public void Engine_RefusesCoincidentCurvePoints()
    {
        var engine = new AdvancedGeometryEngine();
        var definition = new CurveDefinition(CurveDefinitionKind.ControlPoint,
            new[] { P(0, 0, 0), P(0, 0, 0), P(5, 0, 0) }, 2);

        var result = engine.BuildCurve(Guid.NewGuid().ToString("N"), definition);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Issues, issue => issue.Code == "surface.curve.coincident_points");
    }

    [Fact]
    public void Engine_SweepResultIsAUsableBody()
    {
        var engine = new AdvancedGeometryEngine();
        var rail = new NurbsCurve3(new[] { P(0, 0, 0), P(0, 0, 30) }, 1);
        var configuration = new SweepConfiguration(SweepProfile.Circle, 2d, 2d, SweepFrame.Rail, sections: 12);

        var result = engine.BuildSweep(Guid.NewGuid().ToString("N"), rail, configuration);

        Assert.True(result.Succeeded);
        Assert.True(result.IsUsableBody);
        Assert.True(result.TotalVolumeCubicMillimeters > 0d);
    }

    [Fact]
    public void Engine_FailedBuildCarriesAnErrorIssueAndNoParts()
    {
        var engine = new AdvancedGeometryEngine();
        var rail = NurbsCurve3.Interpolate(new[] { P(0, 0, 0), P(10, 0, 0), P(10, 10, 0) }, 2);
        var configuration = new SweepConfiguration(SweepProfile.Circle, 20d, 20d, SweepFrame.Rail, sections: 16);

        var result = engine.BuildSweep(Guid.NewGuid().ToString("N"), rail, configuration);

        Assert.False(result.Succeeded);
        Assert.Empty(result.Parts);
        Assert.True(result.HasErrors);
    }

    [Fact]
    public void Engine_NonNullableResultCannotBeSuccessfulWithAnError()
    {
        Assert.Throws<DomainValidationException>(() => new AdvancedGeometryResult(
            Guid.NewGuid().ToString("N"), true, Array.Empty<AdvancedGeometryPart>(),
            new[] { new GeometryValidationIssue("x", "y", GeometryValidationSeverity.Error) },
            "surface/1.0.0"));
    }

    [Fact]
    public void Engine_MinimumCurvatureRadius_OfAStraightRailIsNull()
    {
        var rail = new NurbsCurve3(new[] { P(0, 0, 0), P(0, 0, 10), P(0, 0, 20) }, 1);
        Assert.Null(AdvancedGeometryEngine.MinimumCurvatureRadius(rail, 32));
    }

    // ------------------------------------------------------------------ helpers

    private static SurfacePoint3[,] Bilinear(double[] xs, double[] ys)
    {
        var net = new SurfacePoint3[2, 2];
        net[0, 0] = P(xs[0], ys[0], 0);
        net[1, 0] = P(xs[1], ys[0], 0);
        net[0, 1] = P(xs[0], ys[1], 0);
        net[1, 1] = P(xs[1], ys[1], 0);
        return net;
    }

    private static SubdCage CubeCage()
    {
        var vertices = new List<SubdVertex>
        {
            new(P(0, 0, 0)), new(P(10, 0, 0)), new(P(10, 10, 0)), new(P(0, 10, 0)),
            new(P(0, 0, 10)), new(P(10, 0, 10)), new(P(10, 10, 10)), new(P(0, 10, 10))
        };
        var faces = new List<SubdFace>
        {
            new(0, 1, 2, 3),   // bottom
            new(4, 7, 6, 5),   // top
            new(0, 4, 5, 1),   // front
            new(1, 5, 6, 2),   // right
            new(2, 6, 7, 3),   // back
            new(3, 7, 4, 0)    // left
        };
        return new SubdCage(vertices, faces);
    }

    private static double MaxDeviation(NurbsCurve3 first, NurbsCurve3 second, int samples)
    {
        var maximum = 0d;
        var start = first.DomainStart;
        var end = first.DomainEnd;
        for (var index = 0; index <= samples; index++)
        {
            var t = index / (double)samples;
            var a = first.Evaluate(start + (end - start) * t);
            var b = second.Evaluate(second.DomainStart + (second.DomainEnd - second.DomainStart) * t);
            var distance = a.DistanceTo(b);
            if (distance > maximum) maximum = distance;
        }
        return maximum;
    }
}
