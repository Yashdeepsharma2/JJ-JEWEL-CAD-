using JJ.JewelCad.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JJ.JewelCad.AI;

public static class AiServiceCollectionExtensions
{
    public static IServiceCollection AddJewelCadAi(this IServiceCollection services)
    {
        services.TryAddSingleton<IAiProviderService, AiPlanService>();
        services.TryAddSingleton<JewelleryProposalService>();
        services.TryAddSingleton<MeshGenerationCoordinator>();
        services.TryAddSingleton<ProjectConversationWorkspace>();
        services.TryAddSingleton<JJ.JewelCad.Application.Services.AiModelRegistry>();
        services.TryAddSingleton<IAiModelCatalog, AiModelCatalog>();
        services.TryAddSingleton<IAiConversationService, InMemoryAiConversationService>();
        return services;
    }
}
