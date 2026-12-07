using JJ.JewelCad.AI;
using Xunit;
namespace JJ.JewelCad.Customer.Tests;
public sealed class StudioReferenceSnapshotTests
{
    private static StudioReferenceSnapshot Snapshot()=>new(1,Guid.NewGuid(),1,DateTimeOffset.UtcNow,"Millimeters",new[]{Guid.NewGuid(),Guid.NewGuid()});
    [Fact]public void Roundtrip(){var s=Snapshot();var r=StudioReferenceSnapshots.Parse(StudioReferenceSnapshots.Serialize(s));Assert.Equal(s.SnapshotId,r.SnapshotId);Assert.Equal(s.ObjectIds,r.ObjectIds);}
    [Fact]public void MissingReferencesReported(){var s=Snapshot();Assert.Equal(new[]{s.ObjectIds[1]},StudioReferenceSnapshots.Missing(s,new[]{s.ObjectIds[0]}));}
    [Fact]public void AllPresentDoesNotMeanGeometryValid(){var s=Snapshot();Assert.Empty(StudioReferenceSnapshots.Missing(s,s.ObjectIds));}
    [Fact]public void NoObjectsRefused()=>Assert.Throws<ArgumentException>(()=>StudioReferenceSnapshots.Serialize(Snapshot() with{ObjectIds=Array.Empty<Guid>()}));
    [Fact]public void DuplicatesRefused(){var s=Snapshot();Assert.Throws<ArgumentException>(()=>StudioReferenceSnapshots.Serialize(s with{ObjectIds=new[]{s.ObjectIds[0],s.ObjectIds[0]}}));}
    [Fact]public void UnsupportedSchemaRefused()=>Assert.Throws<ArgumentException>(()=>StudioReferenceSnapshots.Serialize(Snapshot() with{SchemaVersion=2}));
    [Fact]public void OversizeMetadataRefused()=>Assert.Throws<ArgumentException>(()=>StudioReferenceSnapshots.Parse(new string('x',16001)));
    [Fact]public void UnknownFieldRefused(){var t=StudioReferenceSnapshots.Serialize(Snapshot());Assert.Throws<ArgumentException>(()=>StudioReferenceSnapshots.Parse(t.Replace("\"SchemaVersion\":1","\"SchemaVersion\":1,\"script\":\"bad\"")));}
    [Fact]public void DuplicateFieldRefused(){var t=StudioReferenceSnapshots.Serialize(Snapshot());Assert.Throws<ArgumentException>(()=>StudioReferenceSnapshots.Parse(t.Replace("\"Version\":1","\"Version\":1,\"Version\":1")));}
    [Fact]public void VersionRequired()=>Assert.Throws<ArgumentException>(()=>StudioReferenceSnapshots.Serialize(Snapshot() with{Version=0}));
}
