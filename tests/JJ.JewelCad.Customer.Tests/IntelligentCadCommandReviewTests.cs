using JJ.JewelCad.AI;
using Xunit;
namespace JJ.JewelCad.Customer.Tests;
public sealed class IntelligentCadCommandReviewTests
{
    private const string Json="""{"schemaVersion":1,"tool":"Pattern","parameters":{"kind":"Linear","copies":2,"pitchOrRadiusMm":3,"centreXmm":0,"centreYmm":0,"centreZmm":0,"startAngleDegrees":0},"assumptions":[],"unknowns":[]}""";
    private static CadCommandContext Context()=>new("document","revision","Millimeters",.001,new[]{new CadCommandObject(Guid.NewGuid(),"Brep","Selected component","Jewellery",true)});
    private static IntelligentCommandReview Run(CadCommandContext a,CadCommandContext b,bool confirm=true)=>IntelligentCadCommandReview.Review(NativeToolProposal.Parse(Json),a,b,confirm);
    [Fact]public void ExplicitTargetsEnterReviewOnly(){var c=Context();Assert.True(Run(c,c).CanReview);Assert.NotEmpty(Run(c,c).Warnings);}
    [Fact]public void StaleRevisionRefused(){var c=Context();Assert.False(Run(c,c with{Revision="changed"}).CanReview);}
    [Fact]public void WrongDocumentRefused(){var c=Context();Assert.False(Run(c,c with{DocumentId="other"}).CanReview);}
    [Fact]public void ChangedToleranceRefused(){var c=Context();Assert.False(Run(c,c with{AbsoluteTolerance=.01}).CanReview);}
    [Fact]public void AmbiguousSelectionRefused(){var c=Context();Assert.False(Run(c,c,false).CanReview);}
    [Fact]public void EmptyPatternTargetsRefused(){var c=Context() with{Selection=Array.Empty<CadCommandObject>()};Assert.False(Run(c,c).CanReview);}
    [Fact]public void ChangedSelectionRefused(){var c=Context();Assert.False(Run(c,Context()).CanReview);}
    [Fact]public void LockedTargetRefused(){var c=Context();c=c with{Selection=new[]{c.Selection[0] with{Editable=false}}};Assert.False(Run(c,c).CanReview);}
    [Fact]public void WrongUnitsRefused(){var c=Context() with{Units="Inches"};Assert.False(Run(c,c).CanReview);}
    [Fact]public void DuplicateIdsInvalid(){var c=Context();c=c with{Selection=new[]{c.Selection[0],c.Selection[0]}};Assert.Throws<ArgumentException>(()=>Run(c,c));}
    [Fact]public void CancellationStopsReview(){var c=Context();Assert.Throws<OperationCanceledException>(()=>IntelligentCadCommandReview.Review(NativeToolProposal.Parse(Json),c,c,true,new CancellationToken(true)));}
    [Fact]public void MissingInputsBlock(){var c=Context();var p=NativeToolProposal.Parse(Json.Replace("\"unknowns\":[]","\"unknowns\":[\"Which axis?\"]"));Assert.False(IntelligentCadCommandReview.Review(p,c,c,true).CanReview);}
}
