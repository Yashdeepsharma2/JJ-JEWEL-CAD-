using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class SmartParameterChangeImpactTests
{
    private static readonly SmartComponentCatalogue Catalogue=SmartComponentCatalogue.Standard();
    private static SmartComponentConfiguration Instance(params Guid[] dependencies)
    {
        var d=Catalogue.Components.First(c=>c.SupportsNumericEditing&&c.DefaultValues.ContainsKey("diameter")&&c.DefaultValues.ContainsKey("wire"));
        return new(1,Guid.NewGuid(),d.ComponentId,d.Version,d.DefaultValues.ToDictionary(p=>p.Key,p=>p.Value),0,0,0,0,dependencies);
    }
    [Fact]public void IndependentPreviewDoesNotMutateSource(){var a=Instance();var old=a.Values["diameter"];var r=SmartParameterChangeImpact.Preview(new[]{a},Catalogue,a.InstanceId,"diameter",old+.1);Assert.True(r.CanReviewIndependentUpdate);Assert.Equal(old,a.Values["diameter"]);Assert.Equal(old+.1,r.Candidate.Values["diameter"]);}
    [Fact]public void DependentsRequireManualRules(){var a=Instance();var b=Instance(a.InstanceId);var r=SmartParameterChangeImpact.Preview(new[]{b,a},Catalogue,a.InstanceId,"diameter",a.Values["diameter"]+.1);Assert.False(r.CanReviewIndependentUpdate);Assert.Equal(new[]{a.InstanceId,b.InstanceId},r.Affected.Select(x=>x.InstanceId));Assert.True(r.Affected[1].RequiresManualIntervention);}
    [Fact]public void UpstreamDependencyBlocksIndependentExecution(){var a=Instance();var b=Instance(a.InstanceId);var r=SmartParameterChangeImpact.Preview(new[]{a,b},Catalogue,b.InstanceId,"diameter",b.Values["diameter"]+.1);Assert.False(r.CanReviewIndependentUpdate);}
    [Fact]public void UnknownParameterRefused(){var a=Instance();Assert.Throws<DomainValidationException>(()=>SmartParameterChangeImpact.Preview(new[]{a},Catalogue,a.InstanceId,"invented",1));}
    [Fact]public void UnchangedValueRefused(){var a=Instance();Assert.Throws<DomainValidationException>(()=>SmartParameterChangeImpact.Preview(new[]{a},Catalogue,a.InstanceId,"diameter",a.Values["diameter"]));}
    [Fact]public void InvalidCandidateRefusedAndOriginalPreserved(){var a=Instance();var old=a.Values["diameter"];Assert.Throws<DomainValidationException>(()=>SmartParameterChangeImpact.Preview(new[]{a},Catalogue,a.InstanceId,"diameter",-100));Assert.Equal(old,a.Values["diameter"]);}
    [Fact]public void CancellationStopsPreview(){var a=Instance();Assert.Throws<OperationCanceledException>(()=>SmartParameterChangeImpact.Preview(new[]{a},Catalogue,a.InstanceId,"diameter",7,new CancellationToken(true)));}
    [Fact]public void UnrelatedInstanceExcluded(){var a=Instance();var other=Instance();var r=SmartParameterChangeImpact.Preview(new[]{a,other},Catalogue,a.InstanceId,"diameter",a.Values["diameter"]+.1);Assert.Equal(a.InstanceId,Assert.Single(r.Affected).InstanceId);}
    [Fact]public void CycleRefusedBeforePreview(){var a=Instance();var b=Instance(a.InstanceId);a=a with{Dependencies=new[]{b.InstanceId}};Assert.Throws<DomainValidationException>(()=>SmartParameterChangeImpact.Preview(new[]{a,b},Catalogue,a.InstanceId,"diameter",7));}
}
