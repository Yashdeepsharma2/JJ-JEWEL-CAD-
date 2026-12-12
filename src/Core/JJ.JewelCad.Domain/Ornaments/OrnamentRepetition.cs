namespace JJ.JewelCad.Domain;

/// <summary>
/// Reusable repetition and symmetry engine. Produces <see cref="OrnamentPlacement"/> descriptors only — never
/// duplicated mesh data — so a 600-link chain costs one link mesh plus 600 transforms instead of 600 meshes.
/// </summary>
public static class OrnamentRepetition
{
    public const int MaximumInstances = 4096;

    /// <summary>Evenly spaced positions along +X from the origin, rotated so each instance faces along the axis.</summary>
    public static IReadOnlyList<OrnamentPlacement> Linear(
        string componentId, int count, double pitchMillimeters, double startMillimeters = 0d, double staggerMillimeters = 0d)
    {
        ValidateCount(count);
        if (!Guard.IsFiniteValue(pitchMillimeters) || pitchMillimeters <= 0d || pitchMillimeters > 500d)
            throw new DomainValidationException("A repetition pitch must be within (0, 500] mm.", nameof(pitchMillimeters));
        if (!Guard.IsFiniteValue(startMillimeters) || !Guard.IsFiniteValue(staggerMillimeters))
            throw new DomainValidationException("Repetition origin and stagger must be finite.");
        var placements = new List<OrnamentPlacement>(count);
        for (var index = 0; index < count; index++)
        {
            var stagger = staggerMillimeters * (index % 2 == 0 ? 1d : -1d);
            placements.Add(new OrnamentPlacement(componentId, index,
                startMillimeters + index * pitchMillimeters, stagger, 0d, 0d, false));
        }
        return placements.AsReadOnly();
    }

    /// <summary>Instances evenly around a circle, each rotated to face outwards — hoops, halos, jhumka fringes.</summary>
    public static IReadOnlyList<OrnamentPlacement> Circular(
        string componentId, int count, double radiusMillimeters, double startAngleRadians = 0d)
    {
        ValidateCount(count);
        ValidateRadius(radiusMillimeters);
        var placements = new List<OrnamentPlacement>(count);
        for (var index = 0; index < count; index++)
        {
            var angle = startAngleRadians + index * Math.PI * 2d / count;
            placements.Add(new OrnamentPlacement(componentId, index,
                radiusMillimeters * Math.Cos(angle), radiusMillimeters * Math.Sin(angle), 0d, angle, false));
        }
        return placements.AsReadOnly();
    }

    /// <summary>
    /// Radial repetition: every instance sits on its own spoke from <paramref name="innerRadius"/> to
    /// <paramref name="outerRadius"/>. This is distinct from <see cref="Circular"/>: spokes are oriented along their
    /// own radius and spaced apart by length, which is how a jhumka fringe or a chandelier arm is laid out.
    /// </summary>
    public static IReadOnlyList<OrnamentPlacement> Radial(
        string componentId, int count, double innerRadiusMillimeters, double outerRadiusMillimeters, double startAngleRadians = 0d)
    {
        ValidateCount(count);
        ValidateRadius(innerRadiusMillimeters);
        ValidateRadius(outerRadiusMillimeters);
        if (outerRadiusMillimeters <= innerRadiusMillimeters)
            throw new DomainValidationException("A radial repetition requires the outer radius to exceed the inner radius.",
                nameof(outerRadiusMillimeters));
        var placements = new List<OrnamentPlacement>(count);
        var mid = (innerRadiusMillimeters + outerRadiusMillimeters) * 0.5d;
        for (var index = 0; index < count; index++)
        {
            var angle = startAngleRadians + index * Math.PI * 2d / count;
            placements.Add(new OrnamentPlacement(componentId, index,
                mid * Math.Cos(angle), mid * Math.Sin(angle), 0d, angle, false));
        }
        return placements.AsReadOnly();
    }

