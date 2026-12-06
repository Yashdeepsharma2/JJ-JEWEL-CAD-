using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class SettingAutomationAnalysisTests
{
    private static GemstoneDefinition Stone()=>GemstoneDefinition.Create("Explicit test stone",GemstoneCategory.Diamond,GemstoneShape.Round,GemstoneCut.RoundBrilliant,GemstoneDimensions.FromMillimeters(6,6,3.6));
    [Fact]public void PreservesManagedIdentity(){var stone=Stone();var a=SettingAutomationAnalysis.FromVerifiedRecipe(stone);Assert.Equal(stone.Id,a.Reference.GemstoneId);Assert.Same(stone,a.Stone);}
    [Fact]public void ReportsVersion()=>Assert.Equal(1,SettingAutomationAnalysis.FromVerifiedRecipe(Stone()).SchemaVersion);
    [Fact]public void ReportsActualInputDimensions(){var a=SettingAutomationAnalysis.FromVerifiedRecipe(Stone());Assert.Equal(6,a.Reference.LengthMillimeters);Assert.Equal(6,a.Reference.WidthMillimeters);}
    [Fact]public void HeightExplicitlyUsesRecipeDerivation(){var stone=Stone();var a=SettingAutomationAnalysis.FromVerifiedRecipe(stone);Assert.Equal(stone.DerivedHeightMillimeters,a.Reference.HeightMillimeters);Assert.Contains("not independent",a.MeasurementMethod);}
    [Fact]public void RecommendationsLimitedToExistingEditors(){var a=SettingAutomationAnalysis.FromVerifiedRecipe(Stone());Assert.Equal(new[]{"prong","full-bezel"},a.Options.Select(o=>o.Id));}
    [Fact]public void RecommendationsRequireManualInputs()=>Assert.All(SettingAutomationAnalysis.FromVerifiedRecipe(Stone()).Options,o=>Assert.Contains("Explicit",o.RequiredInputs));
    [Fact]public void EveryRecommendationDisclosesLimits()=>Assert.All(SettingAutomationAnalysis.FromVerifiedRecipe(Stone()).Options,o=>Assert.False(string.IsNullOrWhiteSpace(o.Limitation)));
    [Fact]public void NoArbitraryMissingIdentity()=>Assert.Throws<DomainValidationException>(()=>SettingAutomationAnalysis.FromVerifiedRecipe(Stone() with{Id="missing"}));
    [Fact]public void NullRecipeRefused()=>Assert.Throws<ArgumentNullException>(()=>SettingAutomationAnalysis.FromVerifiedRecipe(null!));
    [Fact]public void InvalidRecipeRefused()=>Assert.Throws<DomainValidationException>(()=>SettingAutomationAnalysis.FromVerifiedRecipe(Stone() with{Dimensions=new GemstoneDimensions(double.NaN,6,3)}));
    [Fact]public void RecipeOutlineReusesExistingBuilder(){var stone=Stone();var a=SettingAutomationAnalysis.FromVerifiedRecipe(stone);var reference=SettingStoneReference.FromGemstone(stone);Assert.Equal(reference.StoneSignature,a.Reference.StoneSignature);Assert.Equal(reference.Outline,a.Reference.Outline);}
}
