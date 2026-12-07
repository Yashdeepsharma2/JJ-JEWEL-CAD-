namespace JJ.JewelCad.Domain;

/// <summary>
/// The exact stone a setting is built around. The generator never guesses diameters: it reads the outline,
/// girdle plane, pavilion depth and total height from this snapshot of a real <see cref="GemstoneDefinition"/>.
/// The snapshot is stored (not just an ID) so a setting can still be validated and regenerated when the
/// catalogue entry is missing, and so <see cref="DiffersFrom"/> can detect a stale setting.
/// </summary>
public sealed record SettingStoneReference
{
    public const int MinimumOutlinePoints = 8;
    public const int MaximumOutlinePoints = 512;

    public SettingStoneReference(
        string gemstoneId,
        string displayName,
        GemstoneShape shape,
        GemstoneCut cut,
        double lengthMillimeters,
        double widthMillimeters,
        double heightMillimeters,
        double girdleHeightMillimeters,
        double pavilionDepthMillimeters,
        IReadOnlyList<OutlinePoint> outline,
        string stoneSignature)
        : this(gemstoneId, displayName, shape, cut, lengthMillimeters, widthMillimeters, heightMillimeters,
               girdleHeightMillimeters, pavilionDepthMillimeters, outline, stoneSignature, computeSignature: true)
    {
    }

    /// <summary>Core constructor; <paramref name="computeSignature"/> false keeps a signature across a pure translation.</summary>
    internal SettingStoneReference(
        string gemstoneId,
        string displayName,
        GemstoneShape shape,
        GemstoneCut cut,
        double lengthMillimeters,
        double widthMillimeters,
        double heightMillimeters,
        double girdleHeightMillimeters,
        double pavilionDepthMillimeters,
        IReadOnlyList<OutlinePoint> outline,
        string stoneSignature,
        bool computeSignature)
    {
        if ((gemstoneId is null || string.IsNullOrWhiteSpace(gemstoneId)))
            throw new DomainValidationException("A setting must reference a gemstone id.", nameof(gemstoneId));
        GemstoneId = gemstoneId.Trim();
        DisplayName = (displayName is null || string.IsNullOrWhiteSpace(displayName)) ? "Gemstone" : displayName.Trim();
        Shape = shape;
        Cut = cut;
        ProngDimensions.GuardRange(lengthMillimeters, 0.2d, 80d, nameof(lengthMillimeters), "stone length");
        ProngDimensions.GuardRange(widthMillimeters, 0.2d, 80d, nameof(widthMillimeters), "stone width");
        ProngDimensions.GuardRange(heightMillimeters, 0.1d, 80d, nameof(heightMillimeters), "stone height");
        ProngDimensions.GuardRange(girdleHeightMillimeters, 0d, 40d, nameof(girdleHeightMillimeters), "stone girdle height", allowZero: true);
        ProngDimensions.GuardRange(pavilionDepthMillimeters, 0d, 60d, nameof(pavilionDepthMillimeters), "stone pavilion depth", allowZero: true);
        if (outline is null || outline.Count < MinimumOutlinePoints || outline.Count > MaximumOutlinePoints)
            throw new DomainValidationException(
                $"A setting stone outline requires {MinimumOutlinePoints}–{MaximumOutlinePoints} points.", nameof(outline));
        LengthMillimeters = lengthMillimeters;
        WidthMillimeters = widthMillimeters;
        HeightMillimeters = heightMillimeters;
        GirdleHeightMillimeters = girdleHeightMillimeters;
        PavilionDepthMillimeters = pavilionDepthMillimeters;
        Outline = OutlineGeometry.ValidateClosed(outline, nameof(outline));
        StoneSignature = computeSignature
            ? StoneSignatureBuilder.Build(shape, cut, lengthMillimeters, widthMillimeters, heightMillimeters, Outline)
            : stoneSignature;
    }

    public string GemstoneId { get; }
    public string DisplayName { get; }
    public GemstoneShape Shape { get; }
    public GemstoneCut Cut { get; }

    /// <summary>Girdle length (longest axis, X).</summary>
    public double LengthMillimeters { get; }
    public double WidthMillimeters { get; }

    /// <summary>Full stone height from culet/pavilion tip to table.</summary>
    public double HeightMillimeters { get; }

    /// <summary>Height of the girdle above the pavilion tip (the seat plane sits just below this).</summary>
    public double GirdleHeightMillimeters { get; }

    /// <summary>Distance from the girdle plane down to the culet.</summary>
    public double PavilionDepthMillimeters { get; }

