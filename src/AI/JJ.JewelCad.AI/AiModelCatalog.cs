using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.AI;

public sealed class AiModelCatalog : IAiModelCatalog
{
    private readonly AiProviderOptions _options;

    public AiModelCatalog(IOptions<AiProviderOptions> options) => _options = options.Value;

    public IReadOnlyList<AiProviderDescriptor> GetProviders() => _options.Providers
        .Where(x => x.Enabled && Uri.TryCreate(x.Endpoint, UriKind.Absolute, out _))
        .Select(x => new AiProviderDescriptor(x.Id, x.DisplayName, new Uri(x.Endpoint), x.SecretReference, supportsDesignPlanning: true))
        .ToArray();

    public IReadOnlyList<AiModelDescriptor> GetModels(string providerId)
    {
        var provider = _options.Providers.SingleOrDefault(x => x.Enabled && string.Equals(x.Id, providerId, StringComparison.OrdinalIgnoreCase));
        if (provider is null) return Array.Empty<AiModelDescriptor>();
        return new[] { new AiModelDescriptor(provider.Model, provider.Id, provider.Model, provider.MaximumInputTokens, supportsStructuredOutput: provider.StructuredOutputVerified) };
    }
}
