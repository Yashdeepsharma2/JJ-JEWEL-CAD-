using JJ.JewelCad.Application.Abstractions;
using Microsoft.Extensions.Configuration;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class ConfigurationService : IConfigurationService, IApplicationConfiguration
{
    private readonly IConfiguration _configuration;
    private readonly string _environmentName;
    private readonly string _applicationName;

    public ConfigurationService(IConfiguration configuration, string environmentName, string applicationName)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _environmentName = string.IsNullOrWhiteSpace(environmentName) ? "Production" : environmentName.Trim();
        _applicationName = string.IsNullOrWhiteSpace(applicationName) ? "JJ-JEWEL-CAD" : applicationName.Trim();
    }

    public string EnvironmentName => _environmentName;
    public string ApplicationName => _applicationName;
    public Uri? SupabaseProjectUrl => _configuration.GetSection(SupabaseOptions.SectionName).Get<SupabaseOptions>()?.GetProjectUri();
    public string? SupabasePublicKey => _configuration[$"{SupabaseOptions.SectionName}:PublicKey"];
    public Uri? DefaultAiEndpoint => Uri.TryCreate(_configuration[$"{AiProviderOptions.SectionName}:Providers:0:Endpoint"], UriKind.Absolute, out var uri) ? uri : null;
    public string? DefaultAiSecretReference => _configuration[$"{AiProviderOptions.SectionName}:Providers:0:SecretReference"];

    public T GetRequired<T>() where T : class =>
        _configuration.GetSection(GetSectionName(typeof(T))).Get<T>() ?? throw new InvalidOperationException($"Required configuration section '{GetSectionName(typeof(T))}' is missing.");

    public T? Get<T>() where T : class => _configuration.GetSection(GetSectionName(typeof(T))).Get<T>();

    private static string GetSectionName(Type type)
    {
        var field = type.GetField("SectionName");
        return field?.GetValue(null) as string ?? type.Name;
    }
}
