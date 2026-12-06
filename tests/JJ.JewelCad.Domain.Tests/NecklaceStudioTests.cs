using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.NecklaceStudio;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class NecklaceStudioTests
{
    [Theory][InlineData(double.NaN)][InlineData(double.PositiveInfinity)][InlineData(double.NegativeInfinity)]
    public void NonfiniteLengthRefused(double value)=>Assert.Contains((NecklaceConfiguration.Default() with{LengthMillimeters=value}).Validate(),i=>i.Code=="ornament.necklace.nonfinite");
    [Theory][InlineData(double.NaN)][InlineData(double.PositiveInfinity)]public void NonfinitePitchRefused(double value)=>Assert.Contains((NecklaceConfiguration.Default() with{LinkPitchMillimeters=value}).Validate(),i=>i.Code=="ornament.necklace.nonfinite");
    [Fact]public void OverBudgetChainNotSilentlyShortened()=>Assert.Contains((NecklaceConfiguration.Default() with{LengthMillimeters=2000,LinkPitchMillimeters=2}).Validate(),i=>i.Code=="ornament.necklace.count_limit");
    [Fact]public void ExactCapAllowed()=>Assert.DoesNotContain((NecklaceConfiguration.Default() with{LengthMillimeters=1800,LinkPitchMillimeters=3}).Validate(),i=>i.Code=="ornament.necklace.count_limit");
}
