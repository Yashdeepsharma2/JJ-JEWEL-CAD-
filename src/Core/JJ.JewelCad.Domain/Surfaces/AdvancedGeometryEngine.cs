namespace JJ.JewelCad.Domain;

/// <summary>One generated piece of advanced geometry, with the numbers needed to judge it.</summary>
public sealed record AdvancedGeometryPart(
    AdvancedGeometryCategory Category,
    string Label,
    SettingMesh? Mesh,
    NurbsCurve3? Curve,
    NurbsSurface4? Surface)
{
    /// <summary>Signed volume of a mesh part, or 0 for a curve or an open surface.</summary>
    public double VolumeCubicMillimeters => Mesh?.SignedVolumeCubicMillimeters() ?? 0d;

    /// <summary>True when this part is a closed, outward-wound solid.</summary>
    public bool IsSolid => Mesh is not null && Mesh.IsClosedManifold() &&
                           Mesh.SignedVolumeCubicMillimeters() > 0d;
}

/// <summary>The result of one advanced geometry build.</summary>
public sealed class AdvancedGeometryResult
{
    public const int MaximumParts = 512;

    private readonly AdvancedGeometryPart[] _parts;
    private readonly GeometryValidationIssue[] _issues;

    public AdvancedGeometryResult(
        string componentId,
        bool succeeded,
        IReadOnlyList<AdvancedGeometryPart> parts,
        IReadOnlyList<GeometryValidationIssue> issues,
        string engineVersion)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("An advanced geometry result requires a component id.", nameof(componentId));

        ComponentId = componentId;
        Succeeded = succeeded;
        _parts = (parts ?? Array.Empty<AdvancedGeometryPart>()).ToArray();
        _issues = (issues ?? Array.Empty<GeometryValidationIssue>()).ToArray();
        EngineVersion = (engineVersion is null || string.IsNullOrWhiteSpace(engineVersion)) ? "surface/1.0.0" : engineVersion;

        if (_parts.Length > MaximumParts)
            throw new DomainValidationException(
                $"An advanced geometry result holds at most {MaximumParts} parts.", nameof(parts));
        if (succeeded && _issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            throw new DomainValidationException(
                "A successful advanced geometry result cannot carry an error-severity issue.", nameof(issues));
    }

    public string ComponentId { get; }
    public bool Succeeded { get; }
    public IReadOnlyList<AdvancedGeometryPart> Parts => Array.AsReadOnly((AdvancedGeometryPart[])_parts.Clone());
    public IReadOnlyList<GeometryValidationIssue> Issues => Array.AsReadOnly((GeometryValidationIssue[])_issues.Clone());
    public string EngineVersion { get; }

    public bool HasErrors => _issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error);
    public int SolidCount => _parts.Count(part => part.IsSolid);

    /// <summary>Total metal volume of the solid parts, measured.</summary>
    public double TotalVolumeCubicMillimeters
    {
        get
        {
            var total = 0d;
            foreach (var part in _parts) total += Math.Max(0d, part.VolumeCubicMillimeters);
            return total;
        }
    }

    public static AdvancedGeometryResult Failure(string componentId, string code, string message) =>
        new(componentId, false, Array.Empty<AdvancedGeometryPart>(),
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) },
            "surface/1.0.0");

    /// <summary>
    /// True when this result may be treated as a body for a Boolean or a cast. Deliberately strict: every part must
    /// be a closed outward-wound solid and there must be no error issues.
    /// </summary>
    public bool IsUsableBody =>
        Succeeded && !HasErrors && _parts.Length > 0 && _parts.All(part => part.IsSolid);
}

/// <summary>
/// The façade the application and the Rhino host both use to build advanced geometry.
///
/// It owns no host types. Everything it returns is either a NURBS specification (curve or surface) or a
/// host-independent mesh, so the same engine runs in a unit test with no Rhino installed. The Rhino layer is
/// responsible only for turning those into real <c>Curve</c>, <c>Surface</c>, <c>Brep</c> and <c>SubD</c> objects; it
/// makes no geometric decisions of its own.
/// </summary>
public sealed class AdvancedGeometryEngine
{
    public const string Version = "surface/1.0.0";
    public const int MaximumComponents = 256;

