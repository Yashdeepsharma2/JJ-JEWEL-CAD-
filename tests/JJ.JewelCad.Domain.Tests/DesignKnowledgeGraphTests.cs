using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Knowledge;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class DesignKnowledgeGraphTests
{
    private static KnowledgeObjectObservation O(Guid? instance=null,params Guid[] dependencies)=>new(Guid.NewGuid(),Guid.NewGuid(),"Object",instance,dependencies);
    private static DesignKnowledgeGraph G(params KnowledgeObjectObservation[] rows)=>new("doc","rev",rows);
    [Fact]public void ActualLayerReferenceProducesEvidence(){var o=O();var g=G(o);Assert.Equal(2,g.Nodes.Count);var edge=Assert.Single(g.Edges);Assert.Equal(KnowledgeEvidence.RhinoLayerReference,edge.Evidence);}
    [Fact]public void SharedLayerNodeNotDuplicated(){var a=O();var b=O() with{LayerId=a.LayerId};Assert.Equal(3,G(a,b).Nodes.Count);}
    [Fact]public void DeclaredDependencyResolves(){var instance=Guid.NewGuid();var a=O(instance);var b=O(Guid.NewGuid(),instance);var g=G(a,b);Assert.Single(g.Edges.Where(e=>e.Relation==DesignKnowledgeRelation.DependsOn));Assert.Empty(g.Unresolved);}
    [Fact]public void MissingInstanceNotFabricated(){var g=G(O(Guid.NewGuid(),Guid.NewGuid()));Assert.Single(g.Unresolved);Assert.Empty(g.Edges.Where(e=>e.Relation==DesignKnowledgeRelation.DependsOn));}
    [Fact]public void DuplicateInstanceNotResolved(){var id=Guid.NewGuid();var g=G(O(id),O(id),O(Guid.NewGuid(),id));Assert.Equal(3,g.Unresolved.Count);Assert.Empty(g.Edges.Where(e=>e.Relation==DesignKnowledgeRelation.DependsOn));}
    [Fact]public void DuplicateObjectsRefused(){var a=O();Assert.Throws<DomainValidationException>(()=>G(a,a));}
    [Fact]public void DependencyNeedsMetadataEvidence()=>Assert.Throws<DomainValidationException>(()=>G(O(null,Guid.NewGuid())));
    [Fact]public void TraversalDirection(){var id=Guid.NewGuid();var a=O(id);var b=O(Guid.NewGuid(),id);var g=G(a,b);Assert.Equal(DesignKnowledgeGraph.ObjectKey(b.ObjectId),Assert.Single(g.Traverse(DesignKnowledgeGraph.ObjectKey(a.ObjectId),DesignKnowledgeRelation.DependsOn,true,32,"doc","rev")).Id);}
    [Fact]public void StaleQueryRefused(){var a=O();var g=G(a);Assert.Throws<DomainValidationException>(()=>g.Traverse(DesignKnowledgeGraph.ObjectKey(a.ObjectId),DesignKnowledgeRelation.BelongsTo,false,1,"doc","new"));}
    [Fact]public void CancellationStopsTraversal(){var a=O();var g=G(a);Assert.Throws<OperationCanceledException>(()=>g.Traverse(DesignKnowledgeGraph.ObjectKey(a.ObjectId),DesignKnowledgeRelation.BelongsTo,false,1,"doc","rev",new CancellationToken(true)));}
    [Fact]public void CyclesTerminateWithoutClaimingValidAssembly(){var i=Guid.NewGuid();var j=Guid.NewGuid();var a=O(i,j);var b=O(j,i);var g=G(a,b);Assert.Single(g.Traverse(DesignKnowledgeGraph.ObjectKey(a.ObjectId),DesignKnowledgeRelation.DependsOn,false,32,"doc","rev"));}
    [Fact]public void GraphBudgetRefused()=>Assert.Throws<DomainValidationException>(()=>new DesignKnowledgeGraph("doc","rev",Enumerable.Range(0,1001).Select(_=>O())));
}
