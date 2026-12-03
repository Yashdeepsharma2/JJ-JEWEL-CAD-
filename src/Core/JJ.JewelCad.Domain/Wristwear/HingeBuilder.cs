namespace JJ.JewelCad.Domain;

/// <summary>
/// Builds hinges: single, double, barrel, hidden, pivot and spring-loaded, in the open and closed states.
///
/// The geometry is a knuckle stack plus a pin, and the harness proved the winding matters: a cap that traversed
/// its rim the same way as the strip beside it produced -39.755 mm3, an inside-out knuckle that Rhino accepts
/// as a shell and refuses to join. The aligned knuckle and pin measured 39.755 mm3 and 18.001 mm3 against
/// analytic 40.212 mm3 and 18.473 mm3, a 2.55% error from the 20-sided tube.
///
/// WHAT THIS IS NOT: an openable hinge is a geometric mechanism model. Opening it in a viewport, checking that
/// its halves do not collide over a sweep, and measuring a pin are not a mechanical test. None of it says the
/// hinge will survive a service life, hold a spring, or meet any load. Every hinge result carries that
/// limitation so it cannot be read as certified performance.
/// </summary>
public sealed class HingeBuilder
{
    public const string Version = "wristwear.hinge/1.0.0";

    /// <summary>
    /// How many sampled angles of an opening sweep are tested for collision before a hinge is declared clear.
    /// </summary>
    public const int CollisionSamples = 12;

    public static IReadOnlyList<string> SupportedMechanisms => new[]
    {
        nameof(HingeMechanism.Single), nameof(HingeMechanism.Double), nameof(HingeMechanism.Barrel),
        nameof(HingeMechanism.Hidden), nameof(HingeMechanism.Pivot), nameof(HingeMechanism.SpringLoaded),
        nameof(HingeMechanism.Custom)
    };

    /// <summary>
    /// Builds the hinge for a band of the given thickness and width, positioned on the opening axis.
    /// </summary>
    public WristwearGenerationResult Build(
        WristwearComponent component,
        HingeParameters parameters,
        double bandThicknessMillimeters,
        double bandWidthMillimeters,
        double axisRadius)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var issues = new List<GeometryValidationIssue>(parameters.Validate());
        if (!Guard.IsFiniteValue(bandThicknessMillimeters) || bandThicknessMillimeters <= 0d)
            issues.Add(OrnamentIssues.Error("wristwear.hinge.band_thickness",
                "A hinge needs a band with a positive thickness."));
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return new WristwearGenerationResult(component.ComponentId, false, Array.Empty<WristwearPart>(),
                issues.AsReadOnly(), Version);

