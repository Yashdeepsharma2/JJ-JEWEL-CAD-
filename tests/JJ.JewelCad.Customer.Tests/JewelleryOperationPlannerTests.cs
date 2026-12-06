using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using Xunit;
namespace JJ.JewelCad.Customer.Tests;
public sealed class JewelleryOperationPlannerTests
{
    private const string Json="""{"schemaVersion":1,"tool":"Pattern","parameters":{"kind":"Linear","copies":2,"pitchOrRadiusMm":3,"centreXmm":0,"centreYmm":0,"centreZmm":0,"startAngleDegrees":0},"assumptions":[],"unknowns":[]}""";
    private static JewelleryOperationPlanner Planner(bool available=true)=>new(new[]{new JewelleryEngineCapability(NativeProposalTool.Pattern,available,"Typed parameters and actual selection","Local review")});
    private static JewelleryPlannedOperation Op(Guid? id=null,Guid[]? deps=null,string? json=null)=>new(id??Guid.NewGuid(),NativeProposalTool.Pattern,json??Json,deps??Array.Empty<Guid>());
    [Fact]public void RegisteredToolCanEnterReview(){var r=Planner().Review(new[]{Op()},false,default);Assert.True(r.CanEnterLocalReview);Assert.NotEmpty(r.Warnings);}
    [Fact]public void UnavailableEngineRefused()=>Assert.False(Planner(false).Review(new[]{Op()},true,default).CanEnterLocalReview);
    [Fact]public void UnregisteredEngineRefused()=>Assert.False(new JewelleryOperationPlanner(Array.Empty<JewelleryEngineCapability>()).Review(new[]{Op()},true,default).CanEnterLocalReview);
    [Fact]public void TopologicalOrder(){var a=Op();var b=Op(deps:new[]{a.OperationId});var r=Planner().Review(new[]{b,a},true,default);Assert.Equal(new[]{a.OperationId,b.OperationId},r.OrderedOperations);}
    [Fact]public void CycleRefused(){var a=Guid.NewGuid();var b=Guid.NewGuid();Assert.False(Planner().Review(new[]{Op(a,new[]{b}),Op(b,new[]{a})},true,default).CanEnterLocalReview);}
    [Fact]public void MissingDependencyRefused()=>Assert.False(Planner().Review(new[]{Op(deps:new[]{Guid.NewGuid()})},true,default).CanEnterLocalReview);
    [Fact]public void DuplicateOperationsRefused(){var a=Op();Assert.False(Planner().Review(new[]{a,a},true,default).CanEnterLocalReview);}
    [Fact]public void UnknownsBlock()=>Assert.False(Planner().Review(new[]{Op(json:Json.Replace("\"unknowns\":[]","\"unknowns\":[\"Missing pitch\"]"))},true,default).CanEnterLocalReview);
    [Fact]public void AssumptionsRequireReview(){var ops=new[]{Op(json:Json.Replace("\"assumptions\":[]","\"assumptions\":[\"Proposed pitch\"]"))};Assert.False(Planner().Review(ops,false,default).CanEnterLocalReview);Assert.True(Planner().Review(ops,true,default).CanEnterLocalReview);}
    [Fact]public void ToolPayloadMismatchRefused(){var o=Op() with{Tool=NativeProposalTool.Bangle};Assert.False(Planner().Review(new[]{o},true,default).CanEnterLocalReview);}
    [Fact]public void BadTypedParametersRefused()=>Assert.False(Planner().Review(new[]{Op(json:Json.Replace("\"copies\":2","\"copies\":0"))},true,default).CanEnterLocalReview);
    [Fact]public void CancellationObserved(){using var c=new CancellationTokenSource();c.Cancel();Assert.Throws<OperationCanceledException>(()=>Planner().Review(new[]{Op()},true,c.Token));}
    [Fact]public void BoundedPlans()=>Assert.False(Planner().Review(Enumerable.Range(0,33).Select(_=>Op()).ToArray(),true,default).CanEnterLocalReview);
}
