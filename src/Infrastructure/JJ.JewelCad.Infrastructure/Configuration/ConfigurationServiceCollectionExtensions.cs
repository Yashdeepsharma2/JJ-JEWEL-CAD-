using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Auditing;
using JJ.JewelCad.Infrastructure.Diagnostics;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Infrastructure.Http;
using JJ.JewelCad.Infrastructure.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Configuration;

public static class ConfigurationServiceCollectionExtensions
{
    public static IServiceCollection AddJewelCadInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string applicationName,
        string environmentName)
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (services.Any(descriptor => descriptor.ServiceType == typeof(JewelCadInfrastructureRegistered))) return services;
        services.AddSingleton<JewelCadInfrastructureRegistered>();
        services.TryAddSingleton(configuration);
        services.TryAddSingleton<IConfigurationService>(sp => new ConfigurationService(configuration, environmentName, applicationName));
        services.TryAddSingleton<IApplicationConfiguration>(sp => (IApplicationConfiguration)sp.GetRequiredService<IConfigurationService>());

        services.AddOptions<JewelCadOptions>().Bind(configuration.GetSection(JewelCadOptions.SectionName)).ValidateOnStart();
        services.AddOptions<SupabaseOptions>().Bind(configuration.GetSection(SupabaseOptions.SectionName)).ValidateOnStart();
        services.AddOptions<AiProviderOptions>().Bind(configuration.GetSection(AiProviderOptions.SectionName)).ValidateOnStart();
        services.AddOptions<RhinoOptions>().Bind(configuration.GetSection(RhinoOptions.SectionName)).ValidateOnStart();
        services.AddOptions<HttpPipelineOptions>().Bind(configuration.GetSection(HttpPipelineOptions.SectionName)).ValidateOnStart();
        services.AddOptions<DiagnosticOptions>().Bind(configuration.GetSection(DiagnosticOptions.SectionName)).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<JewelCadOptions>, JewelCadOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SupabaseOptions>>(new SupabaseOptionsValidator(environmentName)));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AiProviderOptions>, AiProviderOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<RhinoOptions>, RhinoOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<HttpPipelineOptions>, HttpPipelineOptionsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DiagnosticOptions>, DiagnosticOptionsValidator>());

        services.TryAddSingleton<AiModelRegistry>();
        services.TryAddSingleton<AiModelDiscoveryService>();
        services.TryAddSingleton<DesignPlanValidationService>();
        services.TryAddSingleton<JJ.JewelCad.Application.Execution.IPlanExecutionGuard>(_ => new FilePlanExecutionGuard(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), applicationName, "execution-history")));
        services.TryAddSingleton<IDesignPlanService, DesignPlanService>();
        services.TryAddSingleton<NamedPipeRhinoClient>();
        services.TryAddSingleton<IRhinoDocumentSessionService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IRhinoToolDispatcher>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<ICadDocumentService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IGeometryOperationService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IRingBandModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IRingDesignModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IGemstoneModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<ISettingModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<SettingDesignService>();
        services.TryAddSingleton<IOrnamentModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IWristwearModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IAdvancedGeometryModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<IComponentInsertionService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<ITextModellingService>(sp => sp.GetRequiredService<NamedPipeRhinoClient>());
        services.TryAddSingleton<ComponentBuilderRegistry>();
        services.TryAddSingleton<IComponentLibraryStore>(sp =>
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                applicationName,
                "component-library.json");
            // Resolved from the container rather than constructed here: a second registry would be a second copy of the
            // standard collection, and a stored component rebuilt from it would not be reference-equal to the component
            // of the same id that the application already holds.
            var registry = sp.GetRequiredService<ComponentBuilderRegistry>();
            return new JsonFileComponentLibraryStore(path, registry.MaterialiseAll);
        });
        services.TryAddSingleton<ComponentLibraryService>(sp =>
            // The registry is resolved rather than left to the constructor's default: a second instance would be a
            // second copy of the standard collection, so a component rebuilt through the store would not be the same
            // object as the component the application already holds.
            new ComponentLibraryService(
                sp.GetRequiredService<IComponentLibraryStore>(),
                sp.GetRequiredService<ComponentBuilderRegistry>()));
        services.TryAddSingleton<ComponentAiAdvisor>();
        services.TryAddSingleton<AdvancedGeometryEngine>();
        services.TryAddSingleton<OrnamentComponentManager>(_ => new OrnamentComponentManager(OrnamentEngine.CreateDefault()));
        services.TryAddSingleton<OrnamentDesignService>();
        services.TryAddSingleton<OrnamentTemplateLibrary>();
        services.TryAddSingleton<IGemstoneCatalogueStore>(_ =>
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                applicationName,
                "gemstone-catalogue.json");
            return new JsonFileGemstoneCatalogueStore(path);
        });
        services.TryAddSingleton<GemstoneCatalogue>();
        services.TryAddSingleton<IRingDesignTemplateStore>(_ =>
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                applicationName,
                "ring-design-templates.json");
            return new JsonFileRingDesignTemplateStore(path);
        });
        services.TryAddSingleton<RingDesignTemplateLibrary>();
        services.TryAddSingleton<IApplicationSettingsService>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<JewelCadOptions>>().Value;
            var path = options.SettingsFilePath;
            if (string.IsNullOrWhiteSpace(path))
            {
                path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), applicationName, "settings.json");
            }

            return new MigratingJsonSettingsService(path);
        });
        services.TryAddSingleton<IFileExchangeService, LocalFileExchangeService>();
        services.TryAddSingleton<IAuditLog, JsonLinesAuditLog>();
        services.TryAddSingleton<IDiagnosticsExportService>(sp => new DiagnosticsExportService(sp.GetRequiredService<IOptions<DiagnosticOptions>>().Value));
        services.TryAddSingleton<SensitiveDataRedactor>();
        services.TryAddTransient<SafeRetryHandler>();
        services.TryAddTransient<CorrelationHttpHandler>();
        services.TryAddTransient<HttpDiagnosticsHandler>();
        services.TryAddSingleton<HttpJsonClientFactory>();

        services.AddHttpClient("JewelCad.Api")
            .AddHttpMessageHandler<SafeRetryHandler>()
            .AddHttpMessageHandler<CorrelationHttpHandler>()
            .AddHttpMessageHandler<HttpDiagnosticsHandler>()
            .ConfigureHttpClient((sp, client) => client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<HttpPipelineOptions>>().Value.TimeoutSeconds));
        services.AddHttpClient("JewelCad.Supabase")
            .AddHttpMessageHandler<SafeRetryHandler>()
            .AddHttpMessageHandler<CorrelationHttpHandler>()
            .AddHttpMessageHandler<HttpDiagnosticsHandler>()
            .ConfigureHttpClient((sp, client) => client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<HttpPipelineOptions>>().Value.TimeoutSeconds));
        services.AddHttpClient("JewelCad.AI")
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .AddHttpMessageHandler<CorrelationHttpHandler>()
            .AddHttpMessageHandler<HttpDiagnosticsHandler>()
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromMinutes(2));

        // Result URLs may contain short-lived signatures. Do not install URI/exception loggers,
        // auth, cookies, correlation headers, redirects or retries on this separate download client.
        services.AddHttpClient("JewelCad.GeneratedResults")
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .ConfigureHttpClient(client => client.Timeout = TimeSpan.FromMinutes(2));

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddProvider(new RedactedJsonLoggerProvider(
                configuration.GetSection(DiagnosticOptions.SectionName).Get<DiagnosticOptions>() ?? new DiagnosticOptions(),
                new SensitiveDataRedactor(),
                applicationName));
        });

        return services;
    }
}
