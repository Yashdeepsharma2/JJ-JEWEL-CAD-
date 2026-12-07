using System.Text.Json;
using System.Text.Json.Serialization;
namespace JJ.JewelCad.AI;

/// <summary>Object-write evidence, not transaction recovery, physical certification or provider provenance.</summary>
public sealed record CadExecutionReceipt(int SchemaVersion,Guid OperationId,Guid ObjectId,string DocumentId,
    string BaselineRevision,DateTimeOffset RecordedUtc,string Operation,string Units,double AbsoluteTolerance,
    bool Replacement,bool GeometryMatchesPrepared,string EvidenceScope);
public static class CadExecutionReceiptHistory
{
    private static readonly JsonSerializerOptions Options=new(){MaxDepth=4,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    public static string Append(string? existing,CadExecutionReceipt receipt)
    {
        Validate(receipt);var history=Read(existing).ToList();
        if(history.Any(r=>r.OperationId==receipt.OperationId&&r.ObjectId==receipt.ObjectId))throw new ArgumentException("Duplicate receipt identity.");
        history.Add(receipt);while(history.Count>8)history.RemoveAt(0);
        var text=JsonSerializer.Serialize(history,Options);if(text.Length>32000)throw new ArgumentException("Execution history exceeds metadata budget.");return text;
    }
    public static IReadOnlyList<CadExecutionReceipt> Read(string? existing)
    {
        if(existing is null)return Array.Empty<CadExecutionReceipt>();
        if(existing.Length>32000)throw new ArgumentException("Execution history exceeds metadata budget.");
        var rows=JsonSerializer.Deserialize<CadExecutionReceipt[]>(existing,Options)??throw new ArgumentException("Invalid execution history.");
        if(rows.Length>8)throw new ArgumentException("Execution history exceeds eight records.");
        foreach(var row in rows)Validate(row);
        if(rows.Select(r=>(r.OperationId,r.ObjectId)).Distinct().Count()!=rows.Length)throw new ArgumentException("Duplicate history identity.");
        return Array.AsReadOnly(rows);
    }
    private static void Validate(CadExecutionReceipt r)
    {
        static bool Bounded(string? v,int n)=>!string.IsNullOrWhiteSpace(v)&&v.Length<=n&&!v.Any(char.IsControl);
        if(r is null||r.SchemaVersion!=1||r.OperationId==Guid.Empty||r.ObjectId==Guid.Empty||!Bounded(r.DocumentId,100)||!Bounded(r.BaselineRevision,256)||!Bounded(r.Operation,160)||!Bounded(r.Units,40)||!Bounded(r.EvidenceScope,500)||!double.IsFinite(r.AbsoluteTolerance)||r.AbsoluteTolerance<=0||!r.GeometryMatchesPrepared)
            throw new ArgumentException("Invalid object-write receipt.");
    }
}
