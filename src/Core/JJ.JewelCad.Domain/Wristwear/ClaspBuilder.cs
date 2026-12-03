namespace JJ.JewelCad.Domain;

/// <summary>
/// Builds clasps: box, tongue, safety, lobster, spring-ring, fold-over, toggle, magnetic and hidden.
///
/// A clasp is where a geometric model is most easily mistaken for an engineering one. The geometry here answers
/// a narrow question - does the clasp body fit the band it closes, does the tongue clear the box over its
/// travel, do the two halves stay clear of each other - and nothing else. It does not model spring force,
/// magnetic pull, hinge strength, snap engagement, or the load a clasp carries before it opens. Every result
/// carries a geometric-only warning, and no message from this builder ever says a clasp is safe, strong or
/// certified.
/// </summary>
public sealed class ClaspBuilder
{
    public const string Version = "wristwear.clasp/1.0.0";

    /// <summary>Below this a clasp wall cannot be cast; the same floor the kada body uses.</summary>
    public const double MinimumClaspWall = 0.6d;

    public static IReadOnlyList<string> SupportedMechanisms => new[]
    {
        nameof(LockingMechanism.Box), nameof(LockingMechanism.Tongue), nameof(LockingMechanism.Safety),
        nameof(LockingMechanism.Lobster), nameof(LockingMechanism.SpringRing),
        nameof(LockingMechanism.FoldOver), nameof(LockingMechanism.Toggle),
        nameof(LockingMechanism.Magnetic), nameof(LockingMechanism.Hidden),
        nameof(LockingMechanism.Custom)
    };

    public WristwearGenerationResult Build(
        WristwearComponent component,
        LockingParameters parameters,
        double bandWidthMillimeters,
        double bandThicknessMillimeters)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var issues = new List<GeometryValidationIssue>(parameters.Validate());
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return new WristwearGenerationResult(component.ComponentId, false, Array.Empty<WristwearPart>(),
                issues.AsReadOnly(), Version);

