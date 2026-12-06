using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>What a built advanced-geometry component is made of, held as genuine Rhino geometry.</summary>
internal sealed record RhinoSurfaceShape(
    RhinoSurfaceGeometryKind Kind,
    Mesh? Mesh,
    Curve? Curve,
    Brep? Brep,
    SubD? Subd,
    string Label)
{
    /// <summary>True when the shape is a genuine closed solid, whatever representation it arrived in.</summary>
    public bool IsClosedSolid => Brep?.IsSolid ?? (Mesh?.IsClosed ?? false);
}

/// <summary>
/// Turns an advanced-surface wire payload into the domain definition, builds it with the same kernel the offline
/// harness measured, and materialises the result as genuine Rhino geometry.
///
/// Three rules hold here, and each exists because its absence would produce a plausible-looking lie:
///
/// 1. A build the domain refused is never retried with "best fit" parameters and never silently downgraded from a
///    solid to an open surface. If the domain says the sweep self-intersects, nothing is added to the document.
/// 2. Geometry the domain did not certify as a closed manifold is converted with <see cref="Brep.CreateFromMesh"/>
///    anyway -- that is how a surface part becomes a Brep -- but it is <em>never</em> reported as a solid. The
///    result keeps the domain's own <c>IsSolid</c> flag alongside the Brep.
/// 3. A conversion is explicit. A SubD stays a SubD unless the request asked for NURBS or mesh, because a converted
///    object no longer supports cage editing and the UI must be able to say so.
///
/// The RhinoCommon members used below were checked against the rhino3dm 8.x sources, which are synced from
/// RhinoCommon: <c>NurbsCurve.Create(bool, int, IEnumerable&lt;Point3d&gt;)</c>,
/// <c>NurbsSurface.Create(int, bool, int, int, int, int)</c>, <c>Brep.CreateFromMesh(Mesh, bool)</c>,
/// <c>SubD.CreateFromMesh(Mesh)</c>, <c>SubD.ToBrep(SubDToBrepOptions)</c>, <c>Brep.CreateBooleanUnion</c> and
/// <c>RhinoDoc.Objects.AddCurve/AddSurface/AddBrep/AddSubD</c>. They are still compiled against the installed
/// host, and the support matrix records that as outstanding.
/// </summary>
internal static class RhinoAdvancedGeometryEngine
{
    public const string EngineVersion = "rhino-surface/1.0.0";

    /// <summary>The largest point and section counts the host will materialise from one payload.</summary>
    public const int MaximumPoints = 4096;
    public const int MaximumSections = 256;

    /// <summary>Maps the wire category onto the domain category. Exhaustive: an unknown value throws.</summary>
    public static AdvancedGeometryCategory ToCategory(RhinoSurfaceCategory category) => category switch
    {
        RhinoSurfaceCategory.NurbsCurve => AdvancedGeometryCategory.NurbsCurve,
        RhinoSurfaceCategory.NurbsSurface => AdvancedGeometryCategory.NurbsSurface,
        RhinoSurfaceCategory.SweptSolid => AdvancedGeometryCategory.SweptSolid,
        RhinoSurfaceCategory.LoftedSurface => AdvancedGeometryCategory.LoftedSurface,
        RhinoSurfaceCategory.RevolvedSurface => AdvancedGeometryCategory.RevolvedSurface,
        RhinoSurfaceCategory.SubdForm => AdvancedGeometryCategory.SubdForm,
        RhinoSurfaceCategory.BooleanResult => AdvancedGeometryCategory.BooleanResult,
        RhinoSurfaceCategory.DecorativeSurface => AdvancedGeometryCategory.DecorativeSurface,
        _ => throw new DomainValidationException($"'{category}' is not a supported surface category.",
            nameof(category))
    };