    /// <summary>
    /// Curve-following repetition: the caller supplies a sampled polyline and instances are spaced by arc length,
    /// each rotated to the local tangent. Used for a shaped necklace path.
    /// </summary>
    public static IReadOnlyList<OrnamentPlacement> AlongPath(
        string componentId, IReadOnlyList<OutlinePoint> path, int count)
    {
        ValidateCount(count);
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (path.Count < 2 || path.Count > MaximumInstances || path.Any(p => !Guard.IsFiniteValue(p.X) || !Guard.IsFiniteValue(p.Y)))
            throw new DomainValidationException("A path repetition requires at least two points.", nameof(path));

        var lengths = new double[path.Count - 1];
        var total = 0d;
        for (var index = 0; index < path.Count - 1; index++)
        {
            var dx = path[index + 1].X - path[index].X;
            var dy = path[index + 1].Y - path[index].Y;
            lengths[index] = Math.Sqrt(dx * dx + dy * dy);
            total += lengths[index];
        }
        if (!Guard.IsFiniteValue(total) || total <= 1e-9d)
            throw new DomainValidationException("The repetition path has zero length.", nameof(path));

        var placements = new List<OrnamentPlacement>(count);
        var step = total / count;
        var segment = 0;
        var consumed = 0d;
        for (var index = 0; index < count; index++)
        {
            var target = index * step;
            while (segment < lengths.Length - 1 && consumed + lengths[segment] < target)
            {
                consumed += lengths[segment];
                segment++;
            }
            var fraction = lengths[segment] <= 1e-12d ? 0d : (target - consumed) / lengths[segment];
            fraction = Math.Max(0d, Math.Min(1d, fraction));
            var ax = path[segment].X;
            var ay = path[segment].Y;
            var bx = path[segment + 1].X;
            var by = path[segment + 1].Y;
            var x = ax + (bx - ax) * fraction;
            var y = ay + (by - ay) * fraction;
            var angle = Math.Atan2(by - ay, bx - ax);
            placements.Add(new OrnamentPlacement(componentId, index, x, y, 0d, angle, false));
        }
        return placements.AsReadOnly();
    }