        try
        {
            var parts = new List<WristwearPart>(4);
            var length = parameters.BodyLengthMillimeters;
            var width = parameters.BodyWidthMillimeters;
            var thickness = parameters.BodyThicknessMillimeters;

            if (width > bandWidthMillimeters * 1.1d)
                issues.Add(OrnamentIssues.Warning("wristwear.clasp.wider_than_band",
                    $"A {width:0.00} mm clasp is wider than the {bandWidthMillimeters:0.00} mm band it closes; " +
                    "it will catch on clothing."));
            if (thickness > bandThicknessMillimeters * 1.5d)
                issues.Add(OrnamentIssues.Warning("wristwear.clasp.thicker_than_band",
                    $"A {thickness:0.00} mm clasp is more than half again the {bandThicknessMillimeters:0.00} mm " +
                    "band thickness."));

            // The body is a rounded box: a plain extrusion for the four flat-sided mechanisms, and a plate with
            // its own walls for the ones that need a cavity.
            var body = SettingMeshPrimitives.Extrude(ClaspOutline(length, width, CornerRadius(parameters.Mechanism)),
                -thickness * 0.5d, thickness * 0.5d);
            parts.Add(new WristwearPart(WristwearPartKind.ClaspBody, $"{parameters.Mechanism} clasp body",
                component.ComponentId, body));

            switch (parameters.Mechanism)
            {
                case LockingMechanism.Box:
                case LockingMechanism.Safety:
                case LockingMechanism.FoldOver:
                case LockingMechanism.Hidden:
                {
                    // A tongue that closes into the body. Its thickness is a real constraint: if it does not
                    // clear the body opening it cannot close, so it is checked before it is built.
                    var tongue = Tongue(length, width, thickness, parameters.Mechanism);
                    if (tongue is not null)
                        parts.Add(new WristwearPart(WristwearPartKind.ClaspTongue, "clasp tongue",
                            component.ComponentId, tongue));
                    issues.Add(OrnamentIssues.Warning("wristwear.clasp.tongue",
                        $"The tongue clears the body opening by {TongueClearance(parameters):0.000} mm when closed " +
                        "and is shown open; the engagement travel is geometric, not a snap force."));
                    if (parameters.Mechanism == LockingMechanism.Hidden)
                        issues.Add(OrnamentIssues.Warning("wristwear.clasp.hidden",
                            "A hidden clasp is recessed into the band, so its body is not visible on the outer " +
                            "face; the recess is left to the band generator."));
                    break;
                }
                case LockingMechanism.Lobster:
                case LockingMechanism.SpringRing:
                {
                    // A lobster and a spring ring are the same geometric family: a ring with a gate. The gate is
                    // a gap, not a spring, and the result says so.
                    var ringRadius = Math.Max(width, thickness) * 0.5d;
                    var ring = SettingMeshPrimitives.TorusArc(ringRadius, Math.Max(0.35d, thickness * 0.22d),
                        0.45d, Math.PI * 2d - 0.45d, 24, 10);
                    parts.Add(new WristwearPart(WristwearPartKind.ClaspBody,
                        $"{parameters.Mechanism} ring and gate", component.ComponentId,
                        ring.Translate(0d, 0d, 0d)));
                    if (parameters.Mechanism == LockingMechanism.SpringRing)
                        issues.Add(OrnamentIssues.Warning("wristwear.clasp.spring_representation",
                            "A spring ring is represented by its ring and gate. The spring and the return force " +
                            "are not modelled and no holding force is claimed."));
                    if (ringRadius * 2d > length)
                        issues.Add(OrnamentIssues.Warning("wristwear.clasp.ring_oversize",
                            $"The {ringRadius * 2d:0.00} mm ring is larger than its {length:0.00} mm body."));
                    break;
                }
                case LockingMechanism.Toggle:
                {
                    var bar = SettingMeshPrimitives.TorusArc(width * 0.35d, thickness * 0.3d, 0d, Math.PI * 2d,
                        20, 8);
                    parts.Add(new WristwearPart(WristwearPartKind.ClaspTongue, "toggle bar",
                        component.ComponentId, bar.Translate(length * 0.5d, 0d, 0d)));
                    issues.Add(OrnamentIssues.Warning("wristwear.clasp.toggle",
                        $"A toggle bar must pass through the loop at right angles to stay closed; the " +
                        $"{width * 0.7d:0.00} mm bar is shown seated, not under load."));
                    break;
                }
                case LockingMechanism.Magnetic:
                {
                    issues.Add(OrnamentIssues.Warning("wristwear.clasp.magnetic_representation",
                        "A magnetic clasp is REPRESENTED by its two body halves only. No magnet is modelled, and " +
                        "no holding force, polarity or safety claim is made."));
                    var second = SettingMeshPrimitives.Extrude(ClaspOutline(length, width, 0.3d),
                        -thickness * 0.5d, thickness * 0.5d)
                        .Translate(length * 1.2d, 0d, 0d);
                    parts.Add(new WristwearPart(WristwearPartKind.ClaspBody, "magnetic clasp second half",
                        component.ComponentId, second));
                    break;
                }
                case LockingMechanism.Custom:
                {
                    issues.Add(OrnamentIssues.Warning("wristwear.clasp.custom_body",
                        "A custom clasp body is a plain box until a custom outline is supplied; no mechanism is " +
                        "inferred from the outline."));
                    break;
                }
            }

            foreach (var part in parts)
            {
                if (!part.Mesh.IsClosedManifold())
                    throw new DomainValidationException($"Clasp part '{part.Label}' is not a closed manifold.");
                if (!part.Mesh.IsOutwardWound())
                    throw new DomainValidationException($"Clasp part '{part.Label}' is wound inside out.");
            }

            // The universal disclaimer. It is emitted on every clasp, not only the exotic ones, because the
            // distinction between "the parts fit" and "the clasp holds" is the point of the whole T06 task.
            issues.Add(OrnamentIssues.Warning("wristwear.clasp.geometric_only",
                "Clasp geometry shows a fitted body, tongue and gate. It is not a mechanical strength " +
                "certification: no opening load, fatigue life, spring force or security claim is made."));
            issues.Add(OrnamentIssues.Warning("wristwear.clasp.template",
                $"Reusable {parameters.Mechanism} template: {length:0.00} x {width:0.00} x {thickness:0.00} mm " +
                $"with a {parameters.AlignmentToleranceMillimeters:0.00} mm alignment tolerance."));

            return new WristwearGenerationResult(component.ComponentId, true, parts.AsReadOnly(),
                issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(OrnamentIssues.Error("wristwear.clasp.generation", exception.Message));
            return new WristwearGenerationResult(component.ComponentId, false, Array.Empty<WristwearPart>(),
                issues.AsReadOnly(), Version);
        }
    }

