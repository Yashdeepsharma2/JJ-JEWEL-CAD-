namespace JJ.JewelCad.Domain;

/// <summary>One seated stone in a pavé field, in setting coordinates.</summary>
public sealed record PaveStonePosition(
    int Row,
    int Column,
    double X,
    double Y,
    double Z,
    double DiameterMillimeters,
    double SurfaceNormalX,
    double SurfaceNormalY,
    double SurfaceNormalZ)
{
    public double RadiusMillimeters => DiameterMillimeters / 2d;
}

/// <summary>Where a bead or shared prong sits relative to its neighbouring stones.</summary>
public sealed record PaveBeadPosition(
    double X,
    double Y,
    double Z,
    double RadiusMillimeters,
    int StoneA,
    int StoneB,
    double SurfaceNormalX,
    double SurfaceNormalY,
    double SurfaceNormalZ);

/// <summary>
/// Computes a pavé field on a flat plane or a cylindrical surface. Row spacing, stone spacing, pattern rotation and
/// surface curvature all change the real 3-D positions — nothing here is a 2-D decorative pattern.
/// </summary>
public static class PaveFieldLayout
{
    public const int MaximumStones = 480;

    /// <summary>
    /// Builds the stone field. <paramref name="curvatureRadiusMillimeters"/> = 0 means flat; a positive value wraps the
    /// field around a cylinder of that radius (ring bands, bangles, curved pendants).
    /// </summary>
    public static IReadOnlyList<PaveStonePosition> Build(
        int rows, int stonesPerRow, double stoneDiameterMillimeters, double stoneSpacingMillimeters,
        double rowSpacingMillimeters, double patternRotationDegrees, double curvatureRadiusMillimeters)
    {
        if (rows < 1 || rows > 8) throw new DomainValidationException("A pavé field supports 1 to 8 rows.", nameof(rows));
        if (stonesPerRow < 1 || stonesPerRow > 60) throw new DomainValidationException("A pavé row supports 1 to 60 stones.", nameof(stonesPerRow));
        if (rows * stonesPerRow > MaximumStones)
            throw new DomainValidationException($"A pavé field is limited to {MaximumStones} stones.", nameof(rows));
        if (!Guard.IsFiniteValue(stoneDiameterMillimeters) || stoneDiameterMillimeters < 0.5d || stoneDiameterMillimeters > 6d)
            throw new DomainValidationException("Pavé stones must be within [0.5, 6] mm.", nameof(stoneDiameterMillimeters));
        if (!Guard.IsFiniteValue(stoneSpacingMillimeters) || stoneSpacingMillimeters < 0d || stoneSpacingMillimeters > 2d)
            throw new DomainValidationException("Pavé stone spacing must be within [0, 2] mm.", nameof(stoneSpacingMillimeters));
        if (!Guard.IsFiniteValue(rowSpacingMillimeters) || rowSpacingMillimeters < stoneDiameterMillimeters * 0.35d || rowSpacingMillimeters > 10d)
            throw new DomainValidationException("Pavé row spacing must be at least 0.35× the stone diameter.", nameof(rowSpacingMillimeters));
        if (!Guard.IsFiniteValue(patternRotationDegrees) || patternRotationDegrees < -180d || patternRotationDegrees > 180d)
            throw new DomainValidationException("Pattern rotation must be within ±180 degrees.", nameof(patternRotationDegrees));
        if (!Guard.IsFiniteValue(curvatureRadiusMillimeters) || curvatureRadiusMillimeters < 0d || curvatureRadiusMillimeters > 200d)
            throw new DomainValidationException("Surface curvature radius must be within [0, 200] mm.", nameof(curvatureRadiusMillimeters));

        var positions = new List<PaveStonePosition>(rows * stonesPerRow);
        var pitch = stoneDiameterMillimeters + stoneSpacingMillimeters;
        var rotation = patternRotationDegrees * Math.PI / 180d;
        var cos = Math.Cos(rotation);
        var sin = Math.Sin(rotation);
        var curved = curvatureRadiusMillimeters > 1e-6d;
        var wrap = curved ? curvatureRadiusMillimeters : 0d;

        for (var row = 0; row < rows; row++)
        {
            // Brick/offset pattern: odd rows shift by half a pitch so beads interlock instead of forming grids.
            var rowOffset = row % 2 == 1 ? pitch / 2d : 0d;
            for (var column = 0; column < stonesPerRow; column++)
            {
                var localX = (column - (stonesPerRow - 1) / 2d) * pitch + rowOffset;
                var localY = (row - (rows - 1) / 2d) * rowSpacingMillimeters;
                var rotatedX = localX * cos - localY * sin;
                var rotatedY = localX * sin + localY * cos;

                double x, y, z, nx, ny, nz;
                if (curved)
                {
                    // Wrap around a cylinder whose axis is Y: arc length along X becomes an angle.
                    var angle = rotatedX / wrap;
                    x = wrap * Math.Sin(angle);
                    z = -wrap * (1d - Math.Cos(angle));
                    y = rotatedY;
                    nx = Math.Sin(angle);
                    ny = 0d;
                    nz = Math.Cos(angle);
                }
                else
                {
                    x = rotatedX;
                    y = rotatedY;
                    z = 0d;
                    nx = 0d;
                    ny = 0d;
                    nz = 1d;
                }

                positions.Add(new PaveStonePosition(row, column, x, y, z, stoneDiameterMillimeters, nx, ny, nz));
            }
        }

        return positions.AsReadOnly();
    }

