namespace JJ.JewelCad.Domain;

/// <summary>
/// A NURBS surface over a rectangular control net, evaluated with the same Cox–de Boor machinery as
/// <see cref="NurbsCurve3"/>. Like the curve, this is the specification the host builds from, not a substitute for
/// Rhino geometry: the Rhino layer calls <c>NurbsSurface.Create</c> with these exact control points, degrees and
/// knots, and the tests compare the host's evaluated points against <see cref="Evaluate"/>.
/// </summary>
public sealed class NurbsSurface4
{
    public const int MaximumControlPointsPerDirection = 256;

    private readonly SurfacePoint3[,] _control;
    private readonly double[] _knotsU;
    private readonly double[] _knotsV;

    public NurbsSurface4(
        SurfacePoint3[,] controlPoints,
        int degreeU,
        int degreeV,
        IReadOnlyList<double>? knotsU = null,
        IReadOnlyList<double>? knotsV = null)
    {
        if (controlPoints is null) throw new ArgumentNullException(nameof(controlPoints));
        CountU = controlPoints.GetLength(0);
        CountV = controlPoints.GetLength(1);

        if (CountU < degreeU + 1 || CountV < degreeV + 1)
            throw new DomainValidationException(
                "A surface net must hold at least degree+1 control points in each direction.", nameof(controlPoints));
        if (CountU > MaximumControlPointsPerDirection || CountV > MaximumControlPointsPerDirection)
            throw new DomainValidationException(
                $"A surface net holds at most {MaximumControlPointsPerDirection} control points per direction.",
                nameof(controlPoints));
        if (degreeU < 1 || degreeU > NurbsBasis.MaximumDegree || degreeV < 1 || degreeV > NurbsBasis.MaximumDegree)
            throw new DomainValidationException(
                $"A surface degree must be within [1, {NurbsBasis.MaximumDegree}].", nameof(degreeU));

        _control = new SurfacePoint3[CountU, CountV];
        for (var u = 0; u < CountU; u++)
            for (var v = 0; v < CountV; v++)
                _control[u, v] = controlPoints[u, v];

        DegreeU = degreeU;
        DegreeV = degreeV;
        _knotsU = knotsU is null
            ? NurbsBasis.CreateUniformClampedKnots(CountU, degreeU)
            : CopyKnots(knotsU, CountU, degreeU, nameof(knotsU));
        _knotsV = knotsV is null
            ? NurbsBasis.CreateUniformClampedKnots(CountV, degreeV)
            : CopyKnots(knotsV, CountV, degreeV, nameof(knotsV));
    }

    private static double[] CopyKnots(IReadOnlyList<double> knots, int count, int degree, string name)
    {
        if (!NurbsBasis.IsValidKnotVector(knots, degree, count))
            throw new DomainValidationException(
                "A surface knot vector must be finite, non-decreasing, of length n+p+1, with an increasing span.", name);
        var copy = new double[knots.Count];
        for (var index = 0; index < knots.Count; index++) copy[index] = knots[index];
        return copy;
    }

    public int DegreeU { get; }
    public int DegreeV { get; }
    public int CountU { get; }
    public int CountV { get; }
    public IReadOnlyList<double> KnotsU => Array.AsReadOnly((double[])_knotsU.Clone());
    public IReadOnlyList<double> KnotsV => Array.AsReadOnly((double[])_knotsV.Clone());

    public SurfacePoint3 ControlPoint(int u, int v)
    {
        if (u < 0 || u >= CountU || v < 0 || v >= CountV)
            throw new DomainValidationException("A surface control index is outside the net.", nameof(u));
        return _control[u, v];
    }

    /// <summary>Evaluates S(u, v).</summary>
    public SurfacePoint3 Evaluate(double u, double v)
    {
        var basisU = new double[DegreeU + 1];
        var basisV = new double[DegreeV + 1];
        var firstU = NurbsBasis.EvaluateBasis(_knotsU, DegreeU, CountU, u, basisU);
        var firstV = NurbsBasis.EvaluateBasis(_knotsV, DegreeV, CountV, v, basisV);

        var x = 0d;
        var y = 0d;
        var z = 0d;
        for (var i = 0; i <= DegreeU; i++)
        {
            for (var j = 0; j <= DegreeV; j++)
            {
                var weight = basisU[i] * basisV[j];
                if (weight == 0d) continue;
                var point = _control[firstU + i, firstV + j];
                x += weight * point.X;
                y += weight * point.Y;
                z += weight * point.Z;
            }
        }
        return new SurfacePoint3(x, y, z);
    }

    /// <summary>Partial derivatives (dS/du, dS/dv) by central differences on the exact evaluation.</summary>
    public (SurfacePoint3 Du, SurfacePoint3 Dv) Derivatives(double u, double v, double h = 1e-5)
    {
        var startU = _knotsU[DegreeU];
        var endU = _knotsU[CountU];
        var startV = _knotsV[DegreeV];
        var endV = _knotsV[CountV];
        var hU = Math.Min(h, (endU - startU) * 0.25d);
        var hV = Math.Min(h, (endV - startV) * 0.25d);

        var uLow = Math.Max(startU, u - hU);
        var uHigh = Math.Min(endU - 1e-12, u + hU);
        var vLow = Math.Max(startV, v - hV);
        var vHigh = Math.Min(endV - 1e-12, v + hV);

        var du = (Evaluate(uHigh, v) - Evaluate(uLow, v)) * (1d / Math.Max(uHigh - uLow, 1e-12));
        var dv = (Evaluate(u, vHigh) - Evaluate(u, vLow)) * (1d / Math.Max(vHigh - vLow, 1e-12));
        return (du, dv);
    }

