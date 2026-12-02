using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IAiModelCatalog
{
    IReadOnlyList<AiProviderDescriptor> GetProviders();
    IReadOnlyList<AiModelDescriptor> GetModels(string providerId);
}
