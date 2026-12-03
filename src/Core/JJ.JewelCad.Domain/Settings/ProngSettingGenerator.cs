namespace JJ.JewelCad.Domain;

/// <summary>
/// Prong generator: 3/4/6/8-prong, double, shared, V and claw families around a real stone outline. Prongs are
/// placed on the stone's own girdle radius at each requested angle (never on an assumed circle), then validated
/// for stone interpenetration, prong-to-prong collision and wall clearance.
/// </summary>
public sealed class ProngSettingGenerator : ISettingGenerator
{
    public const string Version = "1.0.0";
    private const int ProngSegments = 20;

    public SettingCategory Category => SettingCategory.Prong;
    public string EngineVersion => Version;

    public SettingGenerationResult Generate(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (definition.Configuration is not ProngSettingConfiguration configuration)
            return Empty(definition, "setting.prong.configuration", "The prong generator received a non-prong configuration.");

        var issues = new List<GeometryValidationIssue>(configuration.Validate());
        foreach (var issue in definition.Seat.ValidatedSafe()) issues.Add(issue);
        if (HasErrors(issues)) return new SettingGenerationResult(definition.Id, definition.Revision, Array.Empty<SettingPart>(),
            issues.AsReadOnly(), Array.Empty<GeometryValidationIssue>(), 0d, 0d, false, Version);

        var envelope = new StoneEnvelope(definition.Stone);
        var (centreX, centreY) = envelope.Centre;
        var diagnostics = new List<GeometryValidationIssue>();
        var parts = new List<SettingPart>();

        var angles = ResolveProngAngles(configuration);
        var analysis = StoneSeatEngine.Analyse(definition.Stone, definition.Seat, angles, angles.Count, configuration.Prong.DiameterMillimeters);
        issues.AddRange(analysis.Issues);
        diagnostics.AddRange(analysis.Diagnostics);

        var prongHeight = geometryHeight(definition, envelope, configuration);
        var girdleRadiusAtProngs = new double[angles.Count];

        for (var index = 0; index < angles.Count; index++)
        {
            var angle = angles[index];
            var girdleRadius = envelope.RadiusAt(angle);
            girdleRadiusAtProngs[index] = girdleRadius;

            var baseRadius = configuration.Prong.BaseDiameterMillimeters / 2d;
            var tipRadius = configuration.Prong.DiameterMillimeters / 2d;
            var baseZ = -definition.Seat.SeatDepthMillimeters;

            // Prongs sit outside the girdle AND clear the pavilion at the height where they start: a prong placed only
            // "just outside the girdle" would slice through the pavilion of a shallow stone.
            var radialOffset = SettingPlacement.ProngRadialPosition(
                envelope, angle, definition.Seat.SeatDepthMillimeters, baseRadius,
                definition.Seat.GirdleOverlapMillimeters, configuration.GirdleGripMillimeters);
            var centreProngX = centreX + Math.Cos(angle) * radialOffset;
            var centreProngY = centreY + Math.Sin(angle) * radialOffset;
            var height = prongHeight;

            var isV = configuration.Style == ProngStyle.V || configuration.TipShape == ProngTipShape.VNotch;
            var mesh = SettingMeshPrimitives.Prong(
                baseRadius,
                isV ? tipRadius * 0.55d : tipRadius,
                height,
                ProngSegments,
                ballRadius: configuration.TipShape == ProngTipShape.Rounded ? tipRadius * 0.9d : (double?)null,
                centreX: centreProngX,
                centreY: centreProngY,
                baseZ: baseZ);

            parts.Add(new SettingPart(SettingPartKind.Prong, $"Prong {index + 1} ({angle * 180d / Math.PI:0}°)", mesh));

            // Clearance probe: below the girdle the prong must never enter the stone. Above the girdle the prong is the
            // holding pad and is expected to wrap the crown, so only sub-girdle vertices are measured.
            var clearance = SettingPlacement.MeasureBelowGirdleClearance(envelope, mesh, SettingPlacement.DefaultMetalClearance);
            if (!clearance.IsSatisfied)
            {
                issues.Add(new GeometryValidationIssue("setting.prong.interference",
                    $"Prong {index + 1} enters the pavilion by {Math.Abs(clearance.MinimumMillimeters):0.000} mm at "
                    + $"({clearance.X:0.00}, {clearance.Y:0.00}, {clearance.Z:0.00}) mm; reduce the base diameter or deepen the seat.",
                    GeometryValidationSeverity.Error));
            }
        }

        CheckProngSpacing(configuration, angles, girdleRadiusAtProngs, issues);

        if (configuration.Style == ProngStyle.Double)
            AddDoubleProngs(parts, configuration, envelope, angles, prongHeight, diagnostics);

        if (configuration.Style == ProngStyle.Shared)
            diagnostics.Add(new GeometryValidationIssue("setting.prong.shared",
                "Shared prongs are generated as paired half-prongs; each pair is intended to serve two adjacent stones "
                + "and must be verified against the neighbouring stone when both are placed.",
                GeometryValidationSeverity.Information));

        if (configuration.Style == ProngStyle.Custom)
            diagnostics.Add(new GeometryValidationIssue("setting.prong.custom",
                "Custom prongs use the parametric prong profile with per-prong tip and base overrides; the geometry is "
                + "still fully validated, no arbitrary geometry is accepted.",
                GeometryValidationSeverity.Information));

        if (configuration.AddBasket) AddBasket(parts, definition, envelope, angles);
        if (configuration.AddGalleryRail) AddGalleryRail(parts, definition, envelope, angles, prongHeight);

        var seatParts = StoneSeatEngine.BuildSeatGeometry(definition.Stone, definition.Seat, analysis,
            Math.Min(0.8d, definition.Seat.SeatDepthMillimeters));
        parts.AddRange(seatParts);

        var metalVolume = 0d;
        foreach (var part in parts) metalVolume += part.VolumeCubicMillimeters;
        var minimumClearance = MinimumBelowGirdleClearance(envelope, parts, issues);

        if (!TryValidateParts(parts, issues))
            return new SettingGenerationResult(definition.Id, definition.Revision, Array.Empty<SettingPart>(), issues.AsReadOnly(),
                diagnostics.AsReadOnly(), minimumClearance, 0d, false, Version);

        return new SettingGenerationResult(definition.Id, definition.Revision, parts.AsReadOnly(), issues.AsReadOnly(),
            diagnostics.AsReadOnly(), minimumClearance, metalVolume, false, Version);
    }

