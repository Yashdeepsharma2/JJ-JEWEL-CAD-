using System.Runtime.InteropServices;
using JJ.JewelCad.Domain.Text;
using JJ.JewelCad.RhinoPlugin.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.PlugIns;

namespace JJ.JewelCad.RhinoPlugin;

[Guid("6C3671F2-0D88-4F98-ADA6-C2F703B62002")]
public sealed class JJJewelCadPlugin : PlugIn
{
    private IServiceProvider? _services;
    private RhinoIpcServer? _ipcServer;
    private DocumentRevisionTracker? _revisionTracker;
    private ILogger<JJJewelCadPlugin>? _logger;
    private RhinoJsonLoggerProvider? _jsonLoggerProvider;

    public JJJewelCadPlugin() => Instance = this;

    public static JJJewelCadPlugin? Instance { get; private set; }
    public bool IsIpcRunning => _ipcServer?.IsRunning == true;
    public string DiagnosticsLogPath => _jsonLoggerProvider?.LogPath ?? string.Empty;

    protected override LoadReturnCode OnLoad(ref string errorMessage)
    {
        try
        {
            var versionText = RhinoApp.Version.ToString();
            if (!Version.TryParse(versionText, out var version) || version.Major != 8)
            {
                errorMessage = "JJ-JEWEL-CAD requires a Rhino 8 host. The plugin did not start.";
                return LoadReturnCode.ErrorShowDialog;
            }

            var services = new ServiceCollection();
            _jsonLoggerProvider = new RhinoJsonLoggerProvider();
            services.AddLogging(builder =>
            {
                builder.ClearProviders();
                builder.SetMinimumLevel(LogLevel.Information);
                builder.AddProvider(_jsonLoggerProvider);
            });
            services.AddSingleton<RhinoPluginOptions>();
            services.AddSingleton<DocumentRevisionTracker>();
            services.AddSingleton<RhinoCommandRegistry>();
            services.AddSingleton<RhinoJewelleryCommandService>();
            services.AddSingleton<RhinoRingDesignCommandService>();
            services.AddSingleton<RhinoGemstoneCommandService>();
            services.AddSingleton<JJ.JewelCad.Domain.ISettingEngine>(_ => JJ.JewelCad.Domain.SettingEngine.CreateDefault());
            services.AddSingleton<RhinoSettingCommandService>();
            services.AddSingleton<JJ.JewelCad.Domain.OrnamentComponentManager>();
            services.AddSingleton<RhinoOrnamentCommandService>();
            services.AddSingleton<JJ.JewelCad.Domain.WristwearEngine>();
            services.AddSingleton<RhinoWristwearCommandService>();
            services.AddSingleton<JJ.JewelCad.Domain.AdvancedGeometryEngine>();
            services.AddSingleton<RhinoSurfaceCommandService>();
            // The host resolves components through the same standard collection the customer application ships, so a
            // component id means the same thing on both sides of the IPC boundary.
            services.AddSingleton(_ =>
            {
                var standard = JJ.JewelCad.Domain.StandardComponentLibrary.CreateAll();
                var index = standard.ToDictionary(
                    component => component.Metadata.ComponentId + "@" + component.Metadata.Version,
                    component => component, StringComparer.Ordinal);
                return new ComponentGeometryResolver(
                    (id, version) => index.TryGetValue(id + "@" + version, out var found)
                        ? found
                        : standard.Where(component =>
                                string.Equals(component.Metadata.ComponentId, id, StringComparison.Ordinal))
                            .OrderByDescending(component => component.Metadata.Version)
                            .FirstOrDefault());
            });
            services.AddSingleton<RhinoComponentCommandService>();

            // The font catalogue is built once: enumerating a Windows font directory is the slowest part of a text
            // operation, and text is rebuilt on every edit of a nameplate.
            services.AddSingleton<IFontCatalogue>(_ => RhinoTextFontProvider.CreateSystemCatalogue());
            services.AddSingleton(provider => new RhinoTextFontLibrary(
                provider.GetRequiredService<IFontCatalogue>(), RhinoTextFontProvider.ReadFontFile));
            services.AddSingleton(provider => new RhinoTextCommandService(
                provider.GetRequiredService<RhinoTextFontLibrary>(),
                document =>
                {
                    try { document.Views.Redraw(); }
                    catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
                    {
                        // A redraw failure must not fail an operation whose geometry is already committed.
                    }
                }));

            // Validation takes only a logger: it inspects the document it is handed and holds no state between runs.
            services.AddSingleton<RhinoValidationCommandService>();
            services.AddSingleton<RhinoMeasurementCommandService>();
            services.AddSingleton<RhinoViewProjectionService>();
            services.AddSingleton<RhinoMaterialCommandService>();
            services.AddSingleton<RhinoAnimationCommandService>();
            services.AddSingleton<RhinoRenderSceneService>();
            services.AddSingleton<RhinoExportService>();
            services.AddSingleton<RhinoMeshPreparationService>();
            services.AddSingleton<RhinoManufacturingValidationService>();
            services.AddSingleton<RhinoRenderCommandService>();

            services.AddSingleton<RhinoIpcDispatcher>();
            services.AddSingleton<RhinoIpcServer>();

            _services = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });
            _logger = _services.GetRequiredService<ILogger<JJJewelCadPlugin>>();
            _revisionTracker = _services.GetRequiredService<DocumentRevisionTracker>();
            _ipcServer = _services.GetRequiredService<RhinoIpcServer>();
            _revisionTracker.Start();
            _ipcServer.Start();

            _logger.LogInformation(new EventId(1000, "PluginLoaded"), "JJ-JEWEL-CAD Rhino plugin lifecycle started.");
            RhinoApp.WriteLine("JJ-JEWEL-CAD Rhino 8 companion loaded. Current-user local IPC is listening.");
            return LoadReturnCode.Success;
        }
        catch (Exception exception)
        {
            _logger?.LogError(new EventId(1001, "PluginLoadFailed"), exception, "JJ-JEWEL-CAD Rhino plugin startup failed.");
            StopServicesBestEffort();
            errorMessage = "JJ-JEWEL-CAD could not start its current-user local IPC service. Check redacted plugin diagnostics.";
            return LoadReturnCode.ErrorShowDialog;
        }
    }

    protected override void OnShutdown()
    {
        _logger?.LogInformation(new EventId(1002, "PluginShutdown"), "JJ-JEWEL-CAD Rhino plugin lifecycle is stopping.");
        StopServicesBestEffort();
        Instance = null;
        base.OnShutdown();
    }

    private void StopServicesBestEffort()
    {
        try
        {
            if (_ipcServer is not null)
                _ipcServer.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(new EventId(1003, "ListenerShutdownFailed"), exception, "Rhino IPC listener shutdown was not clean.");
        }

        try { _revisionTracker?.Stop(); }
        catch (Exception exception) { _logger?.LogWarning(new EventId(1004, "TrackerShutdownFailed"), exception, "Rhino document event unsubscription was not clean."); }

        try { _services?.Dispose(); }
        catch (Exception exception) { _logger?.LogWarning(new EventId(1005, "ContainerShutdownFailed"), exception, "Rhino plugin dependency container did not dispose cleanly."); }

        _ipcServer = null;
        _revisionTracker = null;
        _logger = null;
        _services = null;
        _jsonLoggerProvider = null;
    }
}
