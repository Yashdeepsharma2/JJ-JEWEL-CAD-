using JJ.JewelCad.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JJ.JewelCad.Security.Windows;

public static class WindowsSecurityServiceCollectionExtensions
{
    public static IServiceCollection AddJewelCadWindowsSecurity(this IServiceCollection services, string applicationName, string? secretDirectory = null)
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        if (string.IsNullOrWhiteSpace(applicationName)) throw new ArgumentException("Application name is required.", nameof(applicationName));
        var directory = string.IsNullOrWhiteSpace(secretDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JJ-JEWEL-CAD", Sanitize(applicationName), "Secrets")
            : Path.GetFullPath(secretDirectory);
        services.TryAddSingleton<ISecretStore>(_ => new WindowsDpapiSecretStore(directory));
        services.TryAddSingleton<IAuthTokenStore, WindowsAuthTokenStore>();
        services.TryAddSingleton<IDeviceIdentityService, WindowsDeviceIdentityService>();
        services.TryAddSingleton<IMachineIdentityService, WindowsMachineIdentityService>();
        return services;
    }

    private static string Sanitize(string value)
    {
        var result = string.Concat(value.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        return string.IsNullOrWhiteSpace(result) ? "JJ-JEWEL-CAD" : result;
    }
}
