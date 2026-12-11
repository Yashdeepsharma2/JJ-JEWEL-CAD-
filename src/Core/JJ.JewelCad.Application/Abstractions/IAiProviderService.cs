using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public sealed record AiResponseProgress(string ProviderId, string ModelId, string TextDelta);

public sealed class AiPlanRequest
{
    public AiPlanRequest(string userPrompt, CadDocument document, string providerId, string modelId, string actorId, bool userConsented, bool freeOnly = false)
    {
        UserPrompt = (userPrompt is null || string.IsNullOrWhiteSpace(userPrompt)) ? throw new ArgumentException("Prompt is required.", nameof(userPrompt)) : userPrompt.Trim();
        if (UserPrompt.Length > 16_000) throw new ArgumentOutOfRangeException(nameof(userPrompt));
        Document = document ?? throw new ArgumentNullException(nameof(document));
        ProviderId = (providerId is null || string.IsNullOrWhiteSpace(providerId)) ? throw new ArgumentException("Provider is required.", nameof(providerId)) : providerId.Trim();
        ModelId = (modelId is null || string.IsNullOrWhiteSpace(modelId)) ? throw new ArgumentException("Model is required.", nameof(modelId)) : modelId.Trim();
        ActorId = (actorId is null || string.IsNullOrWhiteSpace(actorId)) ? throw new ArgumentException("Actor is required.", nameof(actorId)) : actorId.Trim();
        UserConsented = userConsented;
        FreeOnly = freeOnly;
    }

    public string UserPrompt { get; }
    public CadDocument Document { get; }
    public string ProviderId { get; }
    public string ModelId { get; }
    public string ActorId { get; }
    public bool UserConsented { get; }
    public bool FreeOnly { get; }
    public IProgress<AiResponseProgress>? ResponseProgress { get; init; }
}

public interface IAiProviderService
{
    public Task<DesignPlan> CreatePlanAsync(AiPlanRequest request, CancellationToken cancellationToken);
}
