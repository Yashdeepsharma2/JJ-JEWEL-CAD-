using JJ.JewelCad.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Licensing;

public static class LicensingServiceCollectionExtensions
{
    public static IServiceCollection AddJewelCadLicensing(this IServiceCollection services, IConfiguration configuration, string environmentName)
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(LicensingRegistered))) return services;
        services.AddSingleton<LicensingRegistered>();
        services.AddOptions<LicenseOptions>().Bind(configuration.GetSection(LicenseOptions.SectionName)).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<LicenseOptions>>(_ => new LicenseOptionsValidator(environmentName)));
        services.TryAddSingleton<ISignedEntitlementVerifier, EcdsaEntitlementVerifier>();
        services.TryAddSingleton<ILicenseService, LicenseService>();
        return services;
    }

    public static IServiceCollection AddJewelCadOwnerLicensing(this IServiceCollection services)
    {
        services.TryAddSingleton<IOwnerLicensingService, OwnerLicensingService>();
        return services;
    }
}
