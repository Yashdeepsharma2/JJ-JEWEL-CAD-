namespace JJ.JewelCad.Domain;

/// <summary>One stone position along a channel run (multi-stone channels and, later, pavé arrays).</summary>
public sealed record ChannelStonePosition(
    int Index,
    double CentreX,
    double CentreY,
    double CentreZ,
    double DiameterMillimeters,
    double PathDistanceMillimeters)
{
    /// <summary>Radius of the stone at each position (the channel is sized from the largest stone).</summary>
    public double RadiusMillimeters => DiameterMillimeters / 2d;
}

/// <summary>
/// Lays stones out along a channel path: a straight run, an arc of a given radius (curved channels) or a tapered run
/// where the stone size changes linearly. The layout is the single source of truth for wall placement and collision
/// checks, so the walls always follow the stones that were actually placed.
/// </summary>
public static class ChannelStoneRun
{
    public const int MaximumStones = 24;

    /// <summary>
    /// Straight run along +X. Stones are spaced centre-to-centre by (diameter + spacing) so adjacent girdles never touch.
    /// </summary>
    public static IReadOnlyList<ChannelStonePosition> Straight(
        int stoneCount, double firstDiameterMillimeters, double lastDiameterMillimeters, double spacingMillimeters, double z)
    {
        ValidateCount(stoneCount);
        if (!Guard.IsFiniteValue(spacingMillimeters) || spacingMillimeters < 0d || !Guard.IsFiniteValue(z))
            throw new DomainValidationException("Channel spacing must be finite/non-negative and elevation must be finite.");
        var diameters = Taper(stoneCount, firstDiameterMillimeters, lastDiameterMillimeters);
        var positions = new List<ChannelStonePosition>(stoneCount);
        var cursor = 0d;
        for (var index = 0; index < stoneCount; index++)
        {
            var diameter = diameters[index];
            var x = index == 0 ? 0d : cursor + diameters[index - 1] / 2d + spacingMillimeters + diameter / 2d;
            cursor = x;
            positions.Add(new ChannelStonePosition(index, x, 0d, z, diameter, x));
        }
        return Centre(positions).AsReadOnly();
    }

