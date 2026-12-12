using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Http;

public sealed record HuggingFaceModelCard(string ModelId, string? PipelineTask, string? LicenceTag, string? Gated,
    string SourceUrl, DateTimeOffset ObservedAt, string Caveat);

/// <summary>Explicit metadata-only requests. No inference health probe, auto-enablement or commercial-rights inference.</summary>
public sealed class AiModelDiscoveryService(IOptions<AiProviderOptions> options, ISecretStore secrets, HttpJsonClientFactory http, AiModelRegistry registry)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    public string DescribeRefresh(string providerId)
    {
        var provider = options.Value.Providers.SingleOrDefault(p => p.Enabled && p.Id == providerId)
            ?? throw new InvalidOperationException("No provider selected.");
        _ = AiProviderWireProtocol.ValidateEndpoint(provider);
        return provider.WireProtocol == AiProviderWireProtocol.HuggingFace
            ? "Public model-card metadata from https://huggingface.co/api/models/<configured model>. No inference credential or design content is sent."
            : provider.WireProtocol == AiProviderWireProtocol.OpenAiChat && provider.Endpoint.EndsWith("/chat/completions", StringComparison.Ordinal)
                ? "GET the same configured endpoint origin's /models route using its configured credentials/custom headers. No prompt/image is sent."
                : throw new InvalidOperationException("Metadata refresh is not implemented for this configured protocol; no API path will be guessed.");
    }
    public async Task<string> RefreshSummaryAsync(string providerId, string modelId, bool consent, CancellationToken token)
    {
        var provider = options.Value.Providers.Single(p => p.Enabled && p.Id == providerId);
        if (provider.WireProtocol == AiProviderWireProtocol.HuggingFace)
        {
            var card = await ReadHuggingFaceCardAsync(providerId, modelId, consent, token).ConfigureAwait(false);
            return "Hub card observed: task=" + (card.PipelineTask ?? "unknown") + "; licence tag=" + (card.LicenceTag ?? "unknown") +
                "; gated=" + (card.Gated ?? "unknown") + ". " + card.Caveat;
        }
        var count = await RefreshCompatibleAsync(providerId, consent, token).ConfigureAwait(false);
        return count + " model IDs observed. Discovery did not enable models, verify account health or infer capabilities/context/cost/licensing. Review/register models explicitly before use.";
    }

    public async Task<int> RefreshCompatibleAsync(string providerId, bool consent, CancellationToken token)
    {
        if (!consent) throw new UnauthorizedAccessException("Explicit metadata connection consent is required.");
        var provider = options.Value.Providers.SingleOrDefault(p => p.Enabled && p.Id == providerId)
            ?? throw new InvalidOperationException("Provider is not configured.");
        var endpoint = AiProviderWireProtocol.ValidateEndpoint(provider);
        const string suffix = "/chat/completions";
        if (provider.WireProtocol != AiProviderWireProtocol.OpenAiChat || !endpoint.AbsolutePath.EndsWith(suffix, StringComparison.Ordinal))
            throw new InvalidOperationException("This discovery subset supports only explicitly configured compatible /models routes; no other vendor API path is guessed.");
        if (!await _gate.WaitAsync(0, token).ConfigureAwait(false)) throw new InvalidOperationException("Metadata refresh already pending.");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var request = await AiProviderWireProtocol.CreateWithSecretsAsync(provider, secrets, "", "", timeout.Token).ConfigureAwait(false);
            request.Method = HttpMethod.Get; request.Content?.Dispose(); request.Content = null;
            request.RequestUri = new UriBuilder(endpoint) { Path = endpoint.AbsolutePath[..^suffix.Length] + "/models" }.Uri;
            using var document = await ReadMetadata(request, timeout.Token).ConfigureAwait(false);
            var data = document.RootElement.GetProperty("data");
            if (data.ValueKind != JsonValueKind.Array || data.GetArrayLength() > AiModelRegistry.MaximumEntries) throw new InvalidDataException("Model catalogue is oversized or unsupported.");
            var ids = data.EnumerateArray().Select(e => e.GetProperty("id").GetString() ?? "").ToArray();
            registry.ObserveCatalogue(providerId, ids, DateTimeOffset.UtcNow);
            return ids.Length;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        { throw new InvalidDataException("Metadata response does not match the supported catalogue schema; prior registry retained."); }
        finally { _gate.Release(); }
    }

    public async Task<HuggingFaceModelCard> ReadHuggingFaceCardAsync(string providerId, string modelId, bool consent, CancellationToken token)
    {
        if (!consent) throw new UnauthorizedAccessException("Explicit Hub metadata connection consent is required.");
        if (!await _gate.WaitAsync(0, token).ConfigureAwait(false)) throw new InvalidOperationException("Metadata refresh already pending.");
        try { return await ReadHuggingFaceCardCoreAsync(providerId, modelId, consent, token).ConfigureAwait(false); }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        { throw new InvalidDataException("Hub metadata does not match the bounded model-card schema; no capabilities or licence rights adopted."); }
        finally { _gate.Release(); }
    }
    private async Task<HuggingFaceModelCard> ReadHuggingFaceCardCoreAsync(string providerId, string modelId, bool consent, CancellationToken token)
    {
        if (!consent) throw new UnauthorizedAccessException("Explicit Hub metadata connection consent is required.");
        var provider = options.Value.Providers.SingleOrDefault(p => p.Enabled && p.Id == providerId && p.WireProtocol == AiProviderWireProtocol.HuggingFace)
            ?? throw new InvalidOperationException("Hugging Face provider is not configured.");
        _ = AiProviderWireProtocol.ValidateEndpoint(provider);
        if (modelId != provider.Model && !provider.ReviewedModels.Any(m => m.ModelId == modelId && m.ProviderId == providerId))
            throw new InvalidOperationException("Model is not explicitly configured.");
        var segments = modelId.Split('/');
        if (segments.Length != 2 || segments.Any(s => s is "" or "." or ".." || s.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_' and not '.')))
            throw new ArgumentException("Hub metadata requires an exact namespace/model identity, not an endpoint URL or routed suffix.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var source = "https://huggingface.co/api/models/" + string.Join("/", segments.Select(Uri.EscapeDataString));
        using var request = new HttpRequestMessage(HttpMethod.Get, source); // No inference token copied to a separate host.
        using var document = await ReadMetadata(request, timeout.Token).ConfigureAwait(false);
        var root = document.RootElement;
        if (root.GetProperty("id").GetString() != modelId) throw new InvalidDataException("Hub returned a different model identity.");
        string? licence = null;
        if (root.TryGetProperty("cardData", out var card) && card.ValueKind == JsonValueKind.Object && card.TryGetProperty("license", out var tag) && tag.ValueKind == JsonValueKind.String) licence = tag.GetString();
        var task = root.TryGetProperty("pipeline_tag", out var pipeline) && pipeline.ValueKind == JsonValueKind.String ? pipeline.GetString() : null;
        var gated = root.TryGetProperty("gated", out var gate) && gate.ValueKind is JsonValueKind.String or JsonValueKind.True or JsonValueKind.False ? gate.ToString() : null;
        if (licence?.Length > 200 || task?.Length > 200 || gated?.Length > 200) throw new InvalidDataException("Hub metadata field exceeds supported bounds.");
        return new(modelId, task, licence, gated, source, DateTimeOffset.UtcNow,
            "Untrusted model-card tags only: verify full model/weights/deployment licence and gated access separately. Task tags are not verified CAD capability, hardware fit, health, pricing or commercial permission.");
    }

    private async Task<JsonDocument> ReadMetadata(HttpRequestMessage request, CancellationToken token)
    {
        using var client = http.Create("JewelCad.AI");
        using var response = await client.SendRawAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new HttpApiException("metadata.http." + (int)response.StatusCode,
            "Metadata unavailable/denied; no inference, retry or fallback was performed.", (int)response.StatusCode, null);
        const int maximum = 1024 * 1024;
        if (response.Content.Headers.ContentLength > maximum) throw new InvalidDataException("Metadata exceeds size limit.");
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var buffer = new MemoryStream(); var chunk = new byte[8192]; int count;
        while ((count = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) != 0)
        { if (buffer.Length + count > maximum) throw new InvalidDataException("Metadata exceeds size limit."); buffer.Write(chunk, 0, count); }
        var document = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 24 });
        try { AiProviderWireProtocol.RejectAmbiguousProperties(document.RootElement); return document; }
        catch { document.Dispose(); throw; }
    }
}