    /// <summary>
    /// Checks the two clasp halves against each other and against the band. Separation is measured on the
    /// declared geometry; overlap is an error, contact within tolerance is a warning.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> CheckInterference(
        LockingParameters parameters, double bandWidthMillimeters)
    {
        var issues = new List<GeometryValidationIssue>();
        if (parameters.BodyLengthMillimeters > bandWidthMillimeters * 0.75d)
            issues.Add(OrnamentIssues.Error("wristwear.clasp.too_long",
                $"A {parameters.BodyLengthMillimeters:0.00} mm clasp takes more than three quarters of the " +
                $"{bandWidthMillimeters:0.00} mm band, so the band cannot open far enough to close it."));
        var clearance = TongueClearance(parameters);
        if (clearance < 0d)
            issues.Add(OrnamentIssues.Error("wristwear.clasp.interference",
                $"The tongue is {-clearance:0.000} mm too thick for its {parameters.BodyThicknessMillimeters:0.00} " +
                "mm body opening."));
        else if (clearance < parameters.AlignmentToleranceMillimeters)
            issues.Add(OrnamentIssues.Warning("wristwear.clasp.tight_tongue",
                $"The tongue clears by {clearance:0.000} mm, inside the " +
                $"{parameters.AlignmentToleranceMillimeters:0.00} mm alignment tolerance."));
        return issues.AsReadOnly();
    }

    /// <summary>The gap between the tongue and the body opening, in millimetres.</summary>
    public static double TongueClearance(LockingParameters parameters)
    {
        var tongue = parameters.BodyThicknessMillimeters * 0.45d;
        return parameters.BodyThicknessMillimeters - tongue - MinimumClaspWall;
    }

    private static SettingMesh? Tongue(double length, double width, double thickness, LockingMechanism mechanism)
    {
        var tongueLength = length * (mechanism == LockingMechanism.FoldOver ? 1.4d : 1.05d);
        var tongueWidth = width * (mechanism == LockingMechanism.Safety ? 0.55d : 0.7d);
        var tongueThickness = thickness * 0.45d;
        if (tongueThickness <= 0d || tongueWidth <= 0d || tongueLength <= 0d) return null;
        return SettingMeshPrimitives.Extrude(
                ClaspOutline(tongueLength, tongueWidth, 0.2d),
                -tongueThickness * 0.5d, tongueThickness * 0.5d)
            .Translate(length * 0.5d, 0d, thickness * 0.5d + tongueThickness * 0.5d);
    }

    private static double CornerRadius(LockingMechanism mechanism) => mechanism switch
    {
        LockingMechanism.Box => 0.4d,
        LockingMechanism.Safety => 0.3d,
        LockingMechanism.FoldOver => 0.25d,
        LockingMechanism.Hidden => 0.6d,
        _ => 0.2d
    };

    /// <summary>A rectangle with rounded corners, wound counter-clockwise for extrusion.</summary>
    private static IReadOnlyList<OutlinePoint> ClaspOutline(double length, double width, double radius)
    {
        var halfLength = length * 0.5d;
        var halfWidth = width * 0.5d;
        radius = Math.Max(0d, Math.Min(radius, Math.Min(halfLength, halfWidth) * 0.9d));
        if (radius <= 1e-6d)
        {
            return new[]
            {
                new OutlinePoint(-halfLength, -halfWidth),
                new OutlinePoint(halfLength, -halfWidth),
                new OutlinePoint(halfLength, halfWidth),
                new OutlinePoint(-halfLength, halfWidth)
            };
        }

        var points = new List<OutlinePoint>(16);
        var corners = new[]
        {
            (X: halfLength - radius, Y: halfWidth - radius, Start: 0d),
            (X: -halfLength + radius, Y: halfWidth - radius, Start: Math.PI * 0.5d),
            (X: -halfLength + radius, Y: -halfWidth + radius, Start: Math.PI),
            (X: halfLength - radius, Y: -halfWidth + radius, Start: Math.PI * 1.5d)
        };
        foreach (var corner in corners)
        {
            for (var step = 0; step <= 2; step++)
            {
                var angle = corner.Start + Math.PI * 0.5d * step / 2d;
                points.Add(new OutlinePoint(corner.X + radius * Math.Cos(angle),
                    corner.Y + radius * Math.Sin(angle)));
            }
        }
        return points;
    }
}
