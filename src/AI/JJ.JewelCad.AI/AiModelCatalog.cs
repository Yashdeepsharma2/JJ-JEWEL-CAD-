using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.AI;

public sealed class AiModelCatalog : IAiModelCatalog
{
    private readonly AiProviderOptions _options;
    private readonly JJ.JewelCad.Application.Services.AiModelRegistry _registry;

    public AiModelCatalog(IOptions<AiProviderOptions> options, JJ.JewelCad.Application.Services.AiModelRegistry registry)
    {
        _options = options.Value; _registry = registry;
        foreach (var provider in _options.Providers.Where(p => p.Enabled))
            foreach (var model in provider.ReviewedModels) registry.Register(model);
    }

    public IReadOnlyList<AiProviderDescriptor> GetProviders() => _options.Providers
        .Where(x => x.Enabled && Uri.TryCreate(x.Endpoint, UriKind.Absolute, out _))
        .Select(x => new AiProviderDescriptor(x.Id, x.DisplayName, new Uri(x.Endpoint), x.SecretReference, supportsDesignPlanning: true, allowLoopback: x.AllowLoopbackHttp, requiresCredential: x.AuthenticationRequired))
        .ToArray();

    public IReadOnlyList<AiModelDescriptor> GetModels(string providerId, bool freeOnly = false)
    {
        var provider = _options.Providers.SingleOrDefault(x => x.Enabled && string.Equals(x.Id, providerId, StringComparison.OrdinalIgnoreCase));
        if (provider is null) return Array.Empty<AiModelDescriptor>();
        var models = new List<AiModelDescriptor> { new(provider.Model, provider.Id, provider.Model, provider.MaximumInputTokens, provider.StructuredOutputVerified) };
        foreach (var model in provider.ReviewedModels.Where(m => m.ProviderId == provider.Id && m.ModelId != provider.Model && m.ApprovedForRequests))
        {
            model.Validate();
            var observed = _registry.Search(provider.Id).SingleOrDefault(m => m.ModelId == model.ModelId);
            models.Add(new AiModelDescriptor(model.ModelId, provider.Id,
                (model.DisplayName.Length > 100 ? model.DisplayName[..100] : model.DisplayName) + (observed?.Availability == JJ.JewelCad.Domain.Models.ModelAvailability.Unavailable ? " [not in latest catalogue]" : "") + (model.IsStale(DateTimeOffset.UtcNow, TimeSpan.FromHours(24)) ? " [review stale]" : " [reviewed]"),
                model.ContextTokens, (model.Capabilities & JJ.JewelCad.Domain.Models.ModelCapabilities.StructuredOutput) != 0));
        }
        if (freeOnly)
        {
            var now = DateTimeOffset.UtcNow;
            var eligible = provider.ReviewedModels.Where(m => m.ApprovedForRequests && m.HasCurrentFreeHostedAccess(now, TimeSpan.FromHours(24)))
                .Select(m => m.ModelId).ToHashSet(StringComparer.Ordinal);
            return models.Where(m => eligible.Contains(m.ModelId)).ToArray();
        }
        return models;
    }
}
