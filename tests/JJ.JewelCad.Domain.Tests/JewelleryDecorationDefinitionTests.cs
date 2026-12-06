using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class JewelleryDecorationDefinitionTests
{
    private static JewelleryDecorationDefinition Definition(JewelleryDecorationOperation op=JewelleryDecorationOperation.IndependentMilgrain,double width=1,double depth=.5,int count=8)=>new(op,width,depth,count);
    [Fact]public void RecipeVersionAndParameters(){var d=Definition();Assert.Equal(1,d.SchemaVersion);Assert.True(d.Milgrain);Assert.Equal(1,d.WidthMm);Assert.Equal(8,d.Count);}
    [Theory][InlineData(0)][InlineData(65)][InlineData(-1)]
    public void BadCountRefused(int n)=>Assert.Throws<DomainValidationException>(()=>Definition(count:n));
    [Theory][InlineData(0)][InlineData(-1)][InlineData(21)][InlineData(double.NaN)]
    public void BadWidthRefused(double v)=>Assert.Throws<DomainValidationException>(()=>Definition(width:v));
    [Theory][InlineData(0)][InlineData(-1)][InlineData(11)][InlineData(double.PositiveInfinity)]
    public void BadDepthRefused(double v)=>Assert.Throws<DomainValidationException>(()=>Definition(depth:v));
    [Fact]public void UnknownOperationRefused()=>Assert.Throws<DomainValidationException>(()=>Definition((JewelleryDecorationOperation)999));
    [Fact]public void RoundToolCannotPretendIndependentDepth()=>Assert.Throws<DomainValidationException>(()=>Definition(JewelleryDecorationOperation.RoundGroove,depth:.3));
    [Fact]public void RoundRadiusContract(){var d=Definition(JewelleryDecorationOperation.RoundGroove);Assert.True(d.Recessed);Assert.False(d.Milgrain);}
    [Fact]public void ReliefDirectionTyped(){Assert.True(Definition(JewelleryDecorationOperation.RecessedPlanarRelief).Recessed);Assert.False(Definition(JewelleryDecorationOperation.RaisedPlanarRelief).Recessed);}
    [Fact]public void OpenFractionsIncludeEndpoints(){var p=JewelleryDecorationDefinition.MilgrainFractions(4,false);Assert.Equal(0,p[0]);Assert.Equal(1,p[3]);}
    [Fact]public void ClosedAvoidsSeamDuplicate(){var p=JewelleryDecorationDefinition.MilgrainFractions(4,true);Assert.Equal(new double[]{0,.25,.5,.75},p);}
    [Fact]public void SingleBeadFraction(){Assert.Equal(0,Assert.Single(JewelleryDecorationDefinition.MilgrainFractions(1,true)));}
    [Fact]public void SphereCollisionMeasured(){Assert.True(JewelleryDecorationDefinition.SpheresOverlap(.8,1,.001));Assert.False(JewelleryDecorationDefinition.SpheresOverlap(1.2,1,.001));}
    [Fact]public void TouchingSpheresNotOverlapping()=>Assert.False(JewelleryDecorationDefinition.SpheresOverlap(1,1,.001));
    [Fact]public void InvalidCollisionInputsRefused()=>Assert.Throws<DomainValidationException>(()=>JewelleryDecorationDefinition.SpheresOverlap(double.NaN,1,.001));
    [Fact]public void ExcessToleranceRefused()=>Assert.Throws<DomainValidationException>(()=>JewelleryDecorationDefinition.SpheresOverlap(0,1,1));
}
