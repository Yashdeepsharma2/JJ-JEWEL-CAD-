using Xunit;
namespace JJ.JewelCad.Domain.Tests;

/// <summary>Numerical fixtures, not Rhino geometry or engineering acceptance.</summary>
public sealed class MultiParameterOptimizationTests
{
    private static SolidGeometryMetrics Baseline()=>new(100,100,10,10,10);
    private static MultiParameterOptimizationRequest Request(double? wall=null,double? clearance=null)=>new(
        new[]{new OptimizationAxis("width",new[]{1d,2d,3d})},new[]{OptimizationMetric.VolumeMm3,OptimizationMetric.AreaMm2},new[]{"ringSize"},3,0.5,minimumMeasuredWallMm:wall,minimumMeasuredClearanceMm:clearance);
    [Fact]public async Task ParetoTradeoffsAreRetainedWithoutHiddenWeights()
    {
        var result=await MultiParameterJewelleryOptimizer.SearchAsync(Request(),Baseline(),(v,t)=>Task.FromResult(new OptimizationGeometryEvidence(new SolidGeometryMetrics(50+v["width"],100-v["width"],10,10,10),null,null)),CancellationToken.None);
        Assert.Equal(3,result.ParetoFront.Count);Assert.Equal(3,result.Evaluations);
    }
    [Fact]public async Task DominatedAlternativesAreRemoved()
    {
        var result=await MultiParameterJewelleryOptimizer.SearchAsync(Request(),Baseline(),(v,t)=>Task.FromResult(new OptimizationGeometryEvidence(new SolidGeometryMetrics(50+v["width"],50+v["width"],10,10,10),null,null)),CancellationToken.None);
        Assert.Single(result.ParetoFront);Assert.Equal(1d,result.ParetoFront[0].Values["width"]);
    }
    [Fact]public async Task MissingWallEvidenceCannotPassEngineeringConstraint()
    {
        var result=await MultiParameterJewelleryOptimizer.SearchAsync(Request(wall:0.8),Baseline(),(v,t)=>Task.FromResult(new OptimizationGeometryEvidence(Baseline(),null,2)),CancellationToken.None);
        Assert.Empty(result.ParetoFront);Assert.Equal(3,result.Diagnostics.Count(d=>d.Contains("Missing or failing measured wall")));
    }
    [Fact]public async Task FailingClearanceCannotBeTradedForVolume()
    {
        var result=await MultiParameterJewelleryOptimizer.SearchAsync(Request(clearance:0.2),Baseline(),(v,t)=>Task.FromResult(new OptimizationGeometryEvidence(new SolidGeometryMetrics(50,50,10,10,10),1,0.1)),CancellationToken.None);
        Assert.Empty(result.ParetoFront);
    }
    [Fact]public async Task ExplicitMeasuredLimitsPassAtBoundary()
    {
        var result=await MultiParameterJewelleryOptimizer.SearchAsync(Request(wall:1,clearance:0.2),Baseline(),(v,t)=>Task.FromResult(new OptimizationGeometryEvidence(Baseline(),1,0.2)),CancellationToken.None);
        Assert.NotEmpty(result.ParetoFront);
    }
    [Fact]public void OverBudgetCartesianGridIsRefusedNotTruncated()=>Assert.Throws<DomainValidationException>(()=>new MultiParameterOptimizationRequest(new[]{new OptimizationAxis("x",new[]{1d,2d}),new OptimizationAxis("y",new[]{1d,2d})},new[]{OptimizationMetric.VolumeMm3},Array.Empty<string>(),3,0.5));
    [Fact]public void FixedNamesAreCaseInsensitive()=>Assert.Throws<DomainValidationException>(()=>new MultiParameterOptimizationRequest(new[]{new OptimizationAxis("RingSize",new[]{1d})},new[]{OptimizationMetric.VolumeMm3},new[]{"ringsize"},1,0.5));
    [Fact]public void DuplicateAxesAreRefused()=>Assert.Throws<DomainValidationException>(()=>new MultiParameterOptimizationRequest(new[]{new OptimizationAxis("x",new[]{1d}),new OptimizationAxis("X",new[]{2d})},new[]{OptimizationMetric.VolumeMm3},Array.Empty<string>(),1,0.5));
    [Fact]public async Task CancellationReturnsNoPartialResult()
    {
        using var cts=new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>MultiParameterJewelleryOptimizer.SearchAsync(Request(),Baseline(),(v,t)=>{cts.Cancel();return Task.FromResult(new OptimizationGeometryEvidence(Baseline(),null,null));},cts.Token));
    }
    [Fact]public async Task UnexpectedEvaluatorFailureAbortsNotSilentlySkipped()=>await Assert.ThrowsAsync<InvalidOperationException>(()=>MultiParameterJewelleryOptimizer.SearchAsync(Request(),Baseline(),(v,t)=>throw new InvalidOperationException("fixture"),CancellationToken.None));
    [Fact]public async Task RankingsAreReproducible()
    {
        Task<OptimizationGeometryEvidence> Eval(IReadOnlyDictionary<string,double> v,CancellationToken t)=>Task.FromResult(new OptimizationGeometryEvidence(new SolidGeometryMetrics(50+v["width"],100-v["width"],10,10,10),null,null));
        var a=await MultiParameterJewelleryOptimizer.SearchAsync(Request(),Baseline(),Eval,CancellationToken.None);var b=await MultiParameterJewelleryOptimizer.SearchAsync(Request(),Baseline(),Eval,CancellationToken.None);
        Assert.Equal(a.ParetoFront.Select(x=>x.Values["width"]),b.ParetoFront.Select(x=>x.Values["width"]));
    }
    [Fact]public void SettingDimensionsPreserveTolerance(){var s=new SettingDimensions(1,3,0.1,0.02,1);var r=SettingOptimizationRecipe.ApplyDimensions(s,new Dictionary<string,double>{{"wallMm",0.8}});Assert.Equal(0.8,r.WallThickness);Assert.Equal(s.Tolerance,r.Tolerance);Assert.Equal(s.Height,r.Height);}
    [Fact]public void ProngOptimizationPreservesCountLayoutAndGrip(){var s=ProngSettingConfiguration.Default;var r=SettingOptimizationRecipe.ApplyProngs(s,new Dictionary<string,double>{{"diameterMm",0.7}});Assert.Equal(s.ProngCount,r.ProngCount);Assert.Equal(s.Layout,r.Layout);Assert.Equal(s.GirdleGripMillimeters,r.GirdleGripMillimeters);Assert.Equal(0.7,r.Prong.DiameterMillimeters);}
    [Fact]public void ProngCountCannotBeSearched()=>Assert.Throws<DomainValidationException>(()=>SettingOptimizationRecipe.ApplyProngs(ProngSettingConfiguration.Default,new Dictionary<string,double>{{"count",6}}));
    private static Length Mm(double value)=>Length.From(value,LengthUnit.Millimeters);
    private static RingDesignParameters Ring()=>new(RingStyleKind.Solitaire,Mm(17),new RingShankParameters(RingShankKind.Straight,Mm(3.6),Mm(1.8)),new RingShoulderParameters(RingShoulderKind.Plain,Mm(6),Mm(1.6),Mm(1.4),Mm(2)),new RingHeadParameters(RingHeadKind.Raised,Mm(1.2)),new StoneArrangementParameters(StoneArrangementKind.SingleCenter,centerStone:new GemstoneParameters(StoneCutKind.Round,Mm(6.5),Mm(6.5),Mm(3.9))),"Gold","Fixture");
    [Fact]public void RingSearchPreservesSizeStyleStonesAndShoulders()
    {
        var original=Ring();var changed=RingOptimizationRecipe.Apply(original,new Dictionary<string,double>{{"shank.widthMm",3.4},{"head.heightMm",1.3}});
        Assert.Equal(original.InnerDiameter,changed.InnerDiameter);Assert.Equal(original.Style,changed.Style);Assert.Same(original.Stones.CenterStone,changed.Stones.CenterStone);Assert.Same(original.Shoulders,changed.Shoulders);Assert.Equal(original.Shank.Symmetric,changed.Shank.Symmetric);Assert.Equal(3.4,changed.Shank.Width.Millimeters);Assert.Equal(1.3,changed.Head.HeightAboveShank.Millimeters);
    }
    [Fact]public void RingSizeCannotBeSearched()=>Assert.Throws<DomainValidationException>(()=>RingOptimizationRecipe.Apply(Ring(),new Dictionary<string,double>{{"innerDiameterMm",18}}));
    [Fact]public void WrongHeadFamilyCannotAcquireBezelWallSearch()=>Assert.Throws<DomainValidationException>(()=>RingOptimizationRecipe.Apply(Ring(),new Dictionary<string,double>{{"head.bezelWallMm",0.5}}));
    [Fact]public void RingInvalidWidthIsRefusedByExistingValidation()=>Assert.Throws<DomainValidationException>(()=>RingOptimizationRecipe.Apply(Ring(),new Dictionary<string,double>{{"shank.widthMm",0}}));
    [Fact]public void AssemblyAdapterPreservesStoneSizePlacementCountAndIdentity()
    {
        var original=new JJ.JewelCad.Domain.AiDesign.JewelleryDesignSpecification(1,Guid.NewGuid(),JJ.JewelCad.Domain.AiDesign.JewelleryDesignCategory.Ring,"Fixture",JJ.JewelCad.Domain.AiDesign.DesignMetal.YellowGold,0.75,18,JewelleryProfileKind.Flat,2,1.8,0,8,6,4.2,0,0,0,12,6,0.8,1.1,2.4,0.45,0.25,0.6,0.3,0.05,Array.Empty<string>(),Array.Empty<string>(),0.8);
        var changed=AssemblyOptimizationRecipe.Apply(original,new Dictionary<string,double>{{"shank.widthMm",1.9},{"prong.diameterMm",0.75}});
        Assert.Equal(original.DesignId,changed.DesignId);Assert.Equal(original.InnerDiameterMm,changed.InnerDiameterMm);Assert.Equal(original.ShankProfile,changed.ShankProfile);Assert.Equal(original.StoneLengthMm,changed.StoneLengthMm);Assert.Equal(original.StoneWidthMm,changed.StoneWidthMm);Assert.Equal(original.StoneHeightMm,changed.StoneHeightMm);Assert.Equal(original.StoneGirdleZmm,changed.StoneGirdleZmm);Assert.Equal(original.ProngCount,changed.ProngCount);Assert.Equal(original.GripMm,changed.GripMm);Assert.Equal(original.SeatDepthMm,changed.SeatDepthMm);Assert.Equal(1.9,changed.ShankWidthMm);Assert.Equal(0.75,changed.ProngDiameterMm);
        Assert.Throws<DomainValidationException>(()=>AssemblyOptimizationRecipe.Apply(original,new Dictionary<string,double>{{"stoneLengthMm",7}}));
    }
}