    /// <summary>
    /// Curved run along an arc of <paramref name="arcRadiusMillimeters"/> spanning <paramref name="arcDegrees"/>.
    /// Centre separation uses chord distance; the full end-stone envelopes must fit inside the declared arc.
    /// </summary>
    public static IReadOnlyList<ChannelStonePosition> Curved(
        int stoneCount, double firstDiameterMillimeters, double lastDiameterMillimeters,
        double spacingMillimeters, double arcRadiusMillimeters, double arcDegrees, double z)
    {
        ValidateCount(stoneCount);
        if (!Guard.IsFiniteValue(spacingMillimeters) || spacingMillimeters < 0d || !Guard.IsFiniteValue(z))
            throw new DomainValidationException("Channel spacing must be finite/non-negative and elevation must be finite.");
        if (!Guard.IsFiniteValue(arcRadiusMillimeters) || arcRadiusMillimeters <= 0d)
            throw new DomainValidationException("A curved channel requires a positive arc radius.", nameof(arcRadiusMillimeters));
        if (!Guard.IsFiniteValue(arcDegrees) || arcDegrees <= 0d || arcDegrees > 360d)
            throw new DomainValidationException("A curved channel requires an arc within (0, 360] degrees.", nameof(arcDegrees));

        var diameters = Taper(stoneCount, firstDiameterMillimeters, lastDiameterMillimeters);
        if (diameters.Any(diameter => diameter / 2d >= arcRadiusMillimeters))
            throw new DomainValidationException("Each stone radius must be smaller than the channel curvature radius.");
        var angles = new double[stoneCount];
        for (var index = 1; index < stoneCount; index++)
        {
            var requiredChord = diameters[index - 1] / 2d + spacingMillimeters + diameters[index] / 2d;
            var ratio = requiredChord / arcRadiusMillimeters / 2d;
            if (!Guard.IsFiniteValue(ratio) || ratio > 1d)
                throw new DomainValidationException("Requested stone clearance cannot fit on this channel radius.");
            angles[index] = angles[index - 1] + 2d * Math.Asin(ratio);
        }
        var startMargin = Math.Asin(diameters[0] / 2d / arcRadiusMillimeters);
        var endMargin = Math.Asin(diameters[stoneCount - 1] / 2d / arcRadiusMillimeters);
        var requiredRadians = startMargin + angles[stoneCount - 1] + endMargin;
        var spanRadians = arcDegrees * Math.PI / 180d;
        if (requiredRadians > spanRadians + 1e-9d)
            throw new DomainValidationException("Stone envelopes and clearances exceed the declared channel arc.");

        var positions = new List<ChannelStonePosition>(stoneCount);
        var startAngle = -(angles[stoneCount - 1] + endMargin - startMargin) / 2d;
        for (var index = 0; index < stoneCount; index++)
        {
            var angle = startAngle + angles[index];
            positions.Add(new ChannelStonePosition(index,
                arcRadiusMillimeters * Math.Cos(angle), arcRadiusMillimeters * Math.Sin(angle), z,
                diameters[index], angles[index] * arcRadiusMillimeters));
        }
        // Near-full circles can bring non-adjacent stones together; adjacent spacing alone is insufficient.
        for (var first = 0; first < positions.Count; first++)
            for (var second = first + 1; second < positions.Count; second++)
            {
                var dx = positions[first].CentreX - positions[second].CentreX;
                var dy = positions[first].CentreY - positions[second].CentreY;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                var required = diameters[first] / 2d + diameters[second] / 2d + spacingMillimeters;
                if (!Guard.IsFiniteValue(distance) || distance < required - 1e-9d)
                    throw new DomainValidationException("Curved channel contains overlapping or under-spaced stone envelopes.");
            }

        return Centre(positions).AsReadOnly();
    }

    /// <summary>Moves the run so its stones are centred on the origin in plan (keeps the setting centred on the stone).</summary>
    private static List<ChannelStonePosition> Centre(List<ChannelStonePosition> positions)
    {
        if (positions.Count == 0) return positions;
        double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
        foreach (var position in positions)
        {
            minX = Math.Min(minX, position.CentreX - position.RadiusMillimeters);
            maxX = Math.Max(maxX, position.CentreX + position.RadiusMillimeters);
            minY = Math.Min(minY, position.CentreY - position.RadiusMillimeters);
            maxY = Math.Max(maxY, position.CentreY + position.RadiusMillimeters);
        }
        var shiftX = (minX + maxX) / 2d;
        var shiftY = (minY + maxY) / 2d;
        var centred = new List<ChannelStonePosition>(positions.Count);
        foreach (var position in positions)
            centred.Add(position with { CentreX = position.CentreX - shiftX, CentreY = position.CentreY - shiftY });
        return centred;
    }

    private static double[] Taper(int count, double first, double last)
    {
        if (!Guard.IsFiniteValue(first) || first <= 0.2d || first > 30d)
            throw new DomainValidationException("A channel stone diameter must be within (0.2, 30] mm.", nameof(first));
        if (!Guard.IsFiniteValue(last) || last <= 0.2d || last > 30d)
            throw new DomainValidationException("A channel stone diameter must be within (0.2, 30] mm.", nameof(last));
        var diameters = new double[count];
        for (var index = 0; index < count; index++)
            diameters[index] = count == 1 ? first : first + (last - first) * index / (count - 1);
        return diameters;
    }

    private static void ValidateCount(int count)
    {
        if (count < 1 || count > MaximumStones)
            throw new DomainValidationException($"A channel run supports 1 to {MaximumStones} stones.", nameof(count));
    }
}