    /// <summary>
    /// Pairs every stone with its immediate neighbours and returns the bead/prong station between them. Beads sit at
    /// the midpoint of the two stones, pushed out along the surface normal by the bead radius so they sit on the surface.
    /// </summary>
    public static IReadOnlyList<PaveBeadPosition> BuildBeads(
        IReadOnlyList<PaveStonePosition> stones, double beadDiameterMillimeters, bool useBeads)
    {
        ValidateStones(stones);
        if (!useBeads || stones.Count < 2) return Array.Empty<PaveBeadPosition>();
        if (!Guard.IsFiniteValue(beadDiameterMillimeters) || beadDiameterMillimeters <= 0d)
            throw new DomainValidationException("A bead requires a positive diameter.", nameof(beadDiameterMillimeters));

        var beadRadius = beadDiameterMillimeters / 2d;
        var beads = new List<PaveBeadPosition>();
        var seen = new HashSet<long>();
        for (var first = 0; first < stones.Count; first++)
        {
            for (var second = first + 1; second < stones.Count; second++)
            {
                var a = stones[first];
                var b = stones[second];
                var dx = b.X - a.X;
                var dy = b.Y - a.Y;
                var dz = b.Z - a.Z;
                var distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                var gap = distance - a.RadiusMillimeters - b.RadiusMillimeters;
                // Only true neighbours get a bead: too far and there is no shared metal, too close and they overlap.
                if (gap > beadDiameterMillimeters * 2.2d || gap < -1e-6d) continue;

                var key = ((long)Math.Min(first, second) << 32) | (uint)Math.Max(first, second);
                if (!seen.Add(key)) continue;

                beads.Add(new PaveBeadPosition(
                    (a.X + b.X) / 2d,
                    (a.Y + b.Y) / 2d,
                    (a.Z + b.Z) / 2d + beadRadius * 0.35d,
                    beadRadius,
                    first,
                    second,
                    (a.SurfaceNormalX + b.SurfaceNormalX) / 2d,
                    (a.SurfaceNormalY + b.SurfaceNormalY) / 2d,
                    (a.SurfaceNormalZ + b.SurfaceNormalZ) / 2d));
            }
        }
        return beads.AsReadOnly();
    }

    /// <summary>Collision report: any pair of stones closer than their combined radii is a hard error.</summary>
    public static IReadOnlyList<GeometryValidationIssue> CheckStoneCollisions(
        IReadOnlyList<PaveStonePosition> stones, double minimumGapMillimeters)
    {
        ValidateStones(stones);
        ValidateGap(minimumGapMillimeters);
        var issues = new List<GeometryValidationIssue>();
        for (var first = 0; first < stones.Count; first++)
        {
            for (var second = first + 1; second < stones.Count; second++)
            {
                var a = stones[first];
                var b = stones[second];
                var distance = OutlineGeometry.Distance(a.X, a.Y, b.X, b.Y);
                var required = a.RadiusMillimeters + b.RadiusMillimeters + minimumGapMillimeters;
                if (distance < required - 1e-9d)
                {
                    issues.Add(new GeometryValidationIssue("setting.pave.collision",
                        $"Pavé stones {first + 1} and {second + 1} are {distance:0.000} mm apart; {required:0.000} mm is required "
                        + $"including a {minimumGapMillimeters:0.000} mm gap.",
                        GeometryValidationSeverity.Error));
                }
            }
        }
        return issues.AsReadOnly();
    }

