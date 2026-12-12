using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IAiModelCatalog
{
    public IReadOnlyList<AiProviderDescriptor> GetProviders();
    public IReadOnlyList<AiModelDescriptor> GetModels(string providerId, bool freeOnly = false);
}