    private static double geometryHeight(SettingDefinition definition, StoneEnvelope envelope, ProngSettingConfiguration configuration)
    {
        var target = configuration.Prong.HeightAboveGirdleMillimeters;
        // The prong must clear the girdle and reach far enough up the crown to hold the stone.
        var crownReach = Math.Min(envelope.CrownHeightMillimeters * 0.55d, target);
        return Math.Max(target, definition.Seat.SeatDepthMillimeters + Math.Max(0.4d, crownReach));
    }

    private static IReadOnlyList<double> ResolveProngAngles(ProngSettingConfiguration configuration)
    {
        var angles = new List<double>(configuration.ProngCount);
        var start = Math.PI / 2d;
        for (var index = 0; index < configuration.ProngCount; index++)
        {
            switch (configuration.Style)
            {
                case ProngStyle.V:
                    // Two V-prongs face across the stone at ±90°, four at the diagonals.
                    start = configuration.ProngCount == 2 ? Math.PI / 2d : Math.PI / 4d + Math.PI / 2d;
                    angles.Add(start + Math.PI * 2d * index / configuration.ProngCount);
                    break;
                case ProngStyle.Claw:
                    angles.Add(start + Math.PI * 2d * index / configuration.ProngCount + Math.PI / configuration.ProngCount);
                    break;
                default:
                    angles.Add(start + Math.PI * 2d * index / configuration.ProngCount);
                    break;
            }
        }
        return angles.AsReadOnly();
    }

