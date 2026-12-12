using System.Security.Cryptography;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain.Models;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Infrastructure.Http;

namespace JJ.JewelCad.AI;

public enum MeshGenerationState { Queued, Running, Succeeded, Failed, Cancelled }
public sealed record MeshGenerationRequest(string Prompt, IReadOnlyList<JewelleryVisionReference> Images, bool UploadConsented, bool AppearanceDiscardConsented = false, bool PaidOperationConsented = false, bool RetentionAcknowledged = false);
public sealed record MeshGenerationStatus(string JobId, MeshGenerationState State, double? Fraction, Uri? ResultUrl, string? Format, TimeSpan? PollAfter = null);
public interface IMeshGenerationAdapter
{
    public string ProviderId { get; }
    public AiModelRegistration Model { get; }
    public IReadOnlyCollection<string> ApprovedDownloadHosts { get; }
    public Task<string> SubmitAsync(MeshGenerationRequest request, CancellationToken token);
    public Task<MeshGenerationStatus> PollAsync(string jobId, CancellationToken token);
    public Task CancelAsync(string jobId, CancellationToken token);
}
public sealed record GeneratedMeshProvenance(string ProviderId, string ModelId, string? Version, string JobId,
    string SourceSha256, string NormalizedSha256, DateTimeOffset RetrievedAt, string Units, string Limitation, bool AppearanceDiscarded = false);
public sealed class GeneratedMeshCandidate : IDisposable
{
    private readonly string _directory;
    internal GeneratedMeshCandidate(string directory, string path, GeneratedMeshProvenance provenance)
    { _directory = directory; Path = path; Provenance = provenance; }
    public string Path { get; }
    public GeneratedMeshProvenance Provenance { get; }
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}