    /// <summary>
    /// Surface-based placement: a bounded grid over a rectangle with an optional height field, each instance tilted to
    /// the local normal. Used for pavé fields on a shield, a plaque or a curved plate.
    /// </summary>
    public static IReadOnlyList<OrnamentPlacement> OnSurface(
        string componentId, int columns, int rows, double spacingMillimeters,
        Func<double, double, double>? heightAt = null, Func<double, double, double>? tiltAt = null)
    {
        if (columns < 1 || rows < 1 || (long)columns * rows > MaximumInstances)
            throw new DomainValidationException($"A surface field supports 1 to {MaximumInstances} instances.", nameof(columns));
        if (!Guard.IsFiniteValue(spacingMillimeters) || spacingMillimeters <= 0d || spacingMillimeters > 200d)
            throw new DomainValidationException("A surface spacing must be within (0, 200] mm.", nameof(spacingMillimeters));

        var placements = new List<OrnamentPlacement>(columns * rows);
        var width = (columns - 1) * spacingMillimeters;
        var depth = (rows - 1) * spacingMillimeters;
        var index = 0;
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                // Brick offset on odd rows so a field never lines up into visible grooves.
                var offset = row % 2 == 0 ? 0d : spacingMillimeters * 0.5d;
                var x = column * spacingMillimeters + offset - width * 0.5d;
                var y = row * spacingMillimeters - depth * 0.5d;
                var z = heightAt?.Invoke(x, y) ?? 0d;
                var tilt = tiltAt?.Invoke(x, y) ?? 0d;
                if (!Guard.IsFiniteValue(z) || !Guard.IsFiniteValue(tilt))
                    throw new DomainValidationException("Surface callbacks must return finite positions and rotations.");
                placements.Add(new OrnamentPlacement(componentId, index++, x, y, z, tilt, false));
            }
        }
        return placements.AsReadOnly();
    }

    /// <summary>Mirrors a set of placements across the YZ plane. X and the rotation both invert.</summary>
    public static IReadOnlyList<OrnamentPlacement> Mirror(IReadOnlyList<OrnamentPlacement> placements)
    {
        if (placements is null) throw new ArgumentNullException(nameof(placements));
        var mirrored = new List<OrnamentPlacement>(placements.Count);
        foreach (var placement in placements)
        {
            mirrored.Add(placement with
            {
                XMillimeters = -placement.XMillimeters,
                RotationRadians = Math.PI - placement.RotationRadians,
                Mirrored = !placement.Mirrored
            });
        }
        return mirrored.AsReadOnly();
    }

    /// <summary>
    /// Builds a symmetric field: the original placements plus their mirror image, with global indices so the two
    /// halves never collide in the document.
    /// </summary>
    public static IReadOnlyList<OrnamentPlacement> Symmetric(IReadOnlyList<OrnamentPlacement> placements)
    {
        var mirrored = Mirror(placements);
        var combined = new List<OrnamentPlacement>(placements.Count + mirrored.Count);
        combined.AddRange(placements);
        foreach (var placement in mirrored)
            combined.Add(placement with { InstanceIndex = placement.InstanceIndex + placements.Count });
        return combined.AsReadOnly();
    }

    /// <summary>
    /// Deterministic scatter: a fixed seed means the same design always regenerates into the same layout, which the
    /// document identity checks depend on.
    /// </summary>
    public static IReadOnlyList<OrnamentPlacement> Scatter(
        string componentId, int count, double radiusMillimeters, int seed, double minimumSeparationMillimeters = 0d)
    {
        ValidateCount(count);
        ValidateRadius(radiusMillimeters);
        var random = new Random(seed);
        var accepted = new List<OrnamentPlacement>(count);
        var attempts = 0;
        while (accepted.Count < count && attempts < count * 200)
        {
            attempts++;
            var angle = random.NextDouble() * Math.PI * 2d;
            var distance = Math.Sqrt(random.NextDouble()) * radiusMillimeters;
            var x = distance * Math.Cos(angle);
            var y = distance * Math.Sin(angle);
            if (minimumSeparationMillimeters > 0d)
            {
                var clash = false;
                foreach (var existing in accepted)
                {
                    var dx = existing.XMillimeters - x;
                    var dy = existing.YMillimeters - y;
                    if (Math.Sqrt(dx * dx + dy * dy) < minimumSeparationMillimeters) { clash = true; break; }
                }
                if (clash) continue;
            }
            accepted.Add(new OrnamentPlacement(componentId, accepted.Count, x, y, 0d, random.NextDouble() * Math.PI * 2d, false));
        }
        return accepted.AsReadOnly();
    }

    /// <summary>Detects instances that overlap, which is an invalid placement rather than a cosmetic issue.</summary>
    public static IReadOnlyList<GeometryValidationIssue> FindCollisions(
        IReadOnlyList<OrnamentPlacement> placements, double instanceRadiusMillimeters)
    {
        if (placements is null) throw new ArgumentNullException(nameof(placements));
        var issues = new List<GeometryValidationIssue>();
        if (instanceRadiusMillimeters <= 0d) return issues.AsReadOnly();
        var minimum = instanceRadiusMillimeters * 2d;
        for (var a = 0; a < placements.Count; a++)
        {
            for (var b = a + 1; b < placements.Count; b++)
            {
                var dx = placements[a].XMillimeters - placements[b].XMillimeters;
                var dy = placements[a].YMillimeters - placements[b].YMillimeters;
                var dz = placements[a].ZMillimeters - placements[b].ZMillimeters;
                var distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (distance < minimum)
                {
                    issues.Add(new GeometryValidationIssue("ornament.pattern.collision",
                        $"Instances {placements[a].InstanceIndex} and {placements[b].InstanceIndex} overlap: " +
                        $"{distance:0.000} mm apart, minimum {minimum:0.000} mm.",
                        GeometryValidationSeverity.Error));
                    if (issues.Count >= 32) return issues.AsReadOnly();
                }
            }
        }
        return issues.AsReadOnly();
    }

    /// <summary>Applies one placement to a mesh: rotate about Z, then translate.</summary>
    public static SettingMesh Place(SettingMesh mesh, OrnamentPlacement placement)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        if (placement is null) throw new ArgumentNullException(nameof(placement));
        var placed = Math.Abs(placement.RotationRadians) < 1e-12d ? mesh : mesh.RotateAboutZ(placement.RotationRadians);
        return placed.Translate(placement.XMillimeters, placement.YMillimeters, placement.ZMillimeters);
    }

    /// <summary>Applies one placement to a mesh, mirroring across YZ first when the placement is mirrored.</summary>
    public static SettingMesh PlaceMirrored(SettingMesh mesh, OrnamentPlacement placement)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        if (placement is null) throw new ArgumentNullException(nameof(placement));
        var work = placement.Mirrored ? MirrorMeshX(mesh) : mesh;
        return Place(work, placement);
    }

    /// <summary>Reflects a mesh across the YZ plane and re-winds its triangles so the result stays outward-facing.</summary>
    /// <summary>
    /// Mirrors a mesh across X. This used to carry its own copy of the transform, which meant two winding-reversal
    /// rules had to be kept in step by hand; it now delegates to the single implementation in
    /// <see cref="OrnamentMeshPrimitives.MirrorX"/>. The name is kept because the repetition engine's callers use it.
    /// </summary>
    public static SettingMesh MirrorMeshX(SettingMesh mesh)
    {
        if (mesh is null) throw new ArgumentNullException(nameof(mesh));
        return OrnamentMeshPrimitives.MirrorX(mesh);
    }

    private static void ValidateCount(int count)
    {
        if (count < 1 || count > MaximumInstances)
            throw new DomainValidationException($"A repetition supports 1 to {MaximumInstances} instances.", nameof(count));
    }

    private static void ValidateRadius(double radius)
    {
        if (!Guard.IsFiniteValue(radius) || radius <= 0d || radius > 2000d)
            throw new DomainValidationException("A repetition radius must be within (0, 2000] mm.", nameof(radius));
    }
}
