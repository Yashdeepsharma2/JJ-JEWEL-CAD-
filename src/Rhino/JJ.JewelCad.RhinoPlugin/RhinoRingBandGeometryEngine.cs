using JJ.JewelCad.Domain;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>Builds a real, closed Rhino Brep by revolving a validated cross-section around the ring axis.</summary>
internal static class RhinoRingBandGeometryEngine
{
    private const int RoundedCornerSegments = 8;
    private const int HalfRoundSegments = 32;
    private const double FullCircle = Math.PI * 2d;

    public static Brep? Create(
        RingBandParameters parameters,
        ModellingPrecision precision,
        out GeometryValidationResult validation)
    {
        validation = parameters.Validate(precision);
        if (!validation.IsValid) return null;

        var innerRadius = parameters.InnerDiameter.In(precision.DisplayUnit) / 2d;
        var thickness = parameters.RadialThickness.In(precision.DisplayUnit);
        var width = parameters.BandWidth.In(precision.DisplayUnit);
        if (!IsFinitePositive(innerRadius) || !IsFinitePositive(thickness) || !IsFinitePositive(width))
        {
            validation = Append(validation, new GeometryValidationIssue(
                "ring.document_unit.conversion_failed",
                "Ring dimensions could not be represented in the active Rhino document units.",
                GeometryValidationSeverity.Error));
            return null;
        }

        Curve? section = null;
        try
        {
            section = CreateSection(parameters.Profile, innerRadius, thickness, width);
            if (section is null || !section.IsValid || !section.IsClosed)
            {
                validation = Append(validation, new GeometryValidationIssue(
                    "ring.profile.curve_invalid",
                    "The ring cross-section did not produce a valid closed Rhino curve.",
                    GeometryValidationSeverity.Error));
                return null;
            }

            var axis = new Line(Point3d.Origin, new Point3d(0d, 0d, 1d));
            var surface = RevSurface.Create(section, axis, 0d, FullCircle);
            var brep = surface?.ToBrep();
            if (brep is null || !brep.IsValid || !brep.IsSolid)
            {
                brep?.Dispose();
                validation = Append(validation, new GeometryValidationIssue(
                    "ring.revolve.invalid_solid",
                    "Rhino could not produce a valid closed solid from the revolved ring profile.",
                    GeometryValidationSeverity.Error));
                return null;
            }

            var volume = VolumeMassProperties.Compute(brep);
            if (volume is null || double.IsNaN(volume.Volume) || double.IsInfinity(volume.Volume) || volume.Volume <= 0d)
            {
                brep.Dispose();
                validation = Append(validation, new GeometryValidationIssue(
                    "ring.solid.volume_invalid",
                    "The revolved Rhino solid has no finite positive volume.",
                    GeometryValidationSeverity.Error));
                return null;
            }

            return brep;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or ArithmeticException)
        {
            validation = Append(validation, new GeometryValidationIssue(
                "ring.rhino.geometry_failed",
                "RhinoCommon failed to construct a valid ring solid for the supplied profile.",
                GeometryValidationSeverity.Error));
            return null;
        }
        finally
        {
            section?.Dispose();
        }
    }

    private static Curve? CreateSection(JewelleryProfileDefinition profile, double innerRadius, double thickness, double width)
    {
        var outerRadius = innerRadius + thickness;
        var centerRadius = innerRadius + thickness / 2d;
        var center = new Point3d(centerRadius, 0d, 0d);
        var sectionPlane = new Plane(center, Vector3d.XAxis, Vector3d.ZAxis);

        if (profile.Kind == JewelleryProfileKind.Round)
            return new Circle(sectionPlane, thickness / 2d).ToNurbsCurve();
        if (profile.Kind == JewelleryProfileKind.Oval)
            return new Ellipse(sectionPlane, thickness / 2d, width / 2d).ToNurbsCurve();

        var points = profile.Kind switch
        {
            JewelleryProfileKind.Flat or JewelleryProfileKind.Square or JewelleryProfileKind.Rectangular =>
                CreateRectangle(innerRadius, outerRadius, width),
            JewelleryProfileKind.Rounded => CreateRoundedRectangle(innerRadius, outerRadius, width),
            JewelleryProfileKind.HalfRound => CreateHalfRound(innerRadius, thickness, width),
            JewelleryProfileKind.Tapered => CreateTapered(innerRadius, outerRadius, width, profile.TaperRatio),
            JewelleryProfileKind.CustomClosed => CreateCustom(profile, innerRadius, thickness, width),
            _ => throw new ArgumentOutOfRangeException(nameof(profile), "Unsupported ring profile kind.")
        };

        if (points.Count < 4) return null;
        return new PolylineCurve(new Polyline(points));
    }