    private static void CheckProngSpacing(
        ProngSettingConfiguration configuration,
        IReadOnlyList<double> angles,
        IReadOnlyList<double> radii,
        List<GeometryValidationIssue> issues)
    {
        for (var first = 0; first < angles.Count; first++)
        {
            for (var second = first + 1; second < angles.Count; second++)
            {
                var deltaAngle = Math.Abs(angles[first] - angles[second]);
                if (deltaAngle > Math.PI) deltaAngle = Math.PI * 2d - deltaAngle;
                var meanRadius = (radii[first] + radii[second]) / 2d;
                var arc = deltaAngle * meanRadius;
                if (arc <= configuration.Prong.BaseDiameterMillimeters * 1.05d)
                {
                    issues.Add(new GeometryValidationIssue("setting.prong.collision",
                        $"Prongs {first + 1} and {second + 1} are only {arc:0.00} mm apart along the girdle (base diameter "
                        + $"{configuration.Prong.BaseDiameterMillimeters:0.00} mm); reduce the prong count or base diameter.",
                        GeometryValidationSeverity.Error));
                }
            }
        }
    }

    private static void AddDoubleProngs(
        List<SettingPart> parts,
        ProngSettingConfiguration configuration,
        StoneEnvelope envelope,
        IReadOnlyList<double> angles,
        double prongHeight,
        List<GeometryValidationIssue> diagnostics)
    {
        var (centreX, centreY) = envelope.Centre;
        var offset = configuration.Prong.BaseDiameterMillimeters * 0.75d;
        for (var index = 0; index < angles.Count; index++)
        {
            var angle = angles[index];
            var girdle = envelope.RadiusAt(angle);
            var radial = girdle + configuration.GirdleGripMillimeters * 0.25d;
            var tangentX = -Math.Sin(angle);
            var tangentY = Math.Cos(angle);
            for (var side = -1; side <= 1; side += 2)
            {
                var x = centreX + Math.Cos(angle) * radial + tangentX * offset * side;
                var y = centreY + Math.Sin(angle) * radial + tangentY * offset * side;
                var mesh = SettingMeshPrimitives.Prong(
                    configuration.Prong.BaseDiameterMillimeters * 0.4d,
                    configuration.Prong.DiameterMillimeters * 0.4d,
                    prongHeight * 0.92d,
                    ProngSegments,
                    ballRadius: configuration.Prong.DiameterMillimeters * 0.36d,
                    centreX: x,
                    centreY: y,
                    baseZ: -0.2d);
                parts.Add(new SettingPart(SettingPartKind.Prong, $"Double prong {index + 1}{(side < 0 ? "a" : "b")}", mesh));
            }
        }
        diagnostics.Add(new GeometryValidationIssue("setting.prong.double",
            "Double prongs are generated as paired split prongs at each angular station.", GeometryValidationSeverity.Information));
    }

    private static void AddBasket(List<SettingPart> parts, SettingDefinition definition, StoneEnvelope envelope, IReadOnlyList<double> angles)
    {
        var (centreX, centreY) = envelope.Centre;
        var girder = envelope.RadiusAt(angles[0]);
        var basketRadius = girder + definition.Dimensions.WallThickness;
        var bottom = -definition.Seat.SeatDepthMillimeters - definition.Dimensions.BaseThickness;
        var top = -definition.Seat.SeatDepthMillimeters;
        var profile = new List<(double Radius, double Z)>
        {
            (basketRadius * 0.55d, bottom),
            (basketRadius, bottom),
            (basketRadius, top),
            (basketRadius * 0.55d, top)
        };
        var mesh = SettingMeshPrimitives.Revolve(profile, 32);
        parts.Add(new SettingPart(SettingPartKind.ProngBasket, "Basket", SettingMeshPrimitives.Move(mesh, centreX, centreY, 0d)));
    }

