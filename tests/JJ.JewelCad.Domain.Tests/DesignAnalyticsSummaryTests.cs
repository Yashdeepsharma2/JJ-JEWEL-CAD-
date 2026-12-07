using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class DesignAnalyticsSummaryTests
{
    private static DesignObjectObservation O(string type="Brep",bool valid=true,string? category=null)=>new(Guid.NewGuid(),type,valid,category);
    [Fact]public void EmptyScope(){var s=new DesignAnalyticsSummary(Array.Empty<DesignObjectObservation>(),false);Assert.Equal(0,s.ObjectCount);Assert.Empty(s.GeometryTypes);}
    [Fact]public void CountsObservedTypes(){var s=new DesignAnalyticsSummary(new[]{O(),O(),O("Mesh")},false);Assert.Equal(3,s.ObjectCount);Assert.Equal(2,s.GeometryTypes["Brep"]);Assert.Equal(1,s.GeometryTypes["Mesh"]);}
    [Fact]public void UnknownsStayUnknown(){var s=new DesignAnalyticsSummary(new[]{O(),O("Mesh")},false);Assert.Equal(2,s.UnknownComponentObjects);Assert.Empty(s.RegisteredObjectCategories);}
    [Fact]public void MetadataCountsAreObjectCounts(){var s=new DesignAnalyticsSummary(new[]{O(category:"Ring"),O(category:"Ring"),O()},false);Assert.Equal(2,s.RegisteredObjectCategories["Ring"]);Assert.Equal(1,s.UnknownComponentObjects);}
    [Fact]public void InvalidCountNotIntegrityCertificate(){var s=new DesignAnalyticsSummary(new[]{O(valid:false),O()},false);Assert.Equal(1,s.InvalidObjectCount);}
    [Fact]public void PartialScopePreserved(){var s=new DesignAnalyticsSummary(new[]{O()},true);Assert.True(s.Truncated);Assert.Equal(1,s.ObjectCount);}
    [Fact]public void DuplicateObjectIdsRefused(){var o=O();Assert.Throws<DomainValidationException>(()=>new DesignAnalyticsSummary(new[]{o,o},false));}
    [Fact]public void EmptyObjectIdentityRefused()=>Assert.Throws<DomainValidationException>(()=>new DesignAnalyticsSummary(new[]{O() with{ObjectId=Guid.Empty}},false));
    [Fact]public void OversizedScopeRefused()=>Assert.Throws<DomainValidationException>(()=>new DesignAnalyticsSummary(Enumerable.Range(0,1001).Select(_=>O()),true));
    [Fact]public void MissingGeometryTypeRefused()=>Assert.Throws<DomainValidationException>(()=>new DesignAnalyticsSummary(new[]{O("")},false));
}
