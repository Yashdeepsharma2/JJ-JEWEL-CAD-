using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain.Models;
using JJ.JewelCad.Infrastructure.Configuration;

namespace JJ.JewelCad.Infrastructure.Http;

public static class AiProviderModelSelection
{
    public static AiProviderEndpointOptions Resolve(AiProviderEndpointOptions provider, string modelId, ModelTask task)
    {
        if (provider.ReviewedModels is null || provider.ReviewedModels.Count > 100 ||
            provider.ReviewedModels.Any(m => m is null) || provider.ReviewedModels.Select(m => m.ModelId).Distinct(StringComparer.Ordinal).Count() != provider.ReviewedModels.Count)
            throw new InvalidOperationException("Provider reviewed-model configuration is ambiguous or excessive.");
        var profile = provider.ReviewedModels.SingleOrDefault(m => m.ModelId == modelId && m.ProviderId == provider.Id);
        // Backwards-compatible primary configuration is manual selection, not automatically routed/discovered capability evidence.
        if (profile is null && provider.Model == modelId) return provider;
        if (profile is null) throw new InvalidOperationException("Model has not been explicitly reviewed and enabled for this provider.");
        var decision = AiModelTaskRouter.Review(profile, null, task, DateTimeOffset.UtcNow, TimeSpan.FromHours(24), false, false, false);
        if (!decision.Allowed) throw new InvalidOperationException(decision.Reason);
        return provider.WithReviewedModel(profile);
    }
}