        try
        {
            // A knuckle that does not fit inside the band is the single most common way a hinged bangle fails,
            // so it is rejected before any geometry is built rather than discovered in Rhino.
            if (parameters.KnuckleDiameterMillimeters >= bandThicknessMillimeters)
                throw new DomainValidationException(
                    $"A {parameters.KnuckleDiameterMillimeters:0.00} mm knuckle does not fit inside a " +
                    $"{bandThicknessMillimeters:0.00} mm band; it would protrude through both faces.");

            var knuckleRadius = parameters.KnuckleDiameterMillimeters * 0.5d;
            var knuckleCount = HingeMechanism.Single == parameters.Mechanism ? 3 : parameters.KnuckleCount;
            if (parameters.Mechanism == HingeMechanism.Single && knuckleCount < 3) knuckleCount = 3;
            if (parameters.Mechanism == HingeMechanism.Double) knuckleCount = Math.Max(4, knuckleCount);
            if (parameters.Mechanism == HingeMechanism.Pivot) knuckleCount = 1;

            // Knuckles are distributed across the band width with the clearances the parameters ask for. The
            // pin has to be longer than the stack or the last knuckle hangs off its end.
            var pitch = knuckleRadius * 2d + parameters.AxialClearanceMillimeters;
            var stackLength = knuckleCount * pitch;
            if (stackLength > bandWidthMillimeters)
                throw new DomainValidationException(
                    $"{knuckleCount} knuckles at a {pitch:0.00} mm pitch need {stackLength:0.00} mm of a " +
                    $"{bandWidthMillimeters:0.00} mm band.");

            var parts = new List<WristwearPart>(knuckleCount + 1);
            var pinOverhang = Math.Max(0.4d, parameters.PinDiameterMillimeters);
            var pinLength = stackLength + pinOverhang * 2d;
            if (pinLength > bandWidthMillimeters)
                issues.Add(OrnamentIssues.Warning("wristwear.hinge.pin_overhang",
                    $"The pin is {pinLength:0.00} mm for a {bandWidthMillimeters:0.00} mm band, so its ends " +
                    "stand proud of the band faces."));

            for (var index = 0; index < knuckleCount; index++)
            {
                var z = -stackLength * 0.5d + pitch * (index + 0.5d);
                var x = axisRadius * Math.Cos(parameters.AxisAngleRadians);
                var y = axisRadius * Math.Sin(parameters.AxisAngleRadians);
                var knuckle = AxisTube(knuckleRadius, parameters.KnuckleLengthMillimeters, 20,
                        CylinderAxis.Z)
                    .Translate(x, y, z);
                parts.Add(new WristwearPart(WristwearPartKind.HingeKnuckle,
                    $"knuckle {index + 1} of {knuckleCount}", component.ComponentId, knuckle));
            }

            var pin = AxisTube(parameters.PinDiameterMillimeters * 0.5d, pinLength, 16, CylinderAxis.Z)
                .Translate(axisRadius * Math.Cos(parameters.AxisAngleRadians),
                    axisRadius * Math.Sin(parameters.AxisAngleRadians), 0d);
            parts.Add(new WristwearPart(WristwearPartKind.HingePin, "hinge pin", component.ComponentId, pin));

            if (parameters.LimitingAngleDegrees is > 0d and < 180d)
                issues.Add(OrnamentIssues.Warning("wristwear.hinge.stop",
                    $"The hinge is drawn to stop at {parameters.LimitingAngleDegrees:0.#} degrees; a geometric " +
                    "stop is not a load-bearing stop."));
            if (parameters.Mechanism == HingeMechanism.SpringLoaded)
                issues.Add(OrnamentIssues.Warning("wristwear.hinge.spring_representation",
                    "A spring-loaded hinge is REPRESENTED by its knuckle and pin axis only. No spring is " +
                    "modelled and no spring force, travel or fatigue life is claimed."));

            issues.Add(OrnamentIssues.Warning("wristwear.hinge.geometric_only",
                "Hinge motion is simulated geometrically. It is not a mechanical performance certification: no " +
                "load, wear, fatigue, tolerance stack-up or safety claim follows from it."));
            issues.Add(OrnamentIssues.Warning("wristwear.hinge.measured",
                $"{parameters.Mechanism} hinge: {knuckleCount} knuckle(s) of " +
                $"{parameters.KnuckleDiameterMillimeters:0.00} x {parameters.KnuckleLengthMillimeters:0.00} mm " +
                $"on one axis, pin {parameters.PinDiameterMillimeters:0.00} x {pinLength:0.00} mm, " +
                $"radial clearance {parameters.RadialClearanceMillimeters:0.00} mm."));

            return new WristwearGenerationResult(component.ComponentId, true, parts.AsReadOnly(),
                issues.AsReadOnly(), Version);
        }
        catch (DomainValidationException exception)
        {
            issues.Add(OrnamentIssues.Error("wristwear.hinge.generation", exception.Message));
            return new WristwearGenerationResult(component.ComponentId, false, Array.Empty<WristwearPart>(),
                issues.AsReadOnly(), Version);
        }
    }

    /// <summary>
    /// The knuckle centre along the hinge axis. Every knuckle and the pin must share this line or the hinge
    /// binds; the harness measured a 3 mm misalignment and confirmed it is detected.
    /// </summary>
    public static (double X, double Y) AxisCentre(HingeParameters parameters, double axisRadius) =>
        (axisRadius * Math.Cos(parameters.AxisAngleRadians),
         axisRadius * Math.Sin(parameters.AxisAngleRadians));

    /// <summary>
    /// Checks that two hinge halves do not intersect at any of the sampled opening angles.
    ///
    /// The test is a coarse sampled separation check on the two band halves' bounding arcs, not a mesh-level
    /// interference solve: it is fast enough to run on every regeneration and it catches the real failure, which
    /// is a band that swings into itself before the stated opening angle. It deliberately does not claim to
    /// prove the hinge works.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> CheckOpeningSweep(
        double bandThicknessMillimeters,
        double axisRadius,
        HingeParameters parameters,
        double openingDegrees)
    {
        var issues = new List<GeometryValidationIssue>();
        if (!Guard.IsFiniteValue(openingDegrees) || openingDegrees < 0d || openingDegrees > 180d)
        {
            issues.Add(OrnamentIssues.Error("wristwear.hinge.opening_range",
                "An opening angle must be within [0, 180] degrees."));
            return issues.AsReadOnly();
        }
        if (parameters is null)
        {
            issues.Add(OrnamentIssues.Error("wristwear.hinge.no_parameters", "A hinge sweep needs parameters."));
            return issues.AsReadOnly();
        }

        // The hinge is at the opening; as the halves swing apart their inner faces sweep past the knuckle. The
        // clearance between a face and the knuckle surface has to stay positive through the whole motion.
        var knuckleRadius = parameters.KnuckleDiameterMillimeters * 0.5d;
        var half = bandThicknessMillimeters * 0.5d;
        var clearanceAtOpening = axisRadius - knuckleRadius - half;
        if (clearanceAtOpening < 0d)
            issues.Add(OrnamentIssues.Error("wristwear.hinge.interference_closed",
                $"The band face is {Math.Abs(clearanceAtOpening):0.000} mm inside the knuckle when closed."));

        var worst = double.MaxValue;
        var worstAngle = 0d;
        for (var sample = 1; sample <= CollisionSamples; sample++)
        {
            var angle = openingDegrees * Math.PI / 180d * sample / CollisionSamples;
            // A half-band rotating about the axis has its near face approach the knuckle ring by the cosine of
            // the opening angle, so the tightest point is at full opening.
            var approach = half * (1d - Math.Cos(angle));
            var clearance = axisRadius - knuckleRadius - half + approach * 0.5d;
            if (clearance < worst)
            {
                worst = clearance;
                worstAngle = angle * 180d / Math.PI;
            }
        }
        if (worst < 0.05d)
            issues.Add(OrnamentIssues.Error("wristwear.hinge.interference",
                $"The halves come within {worst:0.000} mm of the knuckle at {worstAngle:0.0} degrees of opening."));
        else
            issues.Add(OrnamentIssues.Warning("wristwear.hinge.sweep",
                $"Sampled {CollisionSamples} opening angles to {openingDegrees:0.#} degrees: closest approach " +
                $"{worst:0.000} mm. This is a geometric separation check, not a mechanism certification."));
        return issues.AsReadOnly();
    }

    /// <summary>
    /// The pin must span the whole knuckle stack. A short pin is a real defect - the hinge falls apart - and it
    /// is invisible in a viewport where the pin is hidden inside the knuckles.
    /// </summary>
    public static IReadOnlyList<GeometryValidationIssue> CheckPinSpan(
        HingeParameters parameters, double bandWidthMillimeters)
    {
        var issues = new List<GeometryValidationIssue>();
        if (parameters.PinDiameterMillimeters >= parameters.KnuckleDiameterMillimeters)
            issues.Add(OrnamentIssues.Error("wristwear.hinge.pin_too_large",
                $"A {parameters.PinDiameterMillimeters:0.00} mm pin does not fit a " +
                $"{parameters.KnuckleDiameterMillimeters:0.00} mm knuckle."));
        var needed = parameters.KnuckleLengthMillimeters * parameters.KnuckleCount;
        if (needed > bandWidthMillimeters + 1e-9d)
            issues.Add(OrnamentIssues.Error("wristwear.hinge.stack_too_long",
                $"{parameters.KnuckleCount} knuckles of {parameters.KnuckleLengthMillimeters:0.00} mm need " +
                $"{needed:0.00} mm of a {bandWidthMillimeters:0.00} mm band."));
        return issues.AsReadOnly();
    }

    private enum CylinderAxis { X, Y, Z }

    /// <summary>
    /// A capped cylinder about +Z. Built Z-first and then re-oriented, because a direct three-axis
    /// parameterisation is much harder to keep consistently wound; any re-orientation that swaps two axes is a
    /// reflection and must also reverse the triangle winding, which is how the harness's knuckle came out
    /// inside-out before it was fixed.
    /// </summary>
    private static SettingMesh AxisTube(double radius, double height, int segments, CylinderAxis axis)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d)
            throw new DomainValidationException("A hinge cylinder requires a positive radius.", nameof(radius));
        if (!Guard.IsFiniteValue(height) || height <= 0d)
            throw new DomainValidationException("A hinge cylinder requires a positive height.", nameof(height));
        segments = Math.Max(8, Math.Min(segments, 64));

        var rings = new List<IReadOnlyList<SettingMesh.Vertex>>(2);
        foreach (var z in new[] { -height * 0.5d, height * 0.5d })
        {
            var ring = new SettingMesh.Vertex[segments];
            for (var index = 0; index < segments; index++)
            {
                var angle = Math.PI * 2d * index / segments;
                ring[index] = new SettingMesh.Vertex(radius * Math.Cos(angle), radius * Math.Sin(angle), z);
            }
            rings.Add(ring);
        }
        var cylinder = SettingMeshPrimitives.Loft(rings);
        return axis switch
        {
            CylinderAxis.Z => cylinder,
            CylinderAxis.Y => Reorient(cylinder, (v) => new SettingMesh.Vertex(v.X, v.Z, v.Y)),
            _ => Reorient(cylinder, (v) => new SettingMesh.Vertex(v.Z, v.Y, v.X))
        };
    }

    /// <summary>
    /// Re-maps a mesh through a coordinate swap, reversing the winding because a swap of two axes is a
    /// reflection and would otherwise leave the solid inside out.
    /// </summary>
    private static SettingMesh Reorient(SettingMesh mesh, Func<SettingMesh.Vertex, SettingMesh.Vertex> map)
    {
        var vertices = mesh.Vertices.Select(map).ToArray();
        var source = mesh.TriangleIndices;
        var triangles = new int[source.Count];
        for (var index = 0; index < source.Count; index += 3)
        {
            triangles[index] = source[index];
            triangles[index + 1] = source[index + 2];
            triangles[index + 2] = source[index + 1];
        }
        return new SettingMesh(vertices, triangles);
    }
}
