using JJ.JewelCad.AI;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Licensing;
using JJ.JewelCad.Security.Windows;
using JJ.JewelCad.Supabase;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JJ.JewelCad.Hosting;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddJewelCadCustomerApplication(this IServiceCollection services, IConfiguration configuration, string environmentName)
    {
        services.AddJewelCadInfrastructure(configuration, "JJ-JEWEL-CAD", environmentName);
        services.AddJewelCadWindowsSecurity("JJ-JEWEL-CAD");
        services.AddJewelCadSupabase();
        services.AddJewelCadAi();
        services.AddJewelCadLicensing(configuration, environmentName);
        return services;
    }

    public static IServiceCollection AddJewelCadOwnerApplication(this IServiceCollection services, IConfiguration configuration, string environmentName)
    {
        services.AddJewelCadInfrastructure(configuration, "JJ-JEWEL-OWNER", environmentName);
        services.AddJewelCadWindowsSecurity("JJ-JEWEL-OWNER");
        services.AddJewelCadSupabase();
        services.AddJewelCadLicensing(configuration, environmentName);
        services.AddJewelCadOwnerLicensing();
        return services;
    }
}
