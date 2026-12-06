using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class ProngLayoutTests
{
    [Fact] public void SixSidePairsHasThreeOnEachSideAndNoAxisTips()
    {
        var config = ProngSettingConfiguration.Default with { ProngCount = 6, Layout = ProngLayout.SixSidePairs };
        var angles = ProngLayoutResolver.Resolve(config);
        Assert.Equal(6, angles.Count); Assert.Equal(6, angles.Distinct().Count());
        Assert.Equal(3, angles.Count(a => Math.Cos(a) > 0)); Assert.Equal(3, angles.Count(a => Math.Cos(a) < 0));
        Assert.All(angles, a => Assert.True(Math.Abs(Math.Cos(a)) > 0.7));
    }
    [Fact] public void SidePairPersistenceUsesNewHeaderAndRoundTrips()
    {
        var stone = GemstoneDefinition.Create("Oval", GemstoneCategory.Other, GemstoneShape.Oval,
            GemstoneCut.MixedCut, GemstoneDimensions.FromMillimeters(8, 6, 4.2));
        var setting = SettingDefinition.Create("Side pairs", SettingStoneReference.FromGemstone(stone),
            ProngSettingConfiguration.Default with { ProngCount = 6, Layout = ProngLayout.SixSidePairs });
        var encoded = SettingPersistence.Serialize(setting);
        Assert.StartsWith(SettingPersistence.LayoutHeader + "\n", encoded);
        var decoded = SettingPersistence.Deserialize(encoded);
        Assert.NotNull(decoded);
        Assert.Equal(ProngLayout.SixSidePairs, ((ProngSettingConfiguration)decoded!.Configuration).Layout);
        Assert.Null(SettingPersistence.Deserialize(encoded.Replace(SettingPersistence.LayoutHeader, SettingPersistence.Header)));
    }
    [Fact] public void LegacyUniformPersistenceKeepsOldHeader()
    {
        var stone = GemstoneDefinition.Create("Round", GemstoneCategory.Other, GemstoneShape.Round,
            GemstoneCut.RoundBrilliant, GemstoneDimensions.FromMillimeters(6, 6, 3.66));
        var setting = SettingDefinition.Create("Uniform", SettingStoneReference.FromGemstone(stone), ProngSettingConfiguration.Default);
        var encoded = SettingPersistence.Serialize(setting);
        Assert.StartsWith(SettingPersistence.Header + "\n", encoded);
        Assert.DoesNotContain("config.layout", encoded);
        Assert.Equal(ProngLayout.Uniform, ((ProngSettingConfiguration)SettingPersistence.Deserialize(encoded)!.Configuration).Layout);
    }
    [Fact] public void LegacyConfigurationRemainsUniform() => Assert.Equal(ProngLayout.Uniform, ProngSettingConfiguration.Default.Layout);
    [Theory] [InlineData(4)] [InlineData(8)] public void SidePairsRequiresExactlySix(int count) =>
        Assert.Throws<DomainValidationException>(() => ProngLayoutResolver.Resolve(ProngSettingConfiguration.Default with { ProngCount = count, Layout = ProngLayout.SixSidePairs }));
    [Fact] public void UndefinedLayoutRejects() => Assert.Throws<DomainValidationException>(() =>
        ProngLayoutResolver.Resolve(ProngSettingConfiguration.Default with { Layout = (ProngLayout)999 }));
}
