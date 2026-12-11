using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.AI;

public sealed class AiPlanService : IAiProviderService
{
    private readonly AiProviderOptions _providers;
    private readonly JJ.JewelCad.Application.Services.AiModelRegistry _registry;
    private readonly ISecretStore _secretStore;
    private readonly HttpJsonClientFactory _httpFactory;
    private readonly IDesignPlanService _plans;
    private readonly ILogger<AiPlanService> _logger;
    private readonly SemaphoreSlim _requestGate = new(1, 1);
    private sealed class ProviderTextProgress(AiPlanRequest request, string provider, string model) : IProgress<string>
    {
        public void Report(string value) => request.ResponseProgress?.Report(new AiResponseProgress(provider, model, value));
    }

    public AiPlanService(
        IOptions<AiProviderOptions> providers,
        ISecretStore secretStore,
        HttpJsonClientFactory httpFactory,
        IDesignPlanService plans,
        JJ.JewelCad.Application.Services.AiModelRegistry registry,
        ILogger<AiPlanService> logger)
    {
        _providers = providers.Value;
        _registry = registry;
        _secretStore = secretStore;
        _httpFactory = httpFactory;
        _plans = plans;
        _logger = logger;
    }

    public async Task<DesignPlan> CreatePlanAsync(AiPlanRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (!request.UserConsented) throw new UnauthorizedAccessException("Explicit design upload consent is required.");
        if (!await _requestGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("A design-plan request is already pending; no extra paid request was sent.");
        try { return await CreatePlanCoreAsync(request, cancellationToken).ConfigureAwait(false); }
        finally { _requestGate.Release(); }
    }

    private async Task<DesignPlan> CreatePlanCoreAsync(AiPlanRequest request, CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (!request.UserConsented) throw new UnauthorizedAccessException("Explicit user consent is required before design information is sent to an AI provider.");
        var provider = _providers.Providers.SingleOrDefault(x => x.Enabled && string.Equals(x.Id, request.ProviderId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("The selected AI provider is not enabled.");
        provider = AiProviderModelSelection.Resolve(provider, request.ModelId, JJ.JewelCad.Domain.Models.ModelTask.Planning, _registry, request.FreeOnly);
        _ = AiProviderWireProtocol.ValidateEndpoint(provider);
        AiPlanJson.ValidateDocumentUnits(request.Document.Units);
        const string instruction = AiPlanJson.Instructions;
        var prompt = $"Prompt: {request.UserPrompt}\nDocument: {request.Document.Name}\nRevision: {request.Document.Revision}\nDocument units: {request.Document.Units}. Coordinates and radius must use exactly these units; no silent conversion.";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var http = _httpFactory.Create("JewelCad.AI");
        using var message = await AiProviderWireProtocol.CreateWithSecretsAsync(provider, _secretStore, instruction, prompt, timeout.Token).ConfigureAwait(false);
        var content = await AiProviderWireProtocol.SendTextAsync(http, message, provider, 256000, timeout.Token,
            new ProviderTextProgress(request, provider.Id, provider.Model)).ConfigureAwait(false);

        var steps = AiPlanJson.Parse(content);
        _logger.LogInformation("AI provider {ProviderId} returned {StepCount} typed steps; correlation {CorrelationId}", provider.Id, steps.Count, Guid.NewGuid().ToString("N"));
        return await _plans.CreateAsync(request.Document.DocumentId, request.Document.Revision, request.ActorId, steps, cancellationToken,
            new PlanAuthoringEvidence(provider.Id, provider.Model, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content))))).ConfigureAwait(false);
    }

}