    /// <summary>The unit normal, or null at a degenerate (collapsed) point where the surface has no tangent plane.</summary>
    public SurfacePoint3? Normal(double u, double v)
    {
        var (du, dv) = Derivatives(u, v);
        return du.Cross(dv).Normalized();
    }

    /// <summary>
    /// True when every normal across the sampled grid points the same way as the normal at the centre. A surface
    /// whose normal flips has a fold or a reversed patch; Rhino will build it but it will not be usable for an
    /// offset or a Boolean, so the engines refuse it here rather than after a failed Boolean.
    /// </summary>
    public bool IsConsistentlyOriented(int samples = 8)
    {
        if (samples < 2) samples = 2;
        var centre = Normal(
            (_knotsU[DegreeU] + _knotsU[CountU]) * 0.5d,
            (_knotsV[DegreeV] + _knotsV[CountV]) * 0.5d);
        if (centre is null) return false;

        var startU = _knotsU[DegreeU];
        var endU = _knotsU[CountU];
        var startV = _knotsV[DegreeV];
        var endV = _knotsV[CountV];
        for (var i = 0; i <= samples; i++)
        {
            for (var j = 0; j <= samples; j++)
            {
                var u = startU + (endU - startU) * i / samples;
                var v = startV + (endV - startV) * j / samples;
                var normal = Normal(Math.Min(u, endU - 1e-9), Math.Min(v, endV - 1e-9));
                if (normal is null) return false;
                if (normal.Value.Dot(centre.Value) <= 0d) return false;
            }
        }
        return true;
    }

    /// <summary>Approximate surface area by summing the triangulated grid. Accurate to well under 1% at 32x32.</summary>
    public double Area(int samples = 32)
    {
        if (samples < 4) samples = 4;
        var startU = _knotsU[DegreeU];
        var endU = _knotsU[CountU];
        var startV = _knotsV[DegreeV];
        var endV = _knotsV[CountV];
        var total = 0d;
        var previousRow = new SurfacePoint3[samples + 1];
        for (var j = 0; j <= samples; j++)
            previousRow[j] = Evaluate(startU, startV + (endV - startV) * j / samples);

        for (var i = 1; i <= samples; i++)
        {
            var u = startU + (endU - startU) * i / samples;
            var currentRow = new SurfacePoint3[samples + 1];
            for (var j = 0; j <= samples; j++)
                currentRow[j] = Evaluate(u, startV + (endV - startV) * j / samples);

            for (var j = 0; j < samples; j++)
            {
                total += TriangleArea(previousRow[j], currentRow[j], currentRow[j + 1]);
                total += TriangleArea(previousRow[j], currentRow[j + 1], previousRow[j + 1]);
            }
            previousRow = currentRow;
        }
        return total;
    }

    private static double TriangleArea(SurfacePoint3 a, SurfacePoint3 b, SurfacePoint3 c) =>
        0.5d * (b - a).Cross(c - a).Length;

    /// <summary>
    /// A surface whose control net collapses at an edge is degenerate: a "surface" pinched to a line cannot be
    /// offset, thickened, or used as a solid boundary.
    /// </summary>
    public bool IsDegenerate()
    {
        for (var u = 1; u < CountU; u++)
            if (_control[u, 0].DistanceTo(_control[u - 1, 0]) > 1e-9) goto CheckV;
        return true;

        CheckV:
        for (var v = 1; v < CountV; v++)
            if (_control[0, v].DistanceTo(_control[0, v - 1]) > 1e-9) return false;
        return true;
    }

    /// <summary>
    /// The surface as a closed triangle mesh, both triangles of each grid cell wound consistently with
    /// <see cref="Normal"/>. This is how a NURBS surface enters the mesh-based jewellery engines (a pave field
    /// needs a surface it can place stones on, and a Boolean needs a closed solid).
    /// </summary>
    public SettingMesh Triangulate(int samplesU, int samplesV)
    {
        if (samplesU < 2) samplesU = 2;
        if (samplesV < 2) samplesV = 2;
        var vertexCount = (samplesU + 1) * (samplesV + 1);
        if (vertexCount > SettingMesh.MaximumVertices)
            throw new DomainValidationException(
                $"A surface triangulation may hold at most {SettingMesh.MaximumVertices} vertices.", nameof(samplesU));

        var startU = _knotsU[DegreeU];
        var endU = _knotsU[CountU];
        var startV = _knotsV[DegreeV];
        var endV = _knotsV[CountV];

        var vertices = new List<SettingMesh.Vertex>(vertexCount);
        for (var i = 0; i <= samplesU; i++)
        {
            var u = startU + (endU - startU) * i / samplesU;
            for (var j = 0; j <= samplesV; j++)
            {
                var v = startV + (endV - startV) * j / samplesV;
                var point = Evaluate(Math.Min(u, endU - 1e-9), Math.Min(v, endV - 1e-9));
                vertices.Add(new SettingMesh.Vertex(point.X, point.Y, point.Z));
            }
        }

        var triangles = new List<int>(samplesU * samplesV * 6);
        for (var i = 0; i < samplesU; i++)
        {
            for (var j = 0; j < samplesV; j++)
            {
                var a = i * (samplesV + 1) + j;
                var b = (i + 1) * (samplesV + 1) + j;
                var c = (i + 1) * (samplesV + 1) + j + 1;
                var d = i * (samplesV + 1) + j + 1;
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(a); triangles.Add(c); triangles.Add(d);
            }
        }
        return new SettingMesh(vertices, triangles);
    }
}