/// <summary>Adapter framework only. No external generation provider is enabled or fabricated by this class.</summary>
public sealed class MeshGenerationCoordinator(HttpJsonClientFactory http)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    public async Task<GeneratedMeshCandidate> GenerateAsync(IMeshGenerationAdapter adapter, MeshGenerationRequest request,
        IProgress<MeshGenerationStatus>? progress, TimeSpan timeout, TimeSpan pollInterval, CancellationToken token)
    {
        if (!request.UploadConsented) throw new UnauthorizedAccessException("Explicit prompt/image upload consent is required.");
        if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Length > 16000 || request.Images is null || request.Images.Count > 4 ||
            request.Images.Any(i => i is null) || request.Images.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count() != request.Images.Count)
            throw new ArgumentException("Bounded prompt and at most four locally validated reference images required.");
        var snapshot = request with { Images = Array.AsReadOnly(request.Images.ToArray()) };
        var task = snapshot.Images.Count == 0 ? ModelTask.TextTo3D : ModelTask.ImageTo3D;
        if (adapter.ProviderId != adapter.Model.ProviderId) throw new InvalidOperationException("Generation adapter/model identity mismatch.");
        var decision = AiModelTaskRouter.Review(adapter.Model, null, task, DateTimeOffset.UtcNow, TimeSpan.FromHours(24), false, true, false);
        if (!decision.Allowed) throw new InvalidOperationException(decision.Reason);
        if (timeout < TimeSpan.FromSeconds(1) || timeout > TimeSpan.FromMinutes(15) || pollInterval < TimeSpan.FromMilliseconds(10) || pollInterval > TimeSpan.FromSeconds(30))
            throw new ArgumentException("Generation timeout/poll interval outside supported bounds.");
        if (!await _gate.WaitAsync(0, token).ConfigureAwait(false)) throw new InvalidOperationException("Generation already pending; no second billed job submitted.");
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token); lifetime.CancelAfter(timeout);
        string? job = null; string? directory = null;
        try
        {
            job = await adapter.SubmitAsync(snapshot, lifetime.Token).WaitAsync(lifetime.Token).ConfigureAwait(false); // Never retry submission.
            if (string.IsNullOrWhiteSpace(job) || job.Length > 200 || job.Any(char.IsControl)) throw new InvalidDataException("Invalid generation job identity.");
            for (var poll = 0; poll < 1000; poll++)
            {
                lifetime.Token.ThrowIfCancellationRequested();
                var status = await adapter.PollAsync(job, lifetime.Token).WaitAsync(lifetime.Token).ConfigureAwait(false);
                if (status.JobId != job || !Enum.IsDefined(status.State) || status.Fraction.HasValue && (!double.IsFinite(status.Fraction.Value) || status.Fraction < 0 || status.Fraction > 1))
                    throw new InvalidDataException("Generation status/identity/progress is invalid.");
                // Signed result URLs can carry secrets. Progress callbacks never receive them.
                progress?.Report(status with { ResultUrl = null });
                if (status.State is MeshGenerationState.Failed or MeshGenerationState.Cancelled)
                    throw new InvalidOperationException("Generation failed/cancelled; no result adopted and no automatic retry/fallback.");
                if (status.State == MeshGenerationState.Succeeded)
                {
                    if (status.Format != "obj" || status.ResultUrl is null) throw new InvalidDataException("Only the reviewed untextured triangle OBJ subset is supported.");
                    var source = await Download(adapter, status.ResultUrl, lifetime.Token).ConfigureAwait(false);
                    var normalized = GeneratedObjMesh.Normalize(source, snapshot.AppearanceDiscardConsented);
                    directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jj-generated-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(directory);
                    var path = System.IO.Path.Combine(directory, "candidate.obj");
                    await File.WriteAllBytesAsync(path, normalized, lifetime.Token).ConfigureAwait(false);
                    var provenance = new GeneratedMeshProvenance(adapter.ProviderId, adapter.Model.ModelId, adapter.Model.Version, job,
                        Convert.ToHexString(SHA256.HashData(source)), Convert.ToHexString(SHA256.HashData(normalized)), DateTimeOffset.UtcNow,
                        "unknown", "Unapproved generated mesh candidate only. No CAD import, scale, watertightness, editability, material, strength, jewellery accuracy or manufacturing certification.", snapshot.AppearanceDiscardConsented);
                    var candidate = new GeneratedMeshCandidate(directory, path, provenance); directory = null;
                    return candidate;
                }
                var delay = status.PollAfter ?? pollInterval;
                if (delay < TimeSpan.Zero || delay > TimeSpan.FromMinutes(2)) throw new InvalidDataException("Unsupported provider polling interval; no early polling/retry.");
                await Task.Delay(delay > pollInterval ? delay : pollInterval, lifetime.Token).ConfigureAwait(false);
            }
            throw new TimeoutException("Generation polling budget exhausted; remote job state may remain pending.");
        }
        catch
        {
            if (job is not null)
            {
                using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await adapter.CancelAsync(job, cancellation.Token).WaitAsync(cancellation.Token).ConfigureAwait(false); }
                catch { /* Best effort only: no claim that remote execution/billing stopped. */ }
            }
            throw;
        }
        finally
        {
            try { if (directory is not null && Directory.Exists(directory)) Directory.Delete(directory, true); }
            finally { _gate.Release(); }
        }
    }
    private async Task<byte[]> Download(IMeshGenerationAdapter adapter, Uri url, CancellationToken token)
    {
        try { return await DownloadCore(adapter, url, token).ConfigureAwait(false); }
        catch (Exception error) when (error is HttpRequestException or IOException)
        { throw new InvalidDataException("Generated result transfer/format boundary failed; no partial candidate adopted. URL/signature and remote details omitted."); }
    }
    private async Task<byte[]> DownloadCore(IMeshGenerationAdapter adapter, Uri url, CancellationToken token)
    {
        if (!url.IsAbsoluteUri || url.Scheme != "https" || !url.IsDefaultPort || url.IsLoopback || url.UserInfo.Length != 0 || url.Fragment.Length != 0 ||
            Uri.CheckHostName(url.Host) != UriHostNameType.Dns || !url.Host.Contains('.') ||
            !adapter.ApprovedDownloadHosts.Contains(url.IdnHost, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Generation result must use an exact reviewed HTTPS download host; redirects/IP/local URLs are forbidden.");
        using var client = http.Create("JewelCad.GeneratedResults");
        using var request = new HttpRequestMessage(HttpMethod.Get, url); // Never copy provider auth/custom headers to result hosts.
        using var response = await client.SendRawAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new HttpApiException("generation.download." + (int)response.StatusCode,
            "Generated result download unavailable or rejected; partial data not adopted.", (int)response.StatusCode, null);
        if (response.Content.Headers.ContentLength > GeneratedObjMesh.MaximumBytes) throw new InvalidDataException("Generated result exceeds download budget.");
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var buffer = new MemoryStream(); var chunk = new byte[8192]; int count;
        while ((count = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) != 0)
        { if (buffer.Length + count > GeneratedObjMesh.MaximumBytes) throw new InvalidDataException("Generated result exceeds download budget."); buffer.Write(chunk, 0, count); }
        return buffer.ToArray();
    }
}
