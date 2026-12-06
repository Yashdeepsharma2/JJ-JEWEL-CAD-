using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class JewelleryDesignModificationPlanTests
{
    private static readonly Guid Target=Guid.Parse("109bc6cb-0e83-4573-a173-850c947149e6");
    private static readonly Guid Other=Guid.Parse("64c90893-d5af-4602-96ca-820d7c79d37b");
    private static JewelleryEditingContext Context(string revision="doc:1",Guid? target=null,Guid[]? dependencies=null)=>new("doc",revision,target??Target,"component","OriginalMotif",new Dictionary<string,double>{{"thicknessMm",1},{"radiusMm",10}},new[]{Other},dependencies??Array.Empty<Guid>());
    private static JewelleryDesignModificationPlan Plan(JewelleryEditingContext? c=null,string[]? assumptions=null,string[]? unknowns=null)=>new(c??Context(),new("thicknessMm",JewelleryParameterEditMode.Decrease,0.2),assumptions??Array.Empty<string>(),unknowns??Array.Empty<string>());
    [Fact]public void OneScalarChangesOthersPreserved(){var p=Plan();Assert.Equal(0.8,p.ProposedValues["thicknessMm"],9);Assert.Equal(10,p.ProposedValues["radiusMm"]);Assert.Equal(Target,p.Context.ObjectId);Assert.Equal(Other,Assert.Single(p.Context.Unaffected));}
    [Fact]public void CurrentAuthorizedContextAccepted()=>Plan().ValidateContext(Context(),false);
    [Fact]public void StaleRevisionRefused()=>Assert.Throws<DomainValidationException>(()=>Plan().ValidateContext(Context("doc:2"),true));
    [Fact]public void WrongTargetRefused()=>Assert.Throws<DomainValidationException>(()=>Plan().ValidateContext(Context(target:Guid.NewGuid()),true));
    [Fact]public void UnknownParameterRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryDesignModificationPlan(Context(),new("script",JewelleryParameterEditMode.Set,1),Array.Empty<string>(),Array.Empty<string>()));
    [Fact]public void AssumptionsRequireExplicitReview()=>Assert.Throws<DomainValidationException>(()=>Plan(assumptions:new[]{"Unverified image proportion"}).ValidateContext(Context(),false));
    [Fact]public void ReviewedAssumptionsRetained(){var p=Plan(assumptions:new[]{"Unverified image proportion"});p.ValidateContext(Context(),true);Assert.Single(p.Assumptions);}
    [Fact]public void UnknownDimensionsBlock()=>Assert.Throws<DomainValidationException>(()=>Plan(unknowns:new[]{"Need mm amount"}).ValidateContext(Context(),true));
    [Fact]public void DependenciesBlockScalarOverwrite(){var c=Context(dependencies:new[]{Guid.NewGuid()});Assert.Throws<DomainValidationException>(()=>Plan(c).ValidateContext(c,true));}
    [Fact]public void ForgedModeRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryDesignModificationPlan(Context(),new("thicknessMm",(JewelleryParameterEditMode)99,1),Array.Empty<string>(),Array.Empty<string>()));
    [Fact]public void NoOpRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryDesignModificationPlan(Context(),new("thicknessMm",JewelleryParameterEditMode.Set,1),Array.Empty<string>(),Array.Empty<string>()));
    [Fact]public void NonfiniteRefused()=>Assert.Throws<DomainValidationException>(()=>new JewelleryDesignModificationPlan(Context(),new("thicknessMm",JewelleryParameterEditMode.Set,double.NaN),Array.Empty<string>(),Array.Empty<string>()));
    [Fact]public void BaselineAndBoundaryAreCopied(){var values=new Dictionary<string,double>{{"thicknessMm",1}};var ids=new[]{Other};var c=new JewelleryEditingContext("doc","r",Target,"component","motif",values,ids,Array.Empty<Guid>());values["thicknessMm"]=99;ids[0]=Guid.NewGuid();Assert.Equal(1,c.Values["thicknessMm"]);Assert.Equal(Other,c.Unaffected[0]);}
    [Fact]public void UnaffectedBoundaryCannotIncludeTarget()=>Assert.Throws<DomainValidationException>(()=>new JewelleryEditingContext("doc","r",Target,"component","motif",new Dictionary<string,double>{{"a",1}},new[]{Target},Array.Empty<Guid>()));
    [Fact]public void BoundaryChangesRefused(){var actual=new JewelleryEditingContext("doc","doc:1",Target,"component","OriginalMotif",Context().Values,Array.Empty<Guid>(),Array.Empty<Guid>());Assert.Throws<DomainValidationException>(()=>Plan().ValidateContext(actual,true));}
}