    /// <summary>
    /// Validates that a payload carries the fields its category needs, and returns the resolution a builder would
    /// use. Nothing is built here: the command service calls this first so a request that cannot mean anything is
    /// refused before any document state is touched.
    /// </summary>
    public static void ValidateDefinition(RhinoSurfaceParameters parameters, RhinoSurfaceCategory category)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));
        switch (category)
        {
            case RhinoSurfaceCategory.NurbsCurve:
                RequirePoints(parameters.ControlPoints, parameters.Degree, "A NURBS curve");
                break;

            case RhinoSurfaceCategory.NurbsSurface:
                if (parameters.LoftSections is { Count: >= 2 }) break;
                RequirePoints(parameters.ControlPoints, parameters.Degree, "A NURBS surface");
                break;

            case RhinoSurfaceCategory.SweptSolid:
                RequirePoints(parameters.ControlPoints, parameters.Degree, "A swept solid");
                if (parameters.SweepSections < 3)
                    throw new DomainValidationException("A sweep uses at least three sections.",
                        nameof(parameters));
                break;

            case RhinoSurfaceCategory.LoftedSurface:
                RequireSections(parameters);
                break;

            case RhinoSurfaceCategory.RevolvedSurface:
                RequirePoints(parameters.ControlPoints, parameters.Degree, "A revolve profile");
                if (parameters.ControlPoints!.Count < 3)
                    throw new DomainValidationException(
                        "A revolve profile needs at least three points, or it encloses no area.",
                        nameof(parameters));
                break;

            case RhinoSurfaceCategory.SubdForm:
                _ = ToSubdPrimitive(parameters.SubdPrimitive);
                _ = ToSubdConversion(parameters.SubdConversion);
                break;

            case RhinoSurfaceCategory.DecorativeSurface:
                _ = ToDecoration(parameters.Decoration);
                if (parameters.Decoration == RhinoSurfaceDecoration.Plain) RequireSections(parameters);
                break;

            default:
                throw new DomainValidationException(
                    $"'{category}' cannot be built directly; a Boolean result comes from a Boolean.",
                    nameof(category));
        }
    }

    /// <summary>The network of control points a surface category uses, as a row-major net.</summary>
    public static SurfacePoint3[,] ToSurfaceNet(RhinoSurfaceParameters parameters,
        RhinoSurfaceCategory category)
    {
        if (category == RhinoSurfaceCategory.NurbsSurface && parameters.LoftSections is { Count: >= 2 })
            return ToNet(ToPoints(parameters.LoftSections[0]));
        RequirePoints(parameters.ControlPoints, parameters.Degree, "A NURBS surface");
        return ToNet(ToPoints(parameters.ControlPoints!));
    }

    /// <summary>The sections a loft or decorated panel uses, each section a closed ring of points.</summary>
    public static SurfacePoint3[][] ToLoftSections(RhinoSurfaceParameters parameters)
    {
        RequireSections(parameters);
        return ToPoints(parameters.LoftSections!);
    }

    private static void RequirePoints(IReadOnlyList<RhinoSurfacePoint>? points, int degree, string what)
    {
        if (points is null || points.Count < degree + 1)
            throw new DomainValidationException($"{what} needs at least {degree + 1} control points.",
                nameof(points));
        if (points.Count > MaximumPoints)
            throw new DomainValidationException($"A payload carries at most {MaximumPoints} points.",
                nameof(points));
    }

    private static void RequireSections(RhinoSurfaceParameters parameters)
    {
        if (parameters.LoftSections is not { Count: >= 2 })
            throw new DomainValidationException("A loft needs at least two sections.",
                nameof(parameters));
        if (parameters.LoftSections.Count > MaximumSections)
            throw new DomainValidationException($"A loft uses at most {MaximumSections} sections.",
                nameof(parameters));
        var expected = parameters.LoftSections[0].Count;
        if (expected < 3)
            throw new DomainValidationException("A loft section needs at least three points.",
                nameof(parameters));
        foreach (var section in parameters.LoftSections)
            if (section.Count != expected)
                throw new DomainValidationException("Every loft section must have the same point count.",
                    nameof(parameters));
    }

    private static SurfacePoint3[] ToPoints(IReadOnlyList<RhinoSurfacePoint> points) =>
        points.Select(point => new SurfacePoint3(point.X, point.Y, point.Z)).ToArray();

    private static SurfacePoint3[][] ToPoints(
        IReadOnlyList<IReadOnlyList<RhinoSurfacePoint>> sections) =>
        sections.Select(ToPoints).ToArray();

    /// <summary>
    /// Lays the flat control-point list out as a net. The wire carries one list, so the host factors the count into
    /// the most square net it can and refuses anything that does not factor into at least two rows and two columns.
    /// A request that wanted a specific net shape must send it as sections instead.
    /// </summary>
    private static SurfacePoint3[,] ToNet(SurfacePoint3[] points)
    {
        if (points.Length < 4)
            throw new DomainValidationException("A NURBS surface net needs at least four points.",
                nameof(points));
        var columns = (int)Math.Round(Math.Sqrt(points.Length));
        while (columns > 1 && points.Length % columns != 0) columns--;
        var rows = points.Length / columns;
        if (rows < 2 || columns < 2)
            throw new DomainValidationException(
                "A NURBS surface control net needs at least two rows and two columns.", nameof(points));
        var net = new SurfacePoint3[rows, columns];
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
            net[row, column] = points[row * columns + column];
        return net;
    }

    private static SweepProfile ToProfile(RhinoSweepProfile profile) => profile switch
    {
        RhinoSweepProfile.Circle => SweepProfile.Circle,
        RhinoSweepProfile.Square => SweepProfile.Square,
        RhinoSweepProfile.Rectangle => SweepProfile.Rectangle,
        RhinoSweepProfile.Oval => SweepProfile.Oval,
        RhinoSweepProfile.Triangle => SweepProfile.Triangle,
        RhinoSweepProfile.Hexagon => SweepProfile.Hexagon,
        RhinoSweepProfile.DShape => SweepProfile.DShape,
        RhinoSweepProfile.Custom => SweepProfile.Custom,
        _ => throw new DomainValidationException($"'{profile}' is not a supported sweep profile.",
            nameof(profile))
    };

    private static SubdPrimitive ToSubdPrimitive(RhinoSubdPrimitive primitive) => primitive switch
    {
        RhinoSubdPrimitive.Box => SubdPrimitive.Box,
        RhinoSubdPrimitive.Sphere => SubdPrimitive.Sphere,
        RhinoSubdPrimitive.Cylinder => SubdPrimitive.Cylinder,
        RhinoSubdPrimitive.Cone => SubdPrimitive.Cone,
        RhinoSubdPrimitive.Torus => SubdPrimitive.Torus,
        RhinoSubdPrimitive.Plane => SubdPrimitive.Plane,
        RhinoSubdPrimitive.Extrusion => SubdPrimitive.Extrusion,
        RhinoSubdPrimitive.Revolve => SubdPrimitive.Revolve,
        _ => throw new DomainValidationException($"'{primitive}' is not a supported SubD primitive.",
            nameof(primitive))
    };

    private static SubdConversion ToSubdConversion(RhinoSubdConversion conversion) => conversion switch
    {
        RhinoSubdConversion.None => SubdConversion.None,
        RhinoSubdConversion.ToNurbs => SubdConversion.ToNurbs,
        RhinoSubdConversion.ToMesh => SubdConversion.ToMesh,
        _ => throw new DomainValidationException($"'{conversion}' is not a supported SubD conversion.",
            nameof(conversion))
    };

    private static SurfaceDecoration ToDecoration(RhinoSurfaceDecoration decoration) => decoration switch
    {
        RhinoSurfaceDecoration.Plain => SurfaceDecoration.Plain,
        RhinoSurfaceDecoration.Ribs => SurfaceDecoration.Ribs,
        RhinoSurfaceDecoration.Hammered => SurfaceDecoration.Hammered,
        RhinoSurfaceDecoration.RepeatingMotif => SurfaceDecoration.RepeatingMotif,
        RhinoSurfaceDecoration.CentreBoss => SurfaceDecoration.CentreBoss,
        RhinoSurfaceDecoration.Channel => SurfaceDecoration.Channel,
        RhinoSurfaceDecoration.Lattice => SurfaceDecoration.Lattice,
        RhinoSurfaceDecoration.Scaled => SurfaceDecoration.Scaled,
        RhinoSurfaceDecoration.Lettering => SurfaceDecoration.Lettering,
        _ => throw new DomainValidationException($"'{decoration}' is not a supported decoration.",
            nameof(decoration))
    };

    // ------------------------------------------------------------------ geometry conversion

    /// <summary>
    /// Converts a domain mesh to a Rhino Mesh, triangle for triangle. Nothing is welded that the domain did not
    /// already weld, so the host object has exactly the topology the domain measured.
    /// </summary>
    public static Mesh ToRhinoMesh(SettingMesh source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        var mesh = new Mesh();
        foreach (var vertex in source.Vertices) mesh.Vertices.Add(vertex.X, vertex.Y, vertex.Z);
        var indices = source.TriangleIndices;
        for (var index = 0; index + 2 < indices.Count; index += 3)
            mesh.Faces.AddFace(indices[index], indices[index + 1], indices[index + 2]);
        mesh.Normals.ComputeNormals();
        mesh.Compact();
        return mesh;
    }

    /// <summary>
    /// Converts a domain curve to a Rhino NURBS curve of the same degree and control points, so the host object is
    /// the same mathematical shape the harness measured rather than a polyline approximation of it.
    /// </summary>
    public static NurbsCurve ToNurbsCurve(NurbsCurve3 source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        var points = source.ControlPoints.Select(point => new Point3d(point.X, point.Y, point.Z)).ToArray();
        var curve = NurbsCurve.Create(false, source.Degree, points);
        if (curve is null) throw new DomainValidationException("Rhino NURBS allocation failed.");
        // Rhino omits the first/last entries of the mathematical full knot vector.
        // Preserve nonuniform/custom knots; recreating only control points changes the curve.
        var knots = source.Knots;
        if (curve.Knots.Count != knots.Count - 2) { curve.Dispose(); throw new DomainValidationException("NURBS knot cardinality mismatch."); }
        for (var i = 0; i < curve.Knots.Count; i++) curve.Knots[i] = knots[i + 1];
        if (!curve.IsValid) { curve.Dispose(); throw new DomainValidationException("NURBS curve invalid after exact knot transfer."); }
        return curve;
    }

    /// <summary>
    /// Converts a domain surface to a Rhino NURBS surface, preserving its explicit knot vectors and control net.
    /// </summary>
    public static NurbsSurface ToNurbsSurface(NurbsSurface4 source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        var surface = NurbsSurface.Create(3, false, source.DegreeU + 1, source.DegreeV + 1,
            source.CountU, source.CountV);
        if (surface is null)
            throw new DomainValidationException(
                "The surface could not be created as a Rhino NURBS surface.", nameof(source));
        for (var i = 0; i < source.CountU; i++)
        for (var j = 0; j < source.CountV; j++)
        {
            var point = source.ControlPoint(i, j);
            surface.Points.SetPoint(i, j, point.X, point.Y, point.Z);
        }
        var knotsU = source.KnotsU; var knotsV = source.KnotsV;
        if (surface.KnotsU.Count != knotsU.Count - 2 || surface.KnotsV.Count != knotsV.Count - 2)
        { surface.Dispose(); throw new DomainValidationException("Surface knot cardinality mismatch."); }
        for (var i = 0; i < surface.KnotsU.Count; i++) surface.KnotsU[i] = knotsU[i + 1];
        for (var i = 0; i < surface.KnotsV.Count; i++) surface.KnotsV[i] = knotsV[i + 1];
        if (!surface.IsValid)
        { surface.Dispose(); throw new DomainValidationException("The NURBS surface is not valid after exact knot conversion.", nameof(source)); }
        return surface;
    }

    /// <summary>
    /// Converts a domain mesh to a Brep, and reports whether the domain certified it as a closed solid.
    ///
    /// The Brep is always attempted: an open surface part still has to exist as a Rhino object. What is refused is
    /// <em>calling it a solid</em>. The returned flag is the domain's own measurement, not Rhino's opinion of the
    /// mesh it was handed, and the caller stores both.
    /// </summary>
    public static (Brep Brep, bool IsSolid) ToBrep(SettingMesh mesh, string operation)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        var isSolid = mesh.IsClosedManifold() &&
                      Math.Abs(mesh.SignedVolumeCubicMillimeters()) > 1e-9d;
        var rhinoMesh = ToRhinoMesh(mesh);
        var brep = Brep.CreateFromMesh(rhinoMesh, false);
        if (brep is null || !brep.IsValid)
            throw new DomainValidationException(
                $"The {operation} could not be converted to a valid Rhino Brep.", nameof(mesh));
        if (isSolid && !brep.IsSolid)
            throw new DomainValidationException(
                $"The {operation} is a closed solid in the domain but Rhino did not accept it as a solid. " +
                "The geometry is not being added, because a mismatched solid would be a lie.", nameof(mesh));
        return (brep, isSolid);
    }

    /// <summary>
    /// Converts a domain SubD cage to a Rhino SubD, then, if asked, to a Brep or a mesh.
    ///
    /// The conversion comes back as a tuple rather than a single object because exactly one of the three
    /// representations exists: a caller that kept the SubD would be holding a dead cage after conversion, and a UI
    /// that showed cage handles over a converted Brep would be offering an edit that cannot work.
    /// </summary>
    public static (SubD? Subd, Brep? Brep, Mesh? Mesh) ToSubdGeometry(SettingMesh cage,
        SubdConversion conversion)
    {
        if (cage is null) throw new ArgumentNullException(nameof(cage));
        var rhinoMesh = ToRhinoMesh(cage);
        var subd = SubD.CreateFromMesh(rhinoMesh);
        if (subd is null || !subd.IsValid)
            throw new DomainValidationException(
                "The SubD cage could not be represented as a Rhino SubD.", nameof(cage));

        switch (conversion)
        {
            case SubdConversion.ToNurbs:
            {
                var brep = subd.ToBrep(SubDToBrepOptions.Default);
                if (brep is null || !brep.IsValid)
                    throw new DomainValidationException(
                        "The SubD could not be converted to a valid Brep.", nameof(conversion));
                return (null, brep, null);
            }
            case SubdConversion.ToMesh:
                return (null, null, rhinoMesh);
            default:
                return (subd, null, null);
        }
    }

    /// <summary>
    /// Runs a Rhino Boolean on two real Breps. The domain pre-flight has already confirmed both operands are closed
    /// solids, so a Rhino refusal here is a genuine host-side defect and is reported as one rather than retried with
    /// a looser tolerance.
    /// </summary>
    public static Brep[] Boolean(Brep left, Brep right, RhinoBooleanOperation operation, double tolerance)
    {
        if (left is null) throw new ArgumentNullException(nameof(left));
        if (right is null) throw new ArgumentNullException(nameof(right));
        if (!left.IsSolid || !right.IsSolid)
            throw new DomainValidationException(
                "A Boolean needs two closed solids; an open Brep would produce an unpredictable result.",
                nameof(right));

        var result = operation switch
        {
            RhinoBooleanOperation.Union => Brep.CreateBooleanUnion(new[] { left, right }, tolerance),
            RhinoBooleanOperation.Difference => Brep.CreateBooleanDifference(left, right, tolerance),
            RhinoBooleanOperation.Intersection => Brep.CreateBooleanIntersection(left, right, tolerance),
            _ => throw new DomainValidationException($"'{operation}' is not a supported Boolean operation.",
                nameof(operation))
        };

        if (result is null || result.Length == 0)
            throw new InvalidOperationException(
                "Rhino returned no geometry for the Boolean, so the operands are left untouched.");
        return result;
    }

    /// <summary>
    /// The document object name for a part. It carries the design, the component and the part label so a component
    /// can be found and regenerated without a client-side table of GUIDs, and so the linkage survives a save/reopen.
    /// </summary>
    public static string ObjectName(string designId, string componentId, string label)
    {
        var design = designId.Length > 12 ? designId.Substring(0, 12) : designId;
        var component = componentId.Length > 12 ? componentId.Substring(0, 12) : componentId;
        var builder = new System.Text.StringBuilder(label.Length);
        foreach (var character in label)
            builder.Append(char.IsLetterOrDigit(character) || character == '.' || character == '_'
                ? character
                : '_');
        return $"jjj.surface|{design}|{component}|{builder}";
    }

    /// <summary>A per-part key stored in the object's user strings, so a part can be matched across a regeneration.</summary>
    public static string PartUserStringKey(string componentId, string label) =>
        $"JJ.JewelCad.Surface.{componentId}.{label}";
}
