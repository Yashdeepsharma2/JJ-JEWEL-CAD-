namespace JJ.JewelCad.Domain;

/// <summary>Display/validation metadata for a style in the studio palette and the coherence check.</summary>
public sealed class RingStyleInfo
{
    public RingStyleInfo(RingStyleKind style, string displayName, string category, StoneArrangementKind requiredArrangement, RingHeadKind suggestedHead, bool supportsEternityStones)
    {
        Style = style;
        DisplayName = displayName;
        Category = category;
        RequiredArrangement = requiredArrangement;
        SuggestedHead = suggestedHead;
        SupportsEternityStones = supportsEternityStones;
    }

    public RingStyleKind Style { get; }
    public string DisplayName { get; }
    public string Category { get; }
    public StoneArrangementKind RequiredArrangement { get; }
    public RingHeadKind SuggestedHead { get; }
    public bool SupportsEternityStones { get; }
}

/// <summary>Stable catalogue of the ten supported ring styles, grouped for the selection UI.</summary>
public static class RingDesignStyles
{
    public const string CategoryEngagement = "Engagement rings";
    public const string CategoryMultiStone = "Multi-stone rings";
    public const string CategoryBands = "Wedding bands";

    public static IReadOnlyList<RingStyleInfo> All { get; } = Array.AsReadOnly(new[]
    {
        new RingStyleInfo(RingStyleKind.Solitaire, "Solitaire", CategoryEngagement, StoneArrangementKind.SingleCenter, RingHeadKind.ProngBasket, false),
        new RingStyleInfo(RingStyleKind.Halo, "Halo", CategoryEngagement, StoneArrangementKind.CircularHalo, RingHeadKind.ProngBasket, false),
        new RingStyleInfo(RingStyleKind.DoubleHalo, "Double halo", CategoryEngagement, StoneArrangementKind.DoubleHalo, RingHeadKind.ProngBasket, false),
        new RingStyleInfo(RingStyleKind.Engagement, "Engagement (classic)", CategoryEngagement, StoneArrangementKind.SingleCenter, RingHeadKind.Raised, false),
        new RingStyleInfo(RingStyleKind.ThreeStone, "Three-stone", CategoryMultiStone, StoneArrangementKind.ThreeStone, RingHeadKind.ProngBasket, false),
        new RingStyleInfo(RingStyleKind.FiveStone, "Five-stone", CategoryMultiStone, StoneArrangementKind.FiveStone, RingHeadKind.ProngBasket, false),
        new RingStyleInfo(RingStyleKind.SevenStone, "Seven-stone", CategoryMultiStone, StoneArrangementKind.SevenStone, RingHeadKind.ProngBasket, false),
        new RingStyleInfo(RingStyleKind.Eternity, "Eternity", CategoryBands, StoneArrangementKind.FullEternity, RingHeadKind.None, true),
        new RingStyleInfo(RingStyleKind.HalfEternity, "Half eternity", CategoryBands, StoneArrangementKind.HalfEternity, RingHeadKind.None, true),
        new RingStyleInfo(RingStyleKind.WeddingBand, "Wedding band", CategoryBands, StoneArrangementKind.None, RingHeadKind.None, false)
    });

    public static RingStyleInfo For(RingStyleKind style) =>
        All.FirstOrDefault(info => info.Style == style)
        ?? throw new DomainValidationException("Ring style is unsupported.", nameof(style));

    public static IReadOnlyList<string> Categories { get; } = Array.AsReadOnly(All.Select(info => info.Category).Distinct(StringComparer.Ordinal).ToArray());
}
