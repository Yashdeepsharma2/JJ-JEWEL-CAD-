using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Manufacturing;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
/// <summary>Deterministic numeric fixtures ONLY, not real Rhino solids/optimizer runtime acceptance.</summary>
public sealed class ParametricOptimizationTests
{
    private static SolidGeometryMetrics Metrics(double volume=100)=>new(volume,200,10,10,1);
    private static ScalarOptimizationRequest Request(double cap=0.5)=>new("thicknessMm",1,0.5,1,6,cap,JewelleryOptimizationObjective.ReduceVolume,new[]{"radiusMm","stoneLengthMm"});
    private static JewelleryMaterial Material()=>new("test","Explicit fixture density",PreciousMetalFamily.Other,10,MaterialValueConfidence.NominalReference,"Test fixture, not material evidence");
    [Fact]public void CubicAndSquareUnitConversionsDiffer(){var m=SolidGeometryMetrics.FromDocumentUnits(1,1,1,1,1,10);Assert.Equal(1000,m.VolumeMm3);Assert.Equal(100,m.AreaMm2);Assert.Equal(10,m.Xmm);}
    [Fact]public void InchesConvertExplicitly(){var m=SolidGeometryMetrics.FromDocumentUnits(1,1,1,1,1,25.4);Assert.Equal(16387.064,m.VolumeMm3,6);}
    [Theory][InlineData(0)][InlineData(-1)][InlineData(double.NaN)][InlineData(double.PositiveInfinity)]public void InvalidMetricRefused(double v)=>Assert.Throws<DomainValidationException>(()=>Metrics(v));
    [Fact]public void UnknownUnitsRefused()=>Assert.Throws<DomainValidationException>(()=>SolidGeometryMetrics.FromDocumentUnits(1,1,1,1,1,0));
    [Fact]public void ModelMassUsesExistingExplicitDensityEstimator(){var mass=Metrics(1000).EstimateMass(Material());Assert.Equal(10,mass.Grams);Assert.Equal(WeightBasis.ModelGeometry,mass.Basis);}
    [Fact]public void CandidatesRankByMeasuredVolume(){var r=ScalarJewelleryOptimizer.Search(Request(),Metrics(),v=>Metrics(v*100),null,CancellationToken.None);Assert.Equal(5,r.Alternatives.Count);Assert.Equal(0.5,r.Alternatives[0].Value);}
    [Fact]public void ReductionCapIsAHardConstraint(){var r=ScalarJewelleryOptimizer.Search(Request(0.25),Metrics(),v=>Metrics(v*100),null,CancellationToken.None);Assert.All(r.Alternatives,a=>Assert.True(a.VolumeReductionFraction<=0.25));}
    [Fact]public void FixedParameterCannotBeSearched()=>Assert.Throws<DomainValidationException>(()=>new ScalarOptimizationRequest("ringSize",18,17,19,3,0.1,JewelleryOptimizationObjective.ReduceVolume,new[]{"ringSize"}));
    [Fact]public void BoundsMustContainOriginal()=>Assert.Throws<DomainValidationException>(()=>new ScalarOptimizationRequest("thickness",1,2,3,3,0.1,JewelleryOptimizationObjective.ReduceVolume,Array.Empty<string>()));
    [Fact]public void ReproducibleGridAndRanking(){var a=ScalarJewelleryOptimizer.Search(Request(),Metrics(),v=>Metrics(v*100),null,CancellationToken.None);var b=ScalarJewelleryOptimizer.Search(Request(),Metrics(),v=>Metrics(v*100),null,CancellationToken.None);Assert.Equal(a.Alternatives.Select(x=>x.Value),b.Alternatives.Select(x=>x.Value));}
    [Fact]public void InvalidCandidatesAreDiagnosedNotAccepted(){var r=ScalarJewelleryOptimizer.Search(Request(),Metrics(),v=>throw new DomainValidationException("fixture invalid solid"),null,CancellationToken.None);Assert.Empty(r.Alternatives);Assert.True(r.Evaluations<=17);Assert.Contains(r.Diagnostics,s=>s.Contains("failed typed"));}
    [Fact]public void NonImprovingGeometryIsNotSavings(){var r=ScalarJewelleryOptimizer.Search(Request(),Metrics(),v=>Metrics(101),null,CancellationToken.None);Assert.Empty(r.Alternatives);}
    [Fact]public void CancellationBeforeSearchDoesNotEvaluate(){using var cts=new CancellationTokenSource();cts.Cancel();var ran=false;Assert.Throws<OperationCanceledException>(()=>ScalarJewelleryOptimizer.Search(Request(),Metrics(),v=>{ran=true;return Metrics();},null,cts.Token));Assert.False(ran);}
    [Fact]public void CancellationAfterEvaluationDiscardsResult(){using var cts=new CancellationTokenSource();Assert.Throws<OperationCanceledException>(()=>ScalarJewelleryOptimizer.Search(Request(),Metrics(),v=>{cts.Cancel();return Metrics(50);},null,cts.Token));}
    [Fact]public void WeightObjectiveRequiresExplicitMaterial(){var req=new ScalarOptimizationRequest("thickness",1,0.5,1,3,0.5,JewelleryOptimizationObjective.ReduceEstimatedMass,Array.Empty<string>());Assert.Throws<DomainValidationException>(()=>ScalarJewelleryOptimizer.Search(req,Metrics(),v=>Metrics(v*100),null,CancellationToken.None));}
    [Fact]public void ExecutionBudgetBounded()=>Assert.Throws<DomainValidationException>(()=>new ScalarOptimizationRequest("thickness",1,0.5,1,18,0.5,JewelleryOptimizationObjective.ReduceVolume,Array.Empty<string>()));
    [Fact]public void NoConstraintRelaxationForZeroPermittedSavings(){var r=ScalarJewelleryOptimizer.Search(Request(0),Metrics(),v=>Metrics(50),null,CancellationToken.None);Assert.Empty(r.Alternatives);}
    [Fact]public void SampleEndpointsNeverExceedExplicitBounds(){var r=new ScalarOptimizationRequest("p",0.123,0.001,0.456,17,0.5,JewelleryOptimizationObjective.ReduceVolume,Array.Empty<string>());Assert.All(r.SampleValues(),v=>Assert.InRange(v,r.Minimum,r.Maximum));}
    [Fact]public void UserDensityCannotMasqueradeAsCertifiedOrHandbook(){var m=new JewelleryMaterial("user","Unverified input",PreciousMetalFamily.Other,10,MaterialValueConfidence.UserProvidedUnverified,"Entered by user");Assert.Contains("UNVERIFIED",m.PrecisionStatement);Assert.Contains("not a supplier certificate",m.PrecisionStatement);}
    [Fact]public void EnvelopeIncludesExactBounds(){var c=new OptimizationEnvelopeConstraints(1,2,3,4,5,6);Assert.True(c.Allows(new SolidGeometryMetrics(10,10,1,4,6)));}
    [Fact]public void EnvelopeRejectsAnyAxisOutsideBounds(){var c=new OptimizationEnvelopeConstraints(1,2,3,4,5,6);Assert.False(c.Allows(new SolidGeometryMetrics(10,10,2.00001,4,6)));Assert.False(c.Allows(new SolidGeometryMetrics(10,10,1,2.99,6)));Assert.False(c.Allows(new SolidGeometryMetrics(10,10,1,4,7)));}
    [Theory][InlineData(0,2)][InlineData(3,2)][InlineData(double.NaN,2)][InlineData(1,double.PositiveInfinity)]
    public void EnvelopeRefusesInvalidLimits(double minimum,double maximum){Assert.Throws<DomainValidationException>(()=>new OptimizationEnvelopeConstraints(minimum,maximum,1,2,1,2));}
    [Fact]public void EnvelopeRejectsBetterVolumeRatherThanRelaxingConstraint()
    {
        var request=new ScalarOptimizationRequest("width",2,1,3,3,0.9,JewelleryOptimizationObjective.ReduceVolume,Array.Empty<string>(),new OptimizationEnvelopeConstraints(1,2,1,2,1,2));
        var baseline=new SolidGeometryMetrics(100,100,2,2,2);
        var result=ScalarJewelleryOptimizer.Search(request,baseline,v=>new SolidGeometryMetrics(50,50,3,2,2),null,CancellationToken.None);
        Assert.Empty(result.Alternatives);Assert.Contains(result.Diagnostics,d=>d.Contains("dimension constraints"));
    }
    [Fact]public void EnvelopeAllowsConstrainedImprovement()
    {
        var request=new ScalarOptimizationRequest("width",2,1,3,3,0.9,JewelleryOptimizationObjective.ReduceVolume,Array.Empty<string>(),new OptimizationEnvelopeConstraints(1,2,1,2,1,2));
        var result=ScalarJewelleryOptimizer.Search(request,new SolidGeometryMetrics(100,100,2,2,2),v=>new SolidGeometryMetrics(50,50,1,2,2),null,CancellationToken.None);
        Assert.NotEmpty(result.Alternatives);Assert.All(result.Alternatives,a=>Assert.True(request.Envelope!.Allows(a.Metrics)));
    }
}