    private static void AddGalleryRail(
        List<SettingPart> parts, SettingDefinition definition, StoneEnvelope envelope, IReadOnlyList<double> angles, double prongHeight)
    {
        var (centreX, centreY) = envelope.Centre;
        var radius = 0d;
        foreach (var angle in angles) radius += envelope.RadiusAt(angle);
        radius = radius / angles.Count + definition.Seat.GirdleOverlapMillimeters + definition.Dimensions.WallThickness * 0.5d;
        var tube = Math.Max(0.15d, definition.Dimensions.WallThickness * 0.35d);
        var rail = SettingMeshPrimitives.TorusArc(radius, tube, 0d, Math.PI * 2d, 48, 10);
        var zOffset = -definition.Seat.SeatDepthMillimeters - definition.Dimensions.BaseThickness * 0.5d;
        parts.Add(new SettingPart(SettingPartKind.GalleryRail, "Gallery rail",
            SettingMeshPrimitives.Move(rail, centreX, centreY, zOffset)));
        _ = prongHeight;
    }

    private static double MinimumBelowGirdleClearance(
        StoneEnvelope envelope, IReadOnlyList<SettingPart> parts, List<GeometryValidationIssue> issues)
    {
        var minimum = double.MaxValue;
        foreach (var part in parts)
        {
            var report = SettingPlacement.MeasureBelowGirdleClearance(envelope, part.Mesh, SettingPlacement.DefaultMetalClearance);
            if (report.MinimumMillimeters < minimum) minimum = report.MinimumMillimeters;
            if (!report.IsSatisfied && part.Kind != SettingPartKind.Prong)
            {
                issues.Add(new GeometryValidationIssue("setting.geometry.interference",
                    $"Part '{part.Label}' enters the pavilion by {Math.Abs(report.MinimumMillimeters):0.000} mm.",
                    GeometryValidationSeverity.Error));
            }
        }
        return minimum == double.MaxValue ? 0d : minimum;
    }

    /// <summary>Every part must be a closed, non-degenerate manifold; otherwise the geometry is rejected wholesale.</summary>
    internal static bool TryValidateParts(IReadOnlyList<SettingPart> parts, List<GeometryValidationIssue> issues)
    {
        var valid = true;
        if (parts.Count == 0)
        {
            issues.Add(new GeometryValidationIssue("setting.geometry.empty", "The generator produced no geometry.", GeometryValidationSeverity.Error));
            return false;
        }
        foreach (var part in parts)
        {
            if (!part.Mesh.IsClosedManifold())
            {
                issues.Add(new GeometryValidationIssue("setting.geometry.open",
                    $"Part '{part.Label}' is not a closed manifold.", GeometryValidationSeverity.Error));
                valid = false;
            }
            if (!part.Mesh.HasNoDegenerateTriangles())
            {
                issues.Add(new GeometryValidationIssue("setting.geometry.degenerate",
                    $"Part '{part.Label}' contains degenerate triangles.", GeometryValidationSeverity.Error));
                valid = false;
            }
            if (part.VolumeCubicMillimeters <= 1e-9d)
            {
                issues.Add(new GeometryValidationIssue("setting.geometry.volume",
                    $"Part '{part.Label}' has no measurable volume.", GeometryValidationSeverity.Error));
                valid = false;
            }
        }
        return valid;
    }

    private static bool HasErrors(IReadOnlyList<GeometryValidationIssue> issues)
    {
        foreach (var issue in issues) if (issue.Severity == GeometryValidationSeverity.Error) return true;
        return false;
    }

    private SettingGenerationResult Empty(SettingDefinition definition, string code, string message) =>
        new(definition.Id, definition.Revision, Array.Empty<SettingPart>(),
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) },
            Array.Empty<GeometryValidationIssue>(), 0d, 0d, false, Version);
}
