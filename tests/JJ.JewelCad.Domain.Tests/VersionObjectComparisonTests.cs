using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Revisions;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class VersionObjectComparisonTests
{
    [Fact]public void AddedRemovedStableIds(){var a=Guid.NewGuid();var b=Guid.NewGuid();var r=VersionObjectComparison.Compare(new[]{a},new[]{b},Array.Empty<VersionObjectEvidence>());Assert.Contains(r,x=>x.ObjectId==a&&x.Change==VersionObjectChange.Removed);Assert.Contains(r,x=>x.ObjectId==b&&x.Change==VersionObjectChange.Added);}
    [Fact]public void EqualOnlyForSuppliedEvidence(){var id=Guid.NewGuid();Assert.Equal(VersionObjectChange.ExactGeometryAndComparedMetadataEqual,Assert.Single(VersionObjectComparison.Compare(new[]{id},new[]{id},new[]{new VersionObjectEvidence(id,true,true)})).Change);}
    [Fact]public void RepresentationChangeNotToleranceClaim(){var id=Guid.NewGuid();Assert.Equal(VersionObjectChange.GeometryRepresentationChanged,Assert.Single(VersionObjectComparison.Compare(new[]{id},new[]{id},new[]{new VersionObjectEvidence(id,false,true)})).Change);}
    [Fact]public void MetadataOnlyChange(){var id=Guid.NewGuid();Assert.Equal(VersionObjectChange.ComparedMetadataChanged,Assert.Single(VersionObjectComparison.Compare(new[]{id},new[]{id},new[]{new VersionObjectEvidence(id,true,false)})).Change);}
    [Fact]public void MissingEvidenceRefused(){var id=Guid.NewGuid();Assert.Throws<DomainValidationException>(()=>VersionObjectComparison.Compare(new[]{id},new[]{id},Array.Empty<VersionObjectEvidence>()));}
    [Fact]public void UnrelatedEvidenceRefused()=>Assert.Throws<DomainValidationException>(()=>VersionObjectComparison.Compare(Array.Empty<Guid>(),Array.Empty<Guid>(),new[]{new VersionObjectEvidence(Guid.NewGuid(),true,true)}));
    [Fact]public void DuplicateIdentityRefused(){var id=Guid.NewGuid();Assert.Throws<DomainValidationException>(()=>VersionObjectComparison.Compare(new[]{id,id},Array.Empty<Guid>(),Array.Empty<VersionObjectEvidence>()));}
    [Fact]public void CancellationStopsClassification()=>Assert.Throws<OperationCanceledException>(()=>VersionObjectComparison.Compare(Array.Empty<Guid>(),Array.Empty<Guid>(),Array.Empty<VersionObjectEvidence>(),new CancellationToken(true)));
}
