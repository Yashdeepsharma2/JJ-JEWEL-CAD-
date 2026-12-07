using JJ.JewelCad.AI;
using Xunit;
namespace JJ.JewelCad.Customer.Tests;
public sealed class CadWorkflowDefinitionTests
{
    private const string Proposal="""{"schemaVersion":1,"tool":"OriginalMotif","parameters":{"schemaVersion":1,"radiusMm":10,"bandWidthMm":2,"thicknessMm":1,"waveAmplitudeMm":1,"lobes":6,"samples":72,"phaseDegrees":0},"assumptions":[],"unknowns":[]}""";
    private static CadWorkflowNode Node()=>new(Guid.NewGuid(),"Motif",Proposal,Array.Empty<Guid>(),true);
    private static CadWorkflowDefinition Definition(params CadWorkflowNode[] nodes)=>new(1,Guid.NewGuid(),1,"CAD sequence","Independent geometry only",nodes.Length==0?new[]{Node()}:nodes);
    [Fact]public void RoundTrip(){var d=Definition();Assert.Equal(CadWorkflowDefinitions.Digest(d),CadWorkflowDefinitions.Digest(CadWorkflowDefinitions.Parse(CadWorkflowDefinitions.Serialize(d))));}
    [Fact]public void EmptyIdentityRefused()=>Assert.Throws<ArgumentException>(()=>CadWorkflowDefinitions.Serialize(Definition() with{WorkflowId=Guid.Empty}));
    [Fact]public void UnsupportedSchemaRefused()=>Assert.Throws<ArgumentException>(()=>CadWorkflowDefinitions.Serialize(Definition() with{SchemaVersion=2}));
    [Fact]public void DuplicateNodesRefused(){var n=Node();Assert.Throws<ArgumentException>(()=>CadWorkflowDefinitions.Serialize(Definition(n,n)));}
    [Fact]public void OversizeImportRefused()=>Assert.Throws<ArgumentException>(()=>CadWorkflowDefinitions.Parse(new string('x',240001)));
    [Fact]public void VersionChangeInvalidatesDigest(){var d=Definition();Assert.NotEqual(CadWorkflowDefinitions.Digest(d),CadWorkflowDefinitions.Digest(d with{Version=2}));}
    [Fact]public void NodeEditInvalidatesDigest(){var d=Definition();Assert.NotEqual(CadWorkflowDefinitions.Digest(d),CadWorkflowDefinitions.Digest(d with{Nodes=new[]{d.Nodes[0] with{Name="Edited"}}}));}
    [Fact]public void ChangedDocumentRefusesApproval(){var d=Definition();Assert.False(CadWorkflowDefinitions.MatchesApproval(d,CadWorkflowDefinitions.Digest(d),"a","r","b","r"));}
    [Fact]public void ChangedRevisionRefusesApproval(){var d=Definition();Assert.False(CadWorkflowDefinitions.MatchesApproval(d,CadWorkflowDefinitions.Digest(d),"a","r","a","new"));}
    [Fact]public void SameDefinitionAndContextMatchesDigest(){var d=Definition();Assert.True(CadWorkflowDefinitions.MatchesApproval(d,CadWorkflowDefinitions.Digest(d),"a","r","a","r"));}
    [Fact]public void UnknownPropertyRefused(){var json=CadWorkflowDefinitions.Serialize(Definition());Assert.Throws<ArgumentException>(()=>CadWorkflowDefinitions.Parse(json.Replace("\"schemaVersion\":1","\"script\":\"bad\",\"schemaVersion\":1")));}
    [Fact]public void DuplicatePropertyRefused(){var json=CadWorkflowDefinitions.Serialize(Definition());Assert.Throws<ArgumentException>(()=>CadWorkflowDefinitions.Parse(json.Replace("\"schemaVersion\":1","\"schemaVersion\":1,\"schemaVersion\":1")));}
    [Fact]public void CancelledReviewStops(){var d=Definition();Assert.Throws<OperationCanceledException>(()=>CadWorkflowDefinitions.Review(d,true,new CancellationToken(true)));}
    [Fact]public void IndependentDefinitionCanEnterReview()=>Assert.True(CadWorkflowDefinitions.Review(Definition(),true).CanReview);
    [Fact]public void OrderingReusesPlanner(){var a=Node();var b=Node() with{Dependencies=new[]{a.NodeId}};Assert.Equal(new[]{a.NodeId,b.NodeId},CadWorkflowDefinitions.Review(Definition(b,a),true).OrderedNodes);}
    [Fact]public void CycleRefused(){var a=Node();var b=Node() with{Dependencies=new[]{a.NodeId}};a=a with{Dependencies=new[]{b.NodeId}};Assert.False(CadWorkflowDefinitions.Review(Definition(a,b),true).CanReview);}
    [Fact]public void DisabledRequiredInputRefused(){var a=Node() with{Enabled=false};var b=Node() with{Dependencies=new[]{a.NodeId}};Assert.False(CadWorkflowDefinitions.Review(Definition(a,b),true).CanReview);}
    [Fact]public void MissingDependencyRefused(){var a=Node() with{Dependencies=new[]{Guid.NewGuid()}};Assert.False(CadWorkflowDefinitions.Review(Definition(a),true).CanReview);}
    [Fact]public void MissingEnabledFieldRefused(){var text=CadWorkflowDefinitions.Serialize(Definition());Assert.Throws<ArgumentException>(()=>CadWorkflowDefinitions.Parse(text.Replace(",\"enabled\":true",string.Empty)));}
}
