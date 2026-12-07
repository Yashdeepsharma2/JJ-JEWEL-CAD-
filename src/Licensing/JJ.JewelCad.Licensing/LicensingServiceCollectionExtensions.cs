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
        services.PostConfigure<LicenseOptions>(options =>
        {
            if (!string.IsNullOrWhiteSpace(options.EntitlementVerificationPublicKeySpki)) return;
            var path = Path.Combine(AppContext.BaseDirectory, "deployment-defaults.json");
            if (!File.Exists(path)) return;
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("Licensing", out var section) && section.TryGetProperty("EntitlementVerificationPublicKeySpki", out var key))
                options.EntitlementVerificationPublicKeySpki = key.GetString();
        });
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<LicenseOptions>>(new LicenseOptionsValidator(environmentName)));
        services.TryAddSingleton<ISignedEntitlementVerifier, EcdsaEntitlementVerifier>();
        services.TryAddSingleton<ILicenseService, LicenseService>();
        return services;
    }

}
