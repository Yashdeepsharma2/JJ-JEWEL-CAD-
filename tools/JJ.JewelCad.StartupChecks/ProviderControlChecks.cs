using System.Text;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Models;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;

internal static class ProviderControlChecks
{
    internal static async Task RunAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var access = new FreeAccessReview(ModelAccessKind.FreeHosted, "https://source.example/free", now, true, "Synthetic quota fixture only");
        Check(access.IsEligible(now, TimeSpan.FromHours(24)), "Dated synthetic free hosted API review refused.");
        foreach (var kind in new[] { ModelAccessKind.TrialCredits, ModelAccessKind.OpenWeights, ModelAccessKind.SelfHosted, ModelAccessKind.Unknown, ModelAccessKind.Paid })
            Check(!(access with { Kind = kind }).IsEligible(now, TimeSpan.FromHours(24)), "Trial/weights/hosting mistaken for free API.");
        Check(!(access with { VerifiedAt = now.AddDays(-2) }).IsEligible(now, TimeSpan.FromHours(24)), "Stale free review accepted.");
        Check(!(access with { VerifiedAt = now.AddMinutes(1) }).IsEligible(now, TimeSpan.FromHours(24)), "Future free review accepted.");
        Check(!(access with { ApiAccessIncluded = false }).IsEligible(now, TimeSpan.FromHours(24)), "Web-only access became free API.");
        var model = new AiModelRegistration(1, "fixture", "model", "fixture", null, ModelCapabilities.Text | ModelCapabilities.Planning,
            4096, ModelCostStatus.Free, null, null, null, "https://source.example/model", now, ModelAvailability.Available, now, true);
        Check(!AiModelTaskRouter.Review(model, null, ModelTask.Planning, now, TimeSpan.FromHours(24), true, false, false).Allowed, "Bare Free flag bypassed API review.");
        model = model with { FreeAccess = access };
        Check(AiModelTaskRouter.Review(model, null, ModelTask.Planning, now, TimeSpan.FromHours(24), true, false, false).Allowed, "Reviewed route refused.");
        var stale = model with { VerifiedAt = now.AddDays(-2) };
        Check(!AiModelTaskRouter.Review(stale, model, ModelTask.Planning, now, TimeSpan.FromHours(24), true, false, false).Allowed, "Backup without consent selected.");
        foreach (var reference in new[] { "SK-fixture", "url?key=fixture", "https://source.example/secret", "has space" })
        {
            try { AiProviderWireProtocol.ValidateSecretReferences(new AiProviderEndpointOptions { SecretReference = reference }); }
            catch (ArgumentException) { continue; }
            throw new InvalidOperationException("Non-opaque secret reference accepted.");
        }
        var gate = new AiRequestAdmission();
        using (var first = await gate.AcquireAsync("same", CancellationToken.None))
        using (var second = await gate.AcquireAsync("other", CancellationToken.None))
        {
            try { using var duplicate = await gate.AcquireAsync("same", CancellationToken.None); throw new Exception("Duplicate admitted."); }
            catch (InvalidOperationException) { }
            using var canceled = new CancellationTokenSource();
            var pending = gate.AcquireAsync("waiting", canceled.Token);
            Check(!pending.IsCompleted, "Concurrency bound bypassed.");
            canceled.Cancel();
            try { using var unused = await pending; throw new Exception("Canceled waiter admitted."); } catch (OperationCanceledException) { }
            first.MarkCompleted();
        }
        var usage = gate.Snapshot();
        Check(usage.Admitted == 2 && usage.Completed == 1 && usage.FailedOrCanceled == 1 && usage.Pending == 0 && usage.Active == 0, "Admission counters/leases leaked.");
        const string chunk = "data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"{}\"},\"finish_reason\":null}]}\n\n";
        const string stop = "data: {\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
        async Task<string> Read(string text) { using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text)); return await OpenAiTextStream.ReadAsync(stream, 100, CancellationToken.None); }
        Check(await Read(chunk + stop) == "{}", "Complete text stream not assembled.");
        var streamedParts = new List<string>();
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(chunk + stop)))
        {
            var complete = await OpenAiTextStream.ReadAsync(stream, 100, CancellationToken.None, new Capture(streamedParts));
            Check(complete == "{}" && string.Concat(streamedParts) == "{}", "Stream preview differs from extracted data.");
        }
        foreach (var text in new[] { chunk, chunk + "data: [DONE]\n", chunk + stop.Replace("stop", "length"), "data: " + new string('x', 32769) + "\n", chunk + stop.Replace("\"delta\":{}", "\"delta\":{\"tool_calls\":[]}") })
        {
            try { await Read(text); } catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Incomplete/unsafe stream accepted.");
        }
        Console.WriteLine("PASS: free API classification, consented route refusal, opaque references, bounded request admission/cancel and complete-only SSE fixtures; synthetic only.");
    }
    private sealed class Capture(List<string> parts) : IProgress<string>
    { public void Report(string value) => parts.Add(value); }
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