    private static List<Point3d> CreateRectangle(double innerRadius, double outerRadius, double width) => new()
    {
        new(innerRadius, 0d, -width / 2d),
        new(outerRadius, 0d, -width / 2d),
        new(outerRadius, 0d, width / 2d),
        new(innerRadius, 0d, width / 2d),
        new(innerRadius, 0d, -width / 2d)
    };

    private static List<Point3d> CreateTapered(double innerRadius, double outerRadius, double width, double taperRatio)
    {
        var outerHalfWidth = width * (1d - taperRatio) / 2d;
        return new List<Point3d>
        {
            new(innerRadius, 0d, -width / 2d),
            new(outerRadius, 0d, -outerHalfWidth),
            new(outerRadius, 0d, outerHalfWidth),
            new(innerRadius, 0d, width / 2d),
            new(innerRadius, 0d, -width / 2d)
        };
    }

    private static List<Point3d> CreateRoundedRectangle(double innerRadius, double outerRadius, double width)
    {
        var halfWidth = width / 2d;
        var corner = Math.Min(outerRadius - innerRadius, width) * 0.2d;
        var corners = new (double CenterRadius, double CenterZ, double Start, double End)[]
        {
            (innerRadius + corner, -halfWidth + corner, Math.PI, 1.5d * Math.PI),
            (outerRadius - corner, -halfWidth + corner, 1.5d * Math.PI, 2d * Math.PI),
            (outerRadius - corner, halfWidth - corner, 0d, 0.5d * Math.PI),
            (innerRadius + corner, halfWidth - corner, 0.5d * Math.PI, Math.PI)
        };
        var points = new List<Point3d>(4 * (RoundedCornerSegments + 1) + 1);
        foreach (var item in corners)
        {
            for (var segment = 0; segment <= RoundedCornerSegments; segment++)
            {
                var angle = item.Start + (item.End - item.Start) * segment / RoundedCornerSegments;
                var point = new Point3d(
                    item.CenterRadius + corner * Math.Cos(angle),
                    0d,
                    item.CenterZ + corner * Math.Sin(angle));
                if (points.Count == 0 || points[points.Count - 1].DistanceTo(point) > 1e-12d)
                    points.Add(point);
            }
        }
        points.Add(points[0]);
        return points;
    }

    private static List<Point3d> CreateHalfRound(double innerRadius, double thickness, double width)
    {
        var points = new List<Point3d>(HalfRoundSegments + 3);
        for (var segment = 0; segment <= HalfRoundSegments; segment++)
        {
            var angle = -Math.PI / 2d + Math.PI * segment / HalfRoundSegments;
            points.Add(new Point3d(
                innerRadius + thickness * Math.Cos(angle),
                0d,
                width / 2d * Math.Sin(angle)));
        }
        points.Add(new Point3d(innerRadius, 0d, -width / 2d));
        return points;
    }

    private static List<Point3d> CreateCustom(JewelleryProfileDefinition profile, double innerRadius, double thickness, double width)
    {
        var points = profile.CustomVertices
            .Select(vertex => new Point3d(
                innerRadius + thickness * vertex.RadialFraction,
                0d,
                width * vertex.AxialFraction))
            .ToList();
        points.Add(points[0]);
        return points;
    }

    private static GeometryValidationResult Append(GeometryValidationResult existing, GeometryValidationIssue issue) =>
        new(existing.Issues.Append(issue));

    private static bool IsFinitePositive(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0d;
}
