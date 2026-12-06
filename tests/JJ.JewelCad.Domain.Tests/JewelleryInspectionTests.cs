using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class JewelleryInspectionTests
{
    private static readonly Guid Object=Guid.Parse("44028c34-9a8d-4796-bdb7-38289b37ec89");
    private static JewelleryInspectionFinding Finding(JewelleryInspectionEvidence evidence=JewelleryInspectionEvidence.GeometryCheck,GeometryValidationSeverity severity=GeometryValidationSeverity.Error)=>new("geometry.test",severity,evidence,new[]{Object},"Deterministic fixture finding, not Rhino runtime evidence.","Test fixture only");
    [Fact]public void GeometryErrorIsNotPreference(){var s=new JewelleryInspectionSnapshot("doc","r",new[]{Object},new[]{Finding()});Assert.True(s.HasGeometryErrors);}
    [Fact]public void UserPreferenceIsNotGeometryError(){var s=new JewelleryInspectionSnapshot("doc","r",new[]{Object},new[]{Finding(JewelleryInspectionEvidence.UserPreference)});Assert.False(s.HasGeometryErrors);}
    [Fact]public void NotEvaluatedIsNotCleanCoverage(){var s=new JewelleryInspectionSnapshot("doc","r",new[]{Object},new[]{Finding(JewelleryInspectionEvidence.NotEvaluated,GeometryValidationSeverity.Information)});Assert.Contains("1 coverage limitations",s.Summary);}
    [Fact]public void EmptyScopeRejected()=>Assert.Throws<DomainValidationException>(()=>new JewelleryInspectionSnapshot("doc","r",Array.Empty<Guid>(),Array.Empty<JewelleryInspectionFinding>()));
    [Fact]public void FindingsCannotTargetUninspectedObject()=>Assert.Throws<DomainValidationException>(()=>new JewelleryInspectionSnapshot("doc","r",new[]{Guid.NewGuid()},new[]{Finding()}));
    [Fact]public void ScopeIsCopied(){var ids=new[]{Object};var s=new JewelleryInspectionSnapshot("doc","r",ids,new[]{Finding()});ids[0]=Guid.NewGuid();Assert.Equal(Object,s.ObjectIds[0]);}
    [Fact]public void PreferredRatioOutsideRangeIsWarningNotManufacturingError(){var f=new JewelleryProportionPreference("x","z",1,5).Evaluate(Object,new Dictionary<string,double>{{"x",20},{"z",2}});Assert.Equal(GeometryValidationSeverity.Warning,f.Severity);Assert.Equal(JewelleryInspectionEvidence.UserPreference,f.Evidence);Assert.Contains("not a manufacturing defect",f.Message);}
    [Fact]public void MissingRatioDimensionIsNotEvaluated(){var f=new JewelleryProportionPreference("stone","shank",1,5).Evaluate(Object,new Dictionary<string,double>());Assert.Equal(JewelleryInspectionEvidence.NotEvaluated,f.Evidence);}
    [Fact]public void ZeroDenominatorDoesNotInventRatio(){var f=new JewelleryProportionPreference("x","z",1,5).Evaluate(Object,new Dictionary<string,double>{{"x",2},{"z",0}});Assert.Equal(JewelleryInspectionEvidence.NotEvaluated,f.Evidence);}
    [Fact]public void WithinPreferenceIsNotCertification(){var f=new JewelleryProportionPreference("x","z",1,5).Evaluate(Object,new Dictionary<string,double>{{"x",4},{"z",2}});Assert.Equal(GeometryValidationSeverity.Information,f.Severity);Assert.Contains("not proof",f.Message);}
    [Fact]public void InvalidPreferenceRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryProportionPreference("x","z",5,1).Evaluate(Object,new Dictionary<string,double>()));
    [Fact]public void UnsupportedSeverityRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryInspectionFinding("test",(GeometryValidationSeverity)99,JewelleryInspectionEvidence.Metadata,new[]{Object},"test","test"));
    [Fact]public void FindingKeyIsIndependentOfPairOrder(){var other=Guid.NewGuid();var a=new JewelleryInspectionFinding("pair",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,new[]{Object,other},"test","method");var b=new JewelleryInspectionFinding("pair",GeometryValidationSeverity.Warning,JewelleryInspectionEvidence.GeometryCheck,new[]{other,Object},"test","method");Assert.Equal(a.StableKey,b.StableKey);}
    [Fact]public void SameCheckMustActuallyRerunToClaimResolution()
    {var before=new JewelleryInspectionSnapshot("doc","a",new[]{Object},new[]{Finding()});var after=new JewelleryInspectionSnapshot("doc","b",new[]{Object},new[]{Finding(severity:GeometryValidationSeverity.Information)});var c=JewelleryInspectionComparison.Compare(before,after);Assert.Single(c.ResolvedByRepeatedCheck);Assert.Empty(c.NoLongerReportedUnconfirmed);}
    [Fact]public void MissingFindingIsNotAutomaticallyResolved()
    {var before=new JewelleryInspectionSnapshot("doc","a",new[]{Object},new[]{Finding()});var after=new JewelleryInspectionSnapshot("doc","b",new[]{Object},new[]{Finding(JewelleryInspectionEvidence.NotEvaluated,GeometryValidationSeverity.Warning)});var c=JewelleryInspectionComparison.Compare(before,after);Assert.Empty(c.ResolvedByRepeatedCheck);Assert.Single(c.NoLongerReportedUnconfirmed);}
    [Fact]public void ReinspectionCannotCompareDifferentScope()
    {var before=new JewelleryInspectionSnapshot("doc","a",new[]{Object},new[]{Finding()});var after=new JewelleryInspectionSnapshot("doc","b",new[]{Guid.NewGuid()},Array.Empty<JewelleryInspectionFinding>());Assert.Throws<DomainValidationException>(()=>JewelleryInspectionComparison.Compare(before,after));}
}