    /// <summary>Checks that no bead overlaps a stone it does not serve (beads crowding an unrelated stone).</summary>
    public static IReadOnlyList<GeometryValidationIssue> CheckBeadClearance(
        IReadOnlyList<PaveStonePosition> stones, IReadOnlyList<PaveBeadPosition> beads, double minimumGapMillimeters)
    {
        ValidateStones(stones);
        ValidateGap(minimumGapMillimeters);
        if (beads is null) throw new ArgumentNullException(nameof(beads));
        if (beads.Count > MaximumStones * (MaximumStones - 1) / 2)
            throw new DomainValidationException("Pavé bead set exceeds the bounded pair budget.");
        foreach (var bead in beads)
            if (bead is null || !Guard.IsFiniteValue(bead.X) || !Guard.IsFiniteValue(bead.Y) ||
                !Guard.IsFiniteValue(bead.Z) || !Guard.IsFiniteValue(bead.RadiusMillimeters) || bead.RadiusMillimeters <= 0d ||
                bead.StoneA < 0 || bead.StoneA >= stones.Count || bead.StoneB < 0 || bead.StoneB >= stones.Count || bead.StoneA == bead.StoneB)
                throw new DomainValidationException("Pavé bead coordinates, radius and distinct neighbour indices must be valid.");
        var issues = new List<GeometryValidationIssue>();
        for (var beadIndex = 0; beadIndex < beads.Count; beadIndex++)
        {
            var bead = beads[beadIndex];
            for (var stoneIndex = 0; stoneIndex < stones.Count; stoneIndex++)
            {
                if (stoneIndex == bead.StoneA || stoneIndex == bead.StoneB) continue;
                var stone = stones[stoneIndex];
                var distance = OutlineGeometry.Distance(bead.X, bead.Y, stone.X, stone.Y);
                var required = bead.RadiusMillimeters + stone.RadiusMillimeters + minimumGapMillimeters;
                if (distance < required - 1e-9d)
                {
                    issues.Add(new GeometryValidationIssue("setting.pave.bead_collision",
                        $"Bead {beadIndex + 1} overlaps stone {stoneIndex + 1} by {(required - distance):0.000} mm.",
                        GeometryValidationSeverity.Error));
                }
            }
        }
        return issues.AsReadOnly();
    }

    private static void ValidateGap(double minimumGapMillimeters)
    {
        if (!Guard.IsFiniteValue(minimumGapMillimeters) || minimumGapMillimeters < 0d)
            throw new DomainValidationException("Pavé minimum clearance must be finite and non-negative.");
    }

    private static void ValidateStones(IReadOnlyList<PaveStonePosition> stones)
    {
        if (stones is null) throw new ArgumentNullException(nameof(stones));
        if (stones.Count > MaximumStones)
            throw new DomainValidationException("Pavé stone set exceeds the bounded layout budget.");
        foreach (var stone in stones)
            if (stone is null || !Guard.IsFiniteValue(stone.X) || !Guard.IsFiniteValue(stone.Y) || !Guard.IsFiniteValue(stone.Z) ||
                !Guard.IsFiniteValue(stone.DiameterMillimeters) || stone.DiameterMillimeters <= 0d || stone.DiameterMillimeters > 6d ||
                !Guard.IsFiniteValue(stone.SurfaceNormalX) || !Guard.IsFiniteValue(stone.SurfaceNormalY) || !Guard.IsFiniteValue(stone.SurfaceNormalZ) ||
                Math.Abs(stone.SurfaceNormalX * stone.SurfaceNormalX + stone.SurfaceNormalY * stone.SurfaceNormalY + stone.SurfaceNormalZ * stone.SurfaceNormalZ - 1d) > 1e-6d)
                throw new DomainValidationException("Pavé stones require finite coordinates, unit table-direction normals and diameters in (0, 6] mm.");
    }

}
