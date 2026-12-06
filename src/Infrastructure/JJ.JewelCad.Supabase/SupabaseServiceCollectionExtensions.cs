using JJ.JewelCad.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JJ.JewelCad.Supabase;

public static class SupabaseServiceCollectionExtensions
{
    public static IServiceCollection AddJewelCadSupabase(this IServiceCollection services)
    {
        services.TryAddSingleton<SupabaseAuthService>();
        services.TryAddSingleton<IUserSessionService>(sp => sp.GetRequiredService<SupabaseAuthService>());
        services.TryAddSingleton<IUserIdentityService>(sp => sp.GetRequiredService<SupabaseAuthService>());
        services.TryAddSingleton<IUserAccessTokenProvider, SupabaseUserAccessTokenProvider>();
        services.TryAddSingleton<SupabaseRestClient>();
        services.TryAddSingleton<IDatabaseAccess, SupabasePostgrestClient>();
        services.TryAddSingleton<IInventoryMovementService, SupabaseInventoryMovementService>();
        services.TryAddSingleton<ICustomerProfileService, SupabaseCustomerProfileService>();
        services.TryAddSingleton<IObjectStorage, SupabaseObjectStorage>();
        services.TryAddSingleton<IEdgeFunctionClient, SupabaseEdgeFunctionClient>();
        return services;
    }
}
