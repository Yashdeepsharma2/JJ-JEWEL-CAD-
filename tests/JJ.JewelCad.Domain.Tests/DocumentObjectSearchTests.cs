using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Search;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class DocumentObjectSearchTests
{
    private static IndexedCadObject O(string name="Stone",string layer="Gemstones")=>new(Guid.NewGuid(),name,layer,SearchGeometryKind.Brep,SearchMetadataState.Absent,null);
    private static DocumentObjectSearchIndex I(params IndexedCadObject[] rows)=>new("doc","revision",rows);
    [Fact]public void LiteralNameMatchHasEvidence(){var o=O("Oval sample");var r=Assert.Single(I(o).Find(new(ObjectSearchFilter.NameContains,"oval"),"doc","revision"));Assert.Equal(o.ObjectId,r.ObjectId);Assert.Contains("NameContains",r.Evidence);}
    [Fact]public void LayerMatchIsExact(){var i=I(O(layer:"Parent::Gemstones"));Assert.Empty(i.Find(new(ObjectSearchFilter.LayerEquals,"Gemstones"),"doc","revision"));Assert.Single(i.Find(new(ObjectSearchFilter.LayerEquals,"Parent::Gemstones"),"doc","revision"));}
    [Fact]public void BrepNotGemstoneIdentity(){var o=O();Assert.Empty(I(o).Find(new(ObjectSearchFilter.RegisteredCategory,"StoneSetting"),"doc","revision"));}
    [Fact]public void InvalidMetadataNotMissing(){var o=O() with{Metadata=SearchMetadataState.InvalidSmartConfiguration};Assert.Empty(I(o).Find(new(ObjectSearchFilter.MissingSmartMetadata,""),"doc","revision"));Assert.Single(I(o).Find(new(ObjectSearchFilter.InvalidSmartMetadata,""),"doc","revision"));}
    [Fact]public void ValidatedCategoryMatches(){var o=O() with{Metadata=SearchMetadataState.ValidatedSmartConfiguration,Category=ComponentCategory.Pendant};Assert.Single(I(o).Find(new(ObjectSearchFilter.RegisteredCategory,"Pendant"),"doc","revision"));}
    [Fact]public void UnsupportedShapeIntentRefused()=>Assert.Throws<DomainValidationException>(()=>LocalObjectSearchLanguage.Interpret("find all oval gemstones"));
    [Fact]public void ClosedGeometryLanguageWorks(){var q=LocalObjectSearchLanguage.Interpret("find all meshes");Assert.Equal(new ObjectSearchRequest(ObjectSearchFilter.Geometry,"Mesh"),q);}
    [Fact]public void DuplicateIdsRefused(){var o=O();Assert.Throws<DomainValidationException>(()=>I(o,o));}
    [Fact]public void WrongDocumentRefused()=>Assert.Throws<DomainValidationException>(()=>I(O()).Find(new(ObjectSearchFilter.All,""),"other","revision"));
    [Fact]public void StaleRevisionRefused()=>Assert.Throws<DomainValidationException>(()=>I(O()).Find(new(ObjectSearchFilter.All,""),"doc","changed"));
    [Fact]public void CancellationRefused()=>Assert.Throws<OperationCanceledException>(()=>I(O()).Find(new(ObjectSearchFilter.All,""),"doc","revision",new CancellationToken(true)));
    [Fact]public void NoIgnoredSuffixAllowed()=>Assert.Throws<DomainValidationException>(()=>I(O()).Find(new(ObjectSearchFilter.All,"oval only"),"doc","revision"));
    [Fact]public void UnsupportedCodeRefused()=>Assert.Throws<DomainValidationException>(()=>LocalObjectSearchLanguage.Interpret("RunScript delete all"));
    [Fact]public void OversizedIndexRefused()=>Assert.Throws<DomainValidationException>(()=>new DocumentObjectSearchIndex("doc","revision",Enumerable.Range(0,2001).Select(_=>O())));
    [Fact]public void UnvalidatedCategoryRefused()=>Assert.Throws<DomainValidationException>(()=>I(O() with{Category=ComponentCategory.Ring}));
}
