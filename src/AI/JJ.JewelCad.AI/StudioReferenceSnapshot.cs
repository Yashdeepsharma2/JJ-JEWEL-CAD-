using System.Text.Json;
using System.Text.Json.Serialization;
namespace JJ.JewelCad.AI;

/// <summary>Bounded 3dm-local reference bookmark, NOT geometry backup or a whole design/recovery model.</summary>
public sealed record StudioReferenceSnapshot(int SchemaVersion,Guid SnapshotId,int Version,DateTimeOffset RecordedUtc,string Units,Guid[] ObjectIds);
public static class StudioReferenceSnapshots
{
    private static readonly JsonSerializerOptions Options=new(){MaxDepth=4,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    private static void Validate(StudioReferenceSnapshot s)
    {
        if(s is null||s.SchemaVersion!=1||s.SnapshotId==Guid.Empty||s.Version<1||s.RecordedUtc==default||string.IsNullOrWhiteSpace(s.Units)||s.Units.Length>40||s.Units.Any(char.IsControl)||s.ObjectIds is null||s.ObjectIds.Length<1||s.ObjectIds.Length>256||s.ObjectIds.Any(id=>id==Guid.Empty)||s.ObjectIds.Distinct().Count()!=s.ObjectIds.Length)
            throw new ArgumentException("Invalid bounded studio reference snapshot.");
    }
    public static string Serialize(StudioReferenceSnapshot snapshot)
    {Validate(snapshot);var text=JsonSerializer.Serialize(snapshot,Options);if(text.Length>16000)throw new ArgumentException("Snapshot exceeds metadata budget.");return text;}
    public static StudioReferenceSnapshot Parse(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>16000)throw new ArgumentException("Bounded snapshot metadata required.");
        using var json=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=4});
        if(json.RootElement.ValueKind!=JsonValueKind.Object)throw new ArgumentException("Snapshot object required.");
        var names=json.RootElement.EnumerateObject().Select(p=>p.Name).ToArray();
        var required=new[]{"SchemaVersion","SnapshotId","Version","RecordedUtc","Units","ObjectIds"};
        if(names.Length!=required.Length||names.Distinct(StringComparer.Ordinal).Count()!=names.Length||required.Any(n=>!names.Contains(n,StringComparer.Ordinal)))throw new ArgumentException("Exact snapshot fields required; extra/duplicate fields refused.");
        var s=JsonSerializer.Deserialize<StudioReferenceSnapshot>(text,Options)??throw new ArgumentException("Missing snapshot.");Validate(s);return s;
    }
    public static Guid[] Missing(StudioReferenceSnapshot snapshot,IEnumerable<Guid> actual)
    {Validate(snapshot);var present=new HashSet<Guid>(actual??throw new ArgumentNullException(nameof(actual)));return snapshot.ObjectIds.Where(id=>!present.Contains(id)).ToArray();}
}
