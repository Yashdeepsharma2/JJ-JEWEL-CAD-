using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.RingStudio;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class RingStudioTests
{
    private static Length Mm(double v)=>Length.From(v,LengthUnit.Millimeters);
    private static RingDesignParameters Band()=>new(RingStyleKind.WeddingBand,Mm(17),new RingShankParameters(RingShankKind.Straight,Mm(3),Mm(1.5)),new RingShoulderParameters(RingShoulderKind.Plain,Mm(3),Mm(1),Mm(1),Mm(0)),new RingHeadParameters(RingHeadKind.None,Mm(0)),new StoneArrangementParameters(StoneArrangementKind.None),"Silver","Test band");
    [Fact]public void ResizeKeepsLogicalIdentities(){var s=RingSpecification.Create(Band(),"Manual diameter mm");var r=s.Resize(Mm(18),1);Assert.Equal(s.DesignId,r.DesignId);foreach(var p in s.ComponentIds)Assert.Equal(p.Value,r.ComponentIds[p.Key]);Assert.Equal(2,r.Revision);Assert.Equal(17,s.Parameters.InnerDiameter.Millimeters);}
    [Fact]public void StaleResizeRefused(){var s=RingSpecification.Create(Band(),"manual");Assert.Throws<DomainValidationException>(()=>s.Resize(Mm(18),2));}
    [Fact]public void ResizePreservesUnchangedParameterObjects(){var s=RingSpecification.Create(Band(),"manual");var r=s.Resize(Mm(18),1);Assert.Same(s.Parameters.Shank,r.Parameters.Shank);Assert.Same(s.Parameters.Stones,r.Parameters.Stones);}
    [Theory][InlineData(RingComponentRole.Shank,4)][InlineData(RingComponentRole.Shoulders,3)][InlineData(RingComponentRole.Head,2)][InlineData(RingComponentRole.StoneArrangement,1)]
    public void RebuildClosure(RingComponentRole role,int count){var s=RingSpecification.Create(Band(),"manual");Assert.Equal(count,s.AffectedComponents(role).Count);}
    [Fact]public void SchemaUnsupported(){var s=RingSpecification.Create(Band(),"manual");Assert.Throws<DomainValidationException>(()=>new RingSpecification(2,s.DesignId,1,s.Parameters,s.ComponentIds,"manual"));}
    [Fact]public void SizeTablesAreNotInterchangeable(){var a=new RingSizeStandard("A","user table",new Dictionary<string,double>{{"7",17}});var b=new RingSizeStandard("B","other table",new Dictionary<string,double>{{"7",18}});Assert.NotEqual(a.Diameter("7"),b.Diameter("7"));Assert.Equal(17*Math.PI,a.Circumference("7").Millimeters,10);}
    [Fact]public void UnknownLabelNotInterpolated(){var a=new RingSizeStandard("A","user",new Dictionary<string,double>{{"7",17}});Assert.Throws<DomainValidationException>(()=>a.Diameter("7.5"));}
    [Theory][InlineData(double.NaN)][InlineData(double.PositiveInfinity)][InlineData(9)][InlineData(46)]public void BadDiametersRefused(double d)=>Assert.Throws<DomainValidationException>(()=>new RingSizeStandard("A","user",new Dictionary<string,double>{{"7",d}}));
    [Fact]public void TableDefensivelyCopied(){var t=new Dictionary<string,double>{{"7",17}};var a=new RingSizeStandard("A","user",t);t["7"]=19;Assert.Equal(17,a.Diameter("7").Millimeters);}
}
