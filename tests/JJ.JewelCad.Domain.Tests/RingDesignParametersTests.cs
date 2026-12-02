using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class RingDesignParametersTests
{
    private static readonly ModellingPrecision Precision = ModellingPrecision.DefaultFor(LengthUnit.Millimeters);

    private static GemstoneParameters CenterStone() =>
        new(StoneCutKind.Round, Length.From(6.5d, LengthUnit.Millimeters), Length.From(6.5d, LengthUnit.Millimeters), Length.From(3.9d, LengthUnit.Millimeters));

    private static GemstoneParameters SideStone() =>
        new(StoneCutKind.Round, Length.From(2.4d, LengthUnit.Millimeters), Length.From(2.4d, LengthUnit.Millimeters), Length.From(1.5d, LengthUnit.Millimeters));

    private static RingShankParameters StraightShank() =>
        new(RingShankKind.Straight, Length.From(3.6d, LengthUnit.Millimeters), Length.From(1.8d, LengthUnit.Millimeters));

    private static RingShoulderParameters PlainShoulders() =>
        new(RingShoulderKind.Plain,
            Length.From(6.0d, LengthUnit.Millimeters),
            Length.From(1.6d, LengthUnit.Millimeters),
            Length.From(1.4d, LengthUnit.Millimeters),
            Length.From(2.0d, LengthUnit.Millimeters));

    private static RingHeadParameters RaisedHead() =>
        new(RingHeadKind.Raised, Length.From(1.2d, LengthUnit.Millimeters));

    private static RingDesignParameters Create(RingStyleKind style, StoneArrangementParameters stones, RingHeadParameters head, RingShankParameters? shank = null) =>
        new(
            style,
            Length.From(17.0d, LengthUnit.Millimeters),
            shank ?? StraightShank(),
            PlainShoulders(),
            head,
            stones,
            "18K yellow gold",
            "Test design");

    private static StoneArrangementParameters SingleCenterArrangement() =>
        new(StoneArrangementKind.SingleCenter, centerStone: CenterStone());

    [Fact]
    public void ValidSolitaire_PassesDomainValidation()
    {
        var design = Create(RingStyleKind.Solitaire, SingleCenterArrangement(), RaisedHead());

        var result = design.Validate(Precision);

        Assert.True(result.IsValid, string.Join("; ", result.Issues.Select(issue => issue.Code)));
    }

    [Fact]
    public void StyleArrangementMismatch_IsRejected()
    {
        var design = Create(RingStyleKind.Solitaire,
            new StoneArrangementParameters(StoneArrangementKind.FullEternity, sideStone: SideStone()),
            new RingHeadParameters(RingHeadKind.None, Length.From(0d, LengthUnit.Millimeters)));

        var result = design.Validate(Precision);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "ring.design.style.arrangement_mismatch");
    }

    [Fact]
    public void CentreArrangementWithoutHead_IsRejected()
    {
        var design = Create(RingStyleKind.Solitaire, SingleCenterArrangement(),
            new RingHeadParameters(RingHeadKind.None, Length.From(0d, LengthUnit.Millimeters)));

        var result = design.Validate(Precision);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "ring.head.missing");
    }

    [Fact]
    public void HeadWithoutCentreArrangement_IsRejected()
    {
        var design = Create(RingStyleKind.WeddingBand,
            new StoneArrangementParameters(StoneArrangementKind.None),
            RaisedHead());

        var result = design.Validate(Precision);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "ring.head.unexpected");
    }

    [Fact]
    public void WeddingBand_WithNoStonesAndNoHead_IsValid()
    {
        var design = Create(RingStyleKind.WeddingBand,
            new StoneArrangementParameters(StoneArrangementKind.None),
            new RingHeadParameters(RingHeadKind.None, Length.From(0d, LengthUnit.Millimeters)));

        Assert.True(design.Validate(Precision).IsValid);
    }

    [Theory]
    [InlineData(RingStyleKind.Solitaire, StoneArrangementKind.SingleCenter)]
    [InlineData(RingStyleKind.Engagement, StoneArrangementKind.SingleCenter)]
    [InlineData(RingStyleKind.Halo, StoneArrangementKind.CircularHalo)]
    [InlineData(RingStyleKind.DoubleHalo, StoneArrangementKind.DoubleHalo)]
    [InlineData(RingStyleKind.ThreeStone, StoneArrangementKind.ThreeStone)]
    [InlineData(RingStyleKind.FiveStone, StoneArrangementKind.FiveStone)]
    [InlineData(RingStyleKind.SevenStone, StoneArrangementKind.SevenStone)]
    [InlineData(RingStyleKind.Eternity, StoneArrangementKind.FullEternity)]
    [InlineData(RingStyleKind.HalfEternity, StoneArrangementKind.HalfEternity)]
    [InlineData(RingStyleKind.WeddingBand, StoneArrangementKind.None)]
    public void RequiredArrangementFor_CoversEveryStyle(RingStyleKind style, StoneArrangementKind expected) =>
        Assert.Equal(expected, RingDesignParameters.RequiredArrangementFor(style));

    [Fact]
    public void InnerDiameterOutsideSafetyRange_IsRejected()
    {
        Assert.Throws<DomainValidationException>(() =>
            new RingDesignParameters(
                RingStyleKind.Solitaire,
                Length.From(9.5d, LengthUnit.Millimeters),
                StraightShank(),
                PlainShoulders(),
                RaisedHead(),
                SingleCenterArrangement(),
                "18K yellow gold",
                "Too small"));
    }

    [Fact]
    public void CustomProfileShankWithoutProfile_IsRejected() =>
        Assert.Throws<DomainValidationException>(() =>
            new RingShankParameters(RingShankKind.CustomProfile,
                Length.From(3.6d, LengthUnit.Millimeters),
                Length.From(1.8d, LengthUnit.Millimeters)));

    [Fact]
    public void TaperedShankWithoutTaper_IsRejected() =>
        Assert.Throws<DomainValidationException>(() =>
            new RingShankParameters(RingShankKind.Tapered,
                Length.From(3.6d, LengthUnit.Millimeters),
                Length.From(1.8d, LengthUnit.Millimeters)));

    [Fact]
    public void TwistedShankWithoutTwist_IsRejected() =>
        Assert.Throws<DomainValidationException>(() =>
            new RingShankParameters(RingShankKind.Twisted,
                Length.From(3.6d, LengthUnit.Millimeters),
                Length.From(1.8d, LengthUnit.Millimeters)));

    [Fact]
    public void EternityArrangementWithoutSideStones_IsRejected() =>
        Assert.Throws<DomainValidationException>(() =>
            new StoneArrangementParameters(StoneArrangementKind.FullEternity));

    [Fact]
    public void HaloArrangementWithTooFewStones_IsRejected() =>
        Assert.Throws<DomainValidationException>(() =>
            new StoneArrangementParameters(StoneArrangementKind.CircularHalo,
                centerStone: CenterStone(),
                haloStone: SideStone(),
                haloCount: 2));

    [Fact]
    public void FiveStoneDesign_PassesWithMatchingArrangementAndHead()
    {
        var design = Create(RingStyleKind.FiveStone,
            new StoneArrangementParameters(StoneArrangementKind.FiveStone, centerStone: CenterStone(), sideStone: SideStone(), spacing: Length.From(0.6d, LengthUnit.Millimeters)),
            RaisedHead());

        var result = design.Validate(Precision);

        Assert.True(result.IsValid, string.Join("; ", result.Issues.Select(issue => issue.Code)));
    }
}
