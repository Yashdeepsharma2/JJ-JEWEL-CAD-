using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Licensing;
using Microsoft.Extensions.Options;

internal static class MachineVerificationChecks
{
    public static async Task RunAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verifier = new EcdsaEntitlementVerifier(Options.Create(new LicenseOptions { EntitlementVerificationPublicKeySpki = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) }));
        var device = new string('A',64); var nonce = new string('B',64); var now = DateTimeOffset.UtcNow;
        Dictionary<string,object> Claims(string requestNonce) => new()
        {
            ["entitlementId"]=Guid.NewGuid().ToString(), ["userId"]=Guid.NewGuid().ToString(), ["deviceId"]=device, ["planId"]="1m", ["status"]="Active",
            ["issuedAt"]=now, ["expiresAt"]=now.AddDays(2), ["verificationExpiresAt"]=now.AddSeconds(60), ["keyId"]="jj-license-2026-01", ["requestNonce"]=requestNonce
        };
        (string Payload,string Signature) Sign(byte[] bytes) => (Convert.ToBase64String(bytes), Convert.ToBase64String(key.SignData(bytes,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
        var valid = Sign(JsonSerializer.SerializeToUtf8Bytes(Claims(nonce)));
        var plan = verifier.VerifyAndParse(valid.Payload,valid.Signature,nonce);
        Fail(() => verifier.VerifyAndParse(valid.Payload,valid.Signature,new string('C',64)));
        Fail(() => verifier.VerifyAndParse(valid.Payload,new string('A',88),nonce));
        foreach (var field in new[] { "status","planId","deviceId","keyId" })
        {
            var claims = Claims(nonce); claims[field]="invalid"; var signed = Sign(JsonSerializer.SerializeToUtf8Bytes(claims));
            Fail(() => verifier.VerifyAndParse(signed.Payload,signed.Signature,nonce));
        }
        var impossible = Claims(nonce); impossible["verificationExpiresAt"]=now.AddMinutes(2); var badLease=Sign(JsonSerializer.SerializeToUtf8Bytes(impossible));
        Fail(() => verifier.VerifyAndParse(badLease.Payload,badLease.Signature,nonce));
        var duplicate = Encoding.UTF8.GetString(Convert.FromBase64String(valid.Payload)).Replace("\"status\":\"Active\"","\"status\":\"Active\",\"status\":\"Active\"",StringComparison.Ordinal);
        var ambiguous=Sign(Encoding.UTF8.GetBytes(duplicate)); Fail(() => verifier.VerifyAndParse(ambiguous.Payload,ambiguous.Signature,nonce));
        var fakeTime = new FakeTime(now); var lease = new MachineLeaseClock(fakeTime); lease.Accept(plan);
        if (!lease.IsUsable(device)) throw new Exception("Fresh monotonic lease denied.");
        fakeTime.Advance(TimeSpan.FromSeconds(20),TimeSpan.Zero);
        if (lease.IsUsable(device)) throw new Exception("Frozen/rollback wall clock extended lease.");
        fakeTime = new FakeTime(now); lease = new MachineLeaseClock(fakeTime); lease.Accept(plan); fakeTime.Advance(TimeSpan.FromSeconds(61),TimeSpan.FromSeconds(61));
        if (lease.IsUsable(device)) throw new Exception("Expired monotonic lease accepted.");

        var report = OwnerExpiryReport.Build(new[] { new OwnerPlanObservation(EntitlementStatus.Active,false,now.AddDays(2)), new OwnerPlanObservation(EntitlementStatus.Active,false,now.AddDays(-1)), new OwnerPlanObservation(EntitlementStatus.Suspended,true,now.AddDays(1)), new OwnerPlanObservation(EntitlementStatus.Expired,false,null) },now,now);
        if (report.Rows != 4 || report.Active != 1 || report.ExpiringSoon != 1 || report.Expired != 2 || report.Banned != 1 || report.UnknownExpiry != 1) throw new Exception("Page-only expiry report misclassified observations.");
        var store = new MemorySecrets(); var handler = new SignedHandler(key,device); using var http = new HttpClient(handler);
        using var client = new MachineLicenseClient(new Hardware(device),store,verifier,Options.Create(new SupabaseOptions { ProjectUrl="https://synthetic.invalid",PublicKey="synthetic-public" }),http);
        await client.RequestAsync("license-status",null,CancellationToken.None);
        if (!client.HasVerifiedPlan || client.LastTrustedServerTime is null) throw new Exception("Verified online response not connected to lease.");
        handler.Replay=true;
        try { await client.RequestAsync("license-status",null,CancellationToken.None); throw new Exception("Captured response replayed into another request."); }
        catch (CryptographicException) { }
        if (client.HasVerifiedPlan || client.Current is not null) throw new Exception("Replay failure left licensed access.");
        handler.Replay=false; handler.Oversize=true;
        try { await client.RequestAsync("license-status",null,CancellationToken.None); throw new Exception("Oversized response accepted."); } catch (InvalidDataException) { }
        handler.Oversize=false; handler.NoPlan=true;
        if (await client.RequestAsync("license-status",null,CancellationToken.None) is not null || client.HasVerifiedPlan) throw new Exception("Revocation/no-plan evidence left a lease.");
        using var restarted = new MachineLicenseClient(new Hardware(device),store,verifier,Options.Create(new SupabaseOptions { ProjectUrl="https://synthetic.invalid",PublicKey="synthetic-public" }),http);
        if (restarted.HasVerifiedPlan) throw new Exception("Persisted clock/binding restored offline access after restart.");
    }
    private static void Fail(Action action)
    {
        try { action(); } catch (Exception e) when (e is CryptographicException or InvalidDataException or JsonException or FormatException or ArgumentException) { return; }
        throw new Exception("Invalid signed licensing evidence accepted.");
    }
    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _wall=now; private long _stamp;
        public override DateTimeOffset GetUtcNow()=>_wall;
        public override long GetTimestamp()=>_stamp;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
        public void Advance(TimeSpan mono,TimeSpan wall) { _stamp+=mono.Ticks; _wall+=wall; }
    }
    private sealed class Hardware(string device) : IMachineIdentityService
    {
        public Task<MachineIdentitySnapshot> ReadAsync(CancellationToken token)=>Task.FromResult(new MachineIdentitySnapshot(device,new Dictionary<string,string>{{"windows",device},{"board",new string('B',64)}}));
    }
    private sealed class MemorySecrets : ISecretStore
    {
        private readonly Dictionary<string,byte[]> _items=new();
        public Task<byte[]?> ReadAsync(string key,CancellationToken token)=>Task.FromResult(_items.TryGetValue(key,out var value)?value.ToArray():null);
        public Task SaveAsync(string key,ReadOnlyMemory<byte> value,CancellationToken token) { _items[key]=value.ToArray(); return Task.CompletedTask; }
        public Task DeleteAsync(string key,CancellationToken token) { _items.Remove(key); return Task.CompletedTask; }
    }
    private sealed class SignedHandler(ECDsa key,string device) : HttpMessageHandler
    {
        public bool Replay, Oversize, NoPlan; private string? _captured;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if (Oversize) return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(new string('x',17000))};
            if (NoPlan) return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"signedPayload\":null,\"status\":\"Revoked\"}")};
            if (!Replay || _captured is null)
            {
                using var body=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                var nonce=body.RootElement.GetProperty("body").GetProperty("requestNonce").GetString(); var now=DateTimeOffset.UtcNow;
                var claims=JsonSerializer.SerializeToUtf8Bytes(new { entitlementId=Guid.NewGuid(),userId=Guid.NewGuid(),deviceId=device,planId="1m",status="Active",issuedAt=now,expiresAt=now.AddDays(2),verificationExpiresAt=now.AddSeconds(60),keyId="jj-license-2026-01",requestNonce=nonce });
                _captured=JsonSerializer.Serialize(new { signedPayload=Convert.ToBase64String(claims),signature=Convert.ToBase64String(key.SignData(claims,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation)),machineId=device });
            }
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(_captured!)};
        }
    }
}