    /// <summary>Closed, CCW-wound girdle outline in millimetres, centred at the origin.</summary>
    public IReadOnlyList<OutlinePoint> Outline { get; }

    /// <summary>Stable hash of shape + cut + dimensions + outline so stale stone geometry is detectable.</summary>
    public string StoneSignature { get; }

    public double AverageDiameterMillimeters => (LengthMillimeters + WidthMillimeters) / 2d;

    /// <summary>Half the local girdle radius at a given outline direction (radians).</summary>
    public double RadiusAt(double angleRadians) => OutlineGeometry.RadiusAt(Outline, angleRadians);

    /// <summary>Describes how this snapshot differs from a newer stone, or null when identical.</summary>
    public string? DiffersFrom(SettingStoneReference? other)
    {
        if (other is null) return "the referenced gemstone is unavailable";
        if (!string.Equals(StoneSignature, other.StoneSignature, StringComparison.Ordinal) ||
            GirdleHeightMillimeters != other.GirdleHeightMillimeters ||
            PavilionDepthMillimeters != other.PavilionDepthMillimeters)
            return "the gemstone geometry changed after the setting was generated";
        return null;
    }

    /// <summary>
    /// Returns a copy of this reference translated so its girdle centre sits at (x, y). The stored signature is kept
    /// unchanged: moving a setting does not make its stone stale, only a change of stone geometry does.
    /// </summary>
    public SettingStoneReference At(double x, double y)
    {
        if (!Guard.IsFiniteValue(x) || !Guard.IsFiniteValue(y))
            throw new DomainValidationException("A setting anchor must be finite.", nameof(x));
        var moved = new OutlinePoint[Outline.Count];
        for (var index = 0; index < Outline.Count; index++)
            moved[index] = new OutlinePoint(Outline[index].X + x, Outline[index].Y + y);
        return new SettingStoneReference(
            GemstoneId, DisplayName, Shape, Cut, LengthMillimeters, WidthMillimeters, HeightMillimeters,
            GirdleHeightMillimeters, PavilionDepthMillimeters, moved, StoneSignature, computeSignature: false);
    }

    /// <summary>Builds the snapshot from a real gemstone definition (single source of truth for stone dims).</summary>
    public static SettingStoneReference FromGemstone(GemstoneDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));

        var outline = GemstoneOutline.Generate(
            definition.Shape,
            definition.Dimensions.LengthMillimeters,
            definition.Dimensions.WidthMillimeters,
            definition.CustomOutline);

        var totalDepth = definition.DerivedHeightMillimeters;
        // GemstoneMeshBuilder centres the girdle band at z=0, with its bottom at
        // -girdleThickness/2 and the culet another pavilionDepth below it.
        // Do not substitute crown height or total-minus-crown for this distance.
        var diameter = definition.Dimensions.AverageGirdleDiameterMillimeters;
        var pavilionBelowMidGirdle = diameter *
            (definition.CutParameters.PavilionDepthPercentage + definition.CutParameters.GirdleThicknessPercentage / 2d) / 100d;

        return new SettingStoneReference(
            definition.Id,
            definition.Name,
            definition.Shape,
            definition.Cut,
            definition.Dimensions.LengthMillimeters,
            definition.Dimensions.WidthMillimeters,
            totalDepth,
            pavilionBelowMidGirdle,
            pavilionBelowMidGirdle,
            outline,
            string.Empty);
    }
}

/// <summary>Stable, culture-invariant signature for stone geometry.</summary>
internal static class StoneSignatureBuilder
{
    public static string Build(
        GemstoneShape shape,
        GemstoneCut cut,
        double length,
        double width,
        double height,
        IReadOnlyList<OutlinePoint> outline)
    {
        var builder = new System.Text.StringBuilder(96);
        builder.Append(shape).Append('|').Append(cut).Append('|')
            .Append(length.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
            .Append(width.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
            .Append(height.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
            .Append(outline.Count);
        ulong hash = 1469598103934665603UL; // FNV-1a 64, deterministic across runtimes
        foreach (var point in outline)
        {
            hash = (hash ^ (uint)Math.Round(point.X * 10000d).GetHashCode()) * 1099511628211UL;
            hash = (hash ^ (uint)Math.Round(point.Y * 10000d).GetHashCode()) * 1099511628211UL;
        }
        builder.Append('|').Append(hash.ToString("X16", System.Globalization.CultureInfo.InvariantCulture));
        return builder.ToString();
    }
}
