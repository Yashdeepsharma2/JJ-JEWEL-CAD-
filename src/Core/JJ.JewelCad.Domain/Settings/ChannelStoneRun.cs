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
    /// Stones are kept apart by real arc length, not chord length.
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
        var positions = new List<ChannelStonePosition>(stoneCount);
        var travelled = 0d;
        var spanRadians = arcDegrees * Math.PI / 180d;
        var startAngle = -spanRadians / 2d;
        for (var index = 0; index < stoneCount; index++)
        {
            var diameter = diameters[index];
            if (index > 0) travelled += diameters[index - 1] / 2d + spacingMillimeters + diameter / 2d;
            var angle = startAngle + travelled / arcRadiusMillimeters;
            positions.Add(new ChannelStonePosition(index,
                arcRadiusMillimeters * Math.Cos(angle), arcRadiusMillimeters * Math.Sin(angle), z, diameter, travelled));
        }

        // Reject a layout that runs past the declared arc: the metal would not follow the stones.
        var requiredRadians = travelled / arcRadiusMillimeters;
        if (requiredRadians > spanRadians + 1e-9d)
            throw new DomainValidationException(
                $"The stone run needs {requiredRadians * 180d / Math.PI:0.0}° of arc but the channel declares {arcDegrees:0.0}°.",
                nameof(arcDegrees));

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
