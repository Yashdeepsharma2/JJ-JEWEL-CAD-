using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class AssemblyOrchestrationTests
{
    private static SmartComponentConfiguration Node() => new(1,Guid.NewGuid(),"prong-round",1,
        SmartComponentCatalogue.Standard().Resolve("prong-round",1).DefaultValues.ToDictionary(p=>p.Key,p=>p.Value),0,0,0,0,Array.Empty<Guid>());
    private static JewelleryAssemblyPlan Plan(params SmartComponentConfiguration[] nodes)=>new(1,Guid.NewGuid(),"document/revision",nodes,Array.Empty<AssemblyPlanRelationship>(),Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>());
    [Fact] public void IntentNeverFillsMissingDimensions()
    {var result=JewelleryIntentReader.Read("oval ring in platinum with 6 prongs");Assert.Contains(result.Unknowns,x=>x.StartsWith("shank width"));Assert.DoesNotContain(result.ExplicitFacts,x=>x.Field=="shank width");Assert.Contains(result.ExplicitFacts,x=>x.Field=="prongCount"&&x.Value=="6");}
    [Fact] public void ConflictingMentionsNeedClarification()
    {var result=JewelleryIntentReader.Read("oval stone not round");Assert.Contains(result.Unknowns,x=>x.StartsWith("stoneShape"));}
    [Fact] public void ExplicitMillimetresRetainEvidence()
    {var result=JewelleryIntentReader.Read("ring shank width 2.5 mm");Assert.Contains(result.ExplicitFacts,x=>x.Field=="shank width"&&x.Evidence=="shank width 2.5 mm");}
    [Fact] public void DiscoveryReturnsOnlyResolvableIds()
    {var c=SmartComponentCatalogue.Standard();var results=SmartComponentDiscovery.Find(c,new("prong",null,null,new(),Array.Empty<string>()));Assert.NotEmpty(results);foreach(var r in results)Assert.NotNull(c.Resolve(r.ComponentId,r.Version));}
    [Fact] public void UnknownRequiredParameterHasNoCandidates()
    {Assert.Empty(SmartComponentDiscovery.Find(SmartComponentCatalogue.Standard(),new("",null,null,new(){{"arbitrary-script",1}},Array.Empty<string>())));}
    [Fact] public void UnknownIdRejectedInPlan()
    {var n=Node() with{DefinitionId="invented"};Assert.False(JewelleryAssemblyPlanValidator.Validate(Plan(n),SmartComponentCatalogue.Standard()).IsValid);}
    [Fact] public void DisconnectedObjectsAreNotAnAssembly()
    {var r=JewelleryAssemblyPlanValidator.Validate(Plan(Node(),Node()),SmartComponentCatalogue.Standard());Assert.Contains(r.Errors,x=>x.Contains("Disconnected"));}
    [Fact] public void DuplicateIdentityRejected()
    {var n=Node();Assert.False(JewelleryAssemblyPlanValidator.Validate(Plan(n,n),SmartComponentCatalogue.Standard()).IsValid);}
    [Fact] public void UnknownsBlockPlans()
    {var p=Plan(Node()) with{Unknowns=new[]{"stone size"}};Assert.False(JewelleryAssemblyPlanValidator.Validate(p,SmartComponentCatalogue.Standard()).IsValid);}
    [Fact] public void CyclicDependenciesRejected()
    {var a=Node();var b=Node();a=a with{Dependencies=new[]{b.InstanceId}};b=b with{Dependencies=new[]{a.InstanceId}};var r=JewelleryAssemblyPlanValidator.Validate(Plan(a,b),SmartComponentCatalogue.Standard());Assert.Contains(r.Errors,x=>x.Contains("Cyclic"));}
    [Fact] public void SingleNodeHasDeterministicOrderNotExecutionAuthority()
    {var n=Node();var p=Plan(n);var r=JewelleryAssemblyPlanValidator.Validate(p,SmartComponentCatalogue.Standard());Assert.True(r.IsValid);Assert.Equal(n.InstanceId,Assert.Single(r.DependencyOrder));Assert.Contains(r.Warnings,x=>x.Contains("unavailable"));}
    [Fact] public void NestedPlacementAppliesNearestParentBeforeRoot()
    {
        var source=StandardComponentLibrary.CreateAll().First();
        var root=new AssemblyNode("root",source,new ComponentPlacement(10,0,0,0,0,Math.PI/2));
        var parent=new AssemblyNode("parent",source,ComponentPlacement.At(2,0,0),parentNodeId:"root");
        var child=new AssemblyNode("child",source,ComponentPlacement.At(1,0,0),parentNodeId:"parent");
        var local=source.BuildMesh().Vertices[0];
        var placed=new ComponentAssembly("test","nested",new[]{root,parent,child},"root").BuildPlacedMeshes()["child"].Vertices[0];
        Assert.Equal(10-local.Y,placed.X,7);Assert.Equal(local.X+3,placed.Y,7);Assert.Equal(local.Z,placed.Z,7);
    }
}
