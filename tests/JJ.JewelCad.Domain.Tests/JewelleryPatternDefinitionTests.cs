using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class JewelleryPatternDefinitionTests
{
    private static JewelleryPatternDefinition Definition(JewelleryPatternKind kind=JewelleryPatternKind.Linear,int count=4,double sweep=360,double scale=0,int[]? skip=null)=>new(kind,count,2,10,0,sweep,0,scale,2,skip??Array.Empty<int>());
    [Fact]public void LinearReusesPitch(){var p=JewelleryPatternEngine.Calculate(Definition());Assert.Equal(new double[]{0,2,4,6},p.Select(i=>i.X));}
    [Fact]public void FullCircleNoDuplicateSeam(){var p=JewelleryPatternEngine.Calculate(Definition(JewelleryPatternKind.Circular));Assert.Equal(4,p.Count);Assert.Equal(10,p[0].X,9);Assert.Equal(10,p[1].Y,9);Assert.Equal(-10,p[3].Y,9);}
    [Fact]public void Clockwise(){var p=JewelleryPatternEngine.Calculate(Definition(JewelleryPatternKind.Circular,sweep:-360));Assert.Equal(-10,p[1].Y,9);}
    [Fact]public void PartialArcIncludesEnd(){var p=JewelleryPatternEngine.Calculate(Definition(JewelleryPatternKind.Circular,sweep:180));Assert.Equal(-10,p.Last().X,9);Assert.Equal(0,p.Last().Y,9);}
    [Fact]public void ExclusionsDoNotRedistribute(){var p=JewelleryPatternEngine.Calculate(Definition(skip:new[]{1}));Assert.Equal(new[]{0,2,3},p.Select(i=>i.Index));Assert.Equal(4,p[1].X);}
    [Fact]public void ScaleStepExplicit(){var p=JewelleryPatternEngine.Calculate(Definition(scale:.1));Assert.Equal(1.3,p[3].Scale,9);}
    [Fact]public void ExcessCountRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(count:129));
    [Fact]public void ZeroCountRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(count:0));
    [Fact]public void ZeroSweepRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(sweep:0));
    [Fact]public void InvalidScaleRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(scale:-.5));
    [Fact]public void NanRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(sweep:double.NaN));
    [Fact]public void UnknownKindRefused()=>Assert.Throws<DomainValidationException>(()=>Definition((JewelleryPatternKind)999));
    [Fact]public void DuplicateExclusionRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(skip:new[]{1,1}));
    [Fact]public void AllExcludedRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(skip:new[]{0,1,2,3}));
    [Fact]public void OutsideExclusionRefused()=>Assert.Throws<DomainValidationException>(()=>Definition(skip:new[]{4}));
    [Fact]public void CurveRequiresActualHostGuide()=>Assert.Throws<DomainValidationException>(()=>JewelleryPatternEngine.Calculate(Definition(JewelleryPatternKind.CurveLength)));
    [Fact]public void MirrorCountEnforced()=>Assert.Throws<DomainValidationException>(()=>Definition(JewelleryPatternKind.MirrorYZ));
    [Fact]public void ExclusionsImmutable(){var ids=new[]{1};var d=Definition(skip:ids);ids[0]=3;Assert.Equal(1,d.Excluded[0]);}
    [Theory][InlineData(0,4,false,0)][InlineData(3,4,false,1)][InlineData(3,4,true,.75)][InlineData(0,1,true,0)]
    public void Fractions(int i,int n,bool closed,double expected)=>Assert.Equal(expected,JewelleryPatternEngine.Fraction(i,n,closed),12);
    [Fact]public void BadFractionRefused()=>Assert.Throws<DomainValidationException>(()=>JewelleryPatternEngine.Fraction(4,4,false));
}
