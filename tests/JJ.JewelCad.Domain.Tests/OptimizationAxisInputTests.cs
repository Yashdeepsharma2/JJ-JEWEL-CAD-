using Xunit;
namespace JJ.JewelCad.Domain.Tests;

public sealed class OptimizationAxisInputTests
{
    [Fact]public void ParsesSignedAndFractionalExplicitSamples()
    {
        var axes=OptimizationAxisInput.Parse("rotationDegrees=-15,0,15\r\nwallMm=0.5,0.8");
        Assert.Equal(2,axes.Count);Assert.Equal(new[]{-15d,0d,15d},axes[0].Samples);Assert.Equal(new[]{0.5,0.8},axes[1].Samples);
    }
    [Theory][InlineData("")][InlineData("width=")][InlineData("width=1,")][InlineData("width=NaN")][InlineData("width=Infinity")][InlineData("width=1=2")][InlineData("width=1e999")][InlineData("width=1,1")][InlineData("width=1\nWIDTH=2")]
    public void InvalidOrAmbiguousInputIsNotFilledIn(string input)=>Assert.Throws<DomainValidationException>(()=>OptimizationAxisInput.Parse(input));
    [Fact]public void OversizedTextRefusedBeforeParsing()=>Assert.Throws<DomainValidationException>(()=>OptimizationAxisInput.Parse(new string('x',4097)));
    [Fact]public void TooManyAxesAreRefusedNotTruncated()=>Assert.Throws<DomainValidationException>(()=>OptimizationAxisInput.Parse(string.Join("\n",Enumerable.Range(1,7).Select(i=>"p"+i+"=1"))));
    [Fact]public void TooManySamplesAreRefusedNotTruncated()=>Assert.Throws<DomainValidationException>(()=>OptimizationAxisInput.Parse("width="+string.Join(",",Enumerable.Range(1,18))));
    [Fact]public void CartesianBudgetStillAppliesAfterParsing()
    {
        var axes=OptimizationAxisInput.Parse("x=1,2,3\ny=1,2,3");
        Assert.Throws<DomainValidationException>(()=>new MultiParameterOptimizationRequest(axes,new[]{OptimizationMetric.VolumeMm3},Array.Empty<string>(),8,0.2));
    }
}