    /// <summary>Builds a NURBS curve from a definition, interpolating or approximating as the definition says.</summary>
    public AdvancedGeometryResult BuildCurve(string componentId, CurveDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));

        if (definition.HasCoincidentPoints())
            return AdvancedGeometryResult.Failure(componentId, "surface.curve.coincident_points",
                "Two consecutive curve points coincide, so the curve has a zero-length segment and no tangent there.");

        try
        {
            NurbsCurve3 curve;
            switch (definition.Kind)
            {
                case CurveDefinitionKind.Polyline:
                    curve = new NurbsCurve3(definition.Points, 1);
                    break;
                case CurveDefinitionKind.ControlPoint:
                    curve = new NurbsCurve3(definition.Points, definition.Degree, definition.Knots);
                    break;
                default:
                    curve = NurbsCurve3.Interpolate(definition.Points, definition.Degree);
                    break;
            }

            if (curve.IsDegenerate())
                return AdvancedGeometryResult.Failure(componentId, "surface.curve.degenerate",
                    "The curve has no measurable length.");

            var issues = new List<GeometryValidationIssue>(2);
            if (definition.IsClosed && !curve.IsClosed)
                issues.Add(new GeometryValidationIssue(
                    "surface.curve.not_closed",
                    "The curve was requested closed but its first and last control points do not meet.",
                    GeometryValidationSeverity.Warning));

            var length = curve.Length();
            if (length < AdvancedGeometryBounds.MinimumFeatureMillimetres)
                issues.Add(new GeometryValidationIssue(
                    "surface.curve.too_short",
                    $"The curve is {length.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} mm long, " +
                    "which is below the minimum jewellery feature size.",
                    GeometryValidationSeverity.Warning));

            var part = new AdvancedGeometryPart(AdvancedGeometryCategory.NurbsCurve, "Curve", null, curve, null);
            return new AdvancedGeometryResult(componentId, true, new[] { part }, issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryResult.Failure(componentId, "surface.curve.invalid", exception.Message);
        }
    }

    /// <summary>Builds a NURBS surface from a control net.</summary>
    public AdvancedGeometryResult BuildSurface(string componentId, ControlNet net)
    {
        if (net is null) throw new ArgumentNullException(nameof(net));
        try
        {
            var surface = net.ToSurface();
            var issues = new List<GeometryValidationIssue>(2);

            if (surface.IsDegenerate())
                return AdvancedGeometryResult.Failure(componentId, "surface.patch.degenerate",
                    "The control net collapses at an edge, so the surface has no usable boundary there.");

            if (!surface.IsConsistentlyOriented())
                issues.Add(new GeometryValidationIssue(
                    "surface.patch.orientation",
                    "The surface normal flips somewhere on the patch, so it has a fold or a reversed region.",
                    GeometryValidationSeverity.Warning));

            var area = surface.Area(24);
            if (area < AdvancedGeometryBounds.MinimumFeatureMillimetres * AdvancedGeometryBounds.MinimumFeatureMillimetres)
                return AdvancedGeometryResult.Failure(componentId, "surface.patch.too_small",
                    "The surface area is below the minimum jewellery feature size.");

            var part = new AdvancedGeometryPart(AdvancedGeometryCategory.NurbsSurface, "Surface", null, null, surface);
            return new AdvancedGeometryResult(componentId, true, new[] { part }, issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryResult.Failure(componentId, "surface.patch.invalid", exception.Message);
        }
    }

    /// <summary>Builds a swept solid.</summary>
    public AdvancedGeometryResult BuildSweep(string componentId, NurbsCurve3 rail, SweepConfiguration configuration,
        bool closedRail = false)
    {
        if (rail is null) throw new ArgumentNullException(nameof(rail));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        // A profile larger than the rail's curvature radius folds the solid through itself. Measure it here rather
        // than let Rhino build a self-intersecting body.
        var minimumRadius = MinimumCurvatureRadius(rail, 64);
        var profileExtent = Math.Max(configuration.ProfileWidthMillimeters, configuration.ProfileHeightMillimeters) * 0.5d;
        var issues = new List<GeometryValidationIssue>(2);
        if (minimumRadius is not null && profileExtent > minimumRadius.Value * 0.98d)
            issues.Add(new GeometryValidationIssue(
                "surface.sweep.self_intersection",
                $"The profile half-extent ({profileExtent.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} mm) " +
                $"exceeds the rail's tightest curvature radius " +
                $"({minimumRadius.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} mm), " +
                "so the swept solid folds through itself.",
                GeometryValidationSeverity.Error));

        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return new AdvancedGeometryResult(componentId, false, Array.Empty<AdvancedGeometryPart>(),
                issues.AsReadOnly(), Version);

        try
        {
            var mesh = closedRail
                ? SweepBuilders.SweepClosed(rail, configuration)
                : SweepBuilders.Sweep(rail, configuration);
            var report = SolidRepairEngine.Inspect(mesh);
            if (!report.IsManufacturableSolid)
            {
                issues.Add(new GeometryValidationIssue(
                    "surface.sweep.invalid", report.Summary, GeometryValidationSeverity.Error));
                return new AdvancedGeometryResult(componentId, false, Array.Empty<AdvancedGeometryPart>(),
                    issues.AsReadOnly(), Version);
            }

            var part = new AdvancedGeometryPart(AdvancedGeometryCategory.SweptSolid, "Swept solid", mesh, null, null);
            return new AdvancedGeometryResult(componentId, true, new[] { part }, issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryResult.Failure(componentId, "surface.sweep.invalid", exception.Message);
        }
    }

    /// <summary>Builds a lofted solid from ordered section rings.</summary>
    public AdvancedGeometryResult BuildLoft(string componentId,
        IReadOnlyList<IReadOnlyList<SurfacePoint3>> sections, LoftConfiguration configuration)
    {
        if (sections is null) throw new ArgumentNullException(nameof(sections));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        try
        {
            var mesh = SweepBuilders.Loft(sections, configuration);
            var report = SolidRepairEngine.Inspect(mesh);
            if (!report.IsManufacturableSolid)
                return AdvancedGeometryResult.Failure(componentId, "surface.loft.invalid", report.Summary);

            var part = new AdvancedGeometryPart(AdvancedGeometryCategory.LoftedSurface, "Lofted solid", mesh, null, null);
            return new AdvancedGeometryResult(componentId, true, new[] { part },
                Array.Empty<GeometryValidationIssue>(), Version);
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryResult.Failure(componentId, "surface.loft.invalid", exception.Message);
        }
    }

    /// <summary>Builds a solid of revolution (or a partial revolve with capped ends).</summary>
    public AdvancedGeometryResult BuildRevolve(string componentId,
        IReadOnlyList<SurfacePoint3> profile, RevolveConfiguration configuration)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        try
        {
            var mesh = SweepBuilders.Revolve(profile, configuration);
            var report = SolidRepairEngine.Inspect(mesh);
            if (!report.IsManufacturableSolid)
                return AdvancedGeometryResult.Failure(componentId, "surface.revolve.invalid", report.Summary);

            var part = new AdvancedGeometryPart(AdvancedGeometryCategory.RevolvedSurface, "Revolved solid", mesh, null, null);
            return new AdvancedGeometryResult(componentId, true, new[] { part },
                Array.Empty<GeometryValidationIssue>(), Version);
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryResult.Failure(componentId, "surface.revolve.invalid", exception.Message);
        }
    }

    /// <summary>Builds a pipe.</summary>
    public AdvancedGeometryResult BuildPipe(string componentId, NurbsCurve3 rail, PipeConfiguration configuration)
    {
        if (rail is null) throw new ArgumentNullException(nameof(rail));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var minimumRadius = MinimumCurvatureRadius(rail, 64);
        if (minimumRadius is not null && configuration.RadiusMillimeters > minimumRadius.Value * 0.98d)
            return AdvancedGeometryResult.Failure(componentId, "surface.pipe.self_intersection",
                $"The pipe radius ({configuration.RadiusMillimeters.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} mm) " +
                $"exceeds the rail's tightest curvature radius " +
                $"({minimumRadius.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} mm), " +
                "so the pipe folds through itself.");

        try
        {
            var mesh = SweepBuilders.Pipe(rail, configuration);
            var report = SolidRepairEngine.Inspect(mesh);
            if (!report.IsManufacturableSolid)
                return AdvancedGeometryResult.Failure(componentId, "surface.pipe.invalid", report.Summary);

            var part = new AdvancedGeometryPart(AdvancedGeometryCategory.SweptSolid, "Pipe", mesh, null, null);
            return new AdvancedGeometryResult(componentId, true, new[] { part },
                Array.Empty<GeometryValidationIssue>(), Version);
        }
        catch (DomainValidationException exception)
        {
            return AdvancedGeometryResult.Failure(componentId, "surface.pipe.invalid", exception.Message);
        }
    }

    /// <summary>Applies a surface decoration, returning the relief solids as separate parts.</summary>
    public AdvancedGeometryResult BuildDecoration(string componentId, NurbsSurface4 surface,
        SurfaceDecorationBuilder.DecorationConfiguration configuration)
    {
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var decoration = SurfaceDecorationBuilder.Apply(surface, configuration);
        if (decoration.Issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return new AdvancedGeometryResult(componentId, false,
                Array.Empty<AdvancedGeometryPart>(), decoration.Issues, Version);

        var parts = new List<AdvancedGeometryPart>(decoration.ReliefParts.Count);
        for (var index = 0; index < decoration.ReliefParts.Count; index++)
            parts.Add(new AdvancedGeometryPart(AdvancedGeometryCategory.DecorativeSurface,
                $"Relief {index + 1}", decoration.ReliefParts[index], null, null));

        return new AdvancedGeometryResult(componentId, parts.Count > 0, parts.AsReadOnly(),
            decoration.Issues, Version);
    }

    /// <summary>
    /// The tightest curvature radius along a curve, or null when the curve is straight everywhere (an infinite radius).
    /// A sweep whose profile is bigger than this radius self-intersects, which is the single most common sweep defect
    /// and the one a user cannot see until the Boolean fails.
    /// </summary>
    public static double? MinimumCurvatureRadius(NurbsCurve3 curve, int samples = 64)
    {
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        if (samples < 4) samples = 4;

        double? minimum = null;
        var start = curve.DomainStart;
        var end = curve.DomainEnd;
        for (var index = 0; index <= samples; index++)
        {
            // End stations are excluded: a one-sided derivative there is not a curvature measurement.
            var fraction = 0.02d + 0.96d * index / samples;
            var t = start + (end - start) * fraction;
            var curvature = curve.Curvature(t);
            if (curvature is null || curvature.Value <= 1e-9) continue;
            var radius = 1d / curvature.Value;
            if (minimum is null || radius < minimum.Value) minimum = radius;
        }
        return minimum;
    }
}
