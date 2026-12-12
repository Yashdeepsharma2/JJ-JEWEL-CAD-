using System.Runtime.InteropServices;
using JJ.JewelCad.Domain.Text;
using JJ.JewelCad.RhinoPlugin.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.PlugIns;
using Rhino.UI;
using JJ.JewelCad.RhinoPlugin.Workspace;

namespace JJ.JewelCad.RhinoPlugin;

[Guid("6C3671F2-0D88-4F98-ADA6-C2F703B62002")]
public sealed class JJJewelCadPlugin : PlugIn
{
    private JJ.JewelCad.Diagnostics.ProcessFailureCapture? _failures;
    private ServiceProvider? _services;
    private RhinoIpcServer? _ipcServer;
    private DocumentRevisionTracker? _revisionTracker;
    private ILogger<JJJewelCadPlugin>? _logger;
    private RhinoJsonLoggerProvider? _jsonLoggerProvider;

    public JJJewelCadPlugin() => Instance = this;

    public static JJJewelCadPlugin? Instance { get; private set; }
    private JJ.JewelCad.AI.RhinoBridge.RhinoAiBridge? _nativeAi;
    internal JJ.JewelCad.AI.RhinoBridge.RhinoAiBridge NativeAi => _nativeAi ??= new JJ.JewelCad.AI.RhinoBridge.RhinoAiBridge();
    public bool IsIpcRunning => _ipcServer?.IsRunning == true;
    internal string? WorkspaceRevision(RhinoDoc document) => _revisionTracker?.GetRevision(document);
    internal JJ.JewelCad.Contracts.RhinoChangeFeed? WorkspaceChanges(RhinoDoc document,long afterSequence) =>
        _revisionTracker?.ReadChanges(document.RuntimeSerialNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),afterSequence,200);

    internal bool TryReadNativeRing(RhinoDoc document, Rhino.DocObjects.RhinoObject item,
        out JJ.JewelCad.Contracts.RhinoRingBandParameters? parameters, out string? error)
    {
        parameters = null; error = "Command services unavailable.";
        return _services is not null && _services.GetRequiredService<RhinoJewelleryCommandService>().TryReadNativeEdit(document, item, out parameters, out error);
    }

    internal JJ.JewelCad.Contracts.RhinoJewelleryResult ExecuteNativeRing(RhinoDoc document,
        JJ.JewelCad.Contracts.IpcEnvelope<JJ.JewelCad.Contracts.RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        if (_services is null || request.Validate() is not null || request.Payload.ValidateForOperation(request.Operation) is not null ||
            request.Operation != JJ.JewelCad.Contracts.RhinoIpcOperations.JewelleryOperationExecute || request.Deadline <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Native typed command context is unavailable or invalid.");
        cancellationToken.ThrowIfCancellationRequested();
        return _services.GetRequiredService<RhinoJewelleryCommandService>().Execute(request, document, cancellationToken);
    }

    internal JJ.JewelCad.Contracts.RhinoGemstoneResult ExecuteNativeGemstone(RhinoDoc document,
        JJ.JewelCad.Contracts.IpcEnvelope<JJ.JewelCad.Contracts.RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        if (_services is null || request.Validate() is not null || request.Payload.ValidateForOperation(request.Operation) is not null ||
            request.Operation != JJ.JewelCad.Contracts.RhinoIpcOperations.GemstoneOperationExecute || request.Deadline <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Native gemstone context is unavailable or invalid.");
        cancellationToken.ThrowIfCancellationRequested();
        return _services.GetRequiredService<RhinoGemstoneCommandService>().Execute(request, document, cancellationToken);
    }

    internal bool TryReadNativeStone(RhinoDoc document, Rhino.DocObjects.RhinoObject item,
        out JJ.JewelCad.Domain.GemstoneDefinition? definition, out string? error)
    {
        definition = null; error = "Gemstone services unavailable.";
        return _services is not null && _services.GetRequiredService<RhinoGemstoneCommandService>().TryReadNativeStone(document, item, out definition, out error);
    }

    internal RhinoRenderSceneService NativeVisualization => _services?.GetRequiredService<RhinoRenderSceneService>() ?? throw new InvalidOperationException("Rendering scene service unavailable.");

    internal JJ.JewelCad.Contracts.RhinoSettingResult ExecuteNativeSetting(RhinoDoc document,
        JJ.JewelCad.Contracts.IpcEnvelope<JJ.JewelCad.Contracts.RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        if (_services is null || request.Validate() is not null || request.Payload.ValidateForOperation(request.Operation) is not null ||
            request.Operation != JJ.JewelCad.Contracts.RhinoIpcOperations.SettingOperationExecute || request.Deadline <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Native setting context is unavailable or invalid.");
        cancellationToken.ThrowIfCancellationRequested();
        return _services.GetRequiredService<RhinoSettingCommandService>().Execute(request, document, cancellationToken);
    }

    internal bool TryReadNativeGemstoneParameters(RhinoDoc document, Rhino.DocObjects.RhinoObject item,
        out JJ.JewelCad.Contracts.RhinoGemstoneDefinitionParameters? parameters, out string? error)
    {
        parameters = null; error = "Gemstone services unavailable.";
        return _services is not null && _services.GetRequiredService<RhinoGemstoneCommandService>().TryReadNativeParameters(document, item, out parameters, out error);
    }

    internal JJ.JewelCad.Contracts.RhinoWristwearResult ExecuteNativeWristwear(RhinoDoc document,
        JJ.JewelCad.Contracts.IpcEnvelope<JJ.JewelCad.Contracts.RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        if (_services is null || request.Validate() is not null || request.Payload.ValidateForOperation(request.Operation) is not null ||
            request.Operation != JJ.JewelCad.Contracts.RhinoIpcOperations.WristwearOperationExecute || request.Deadline <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Native wristwear context is unavailable or invalid.");
        cancellationToken.ThrowIfCancellationRequested();
        return _services.GetRequiredService<RhinoWristwearCommandService>().Execute(request, document, cancellationToken);
    }

    internal bool TryReadNativeAssembly(RhinoDoc document, Rhino.DocObjects.RhinoObject selected,
        out JJ.JewelCad.Domain.AiDesign.JewelleryDesignSpecification? spec, out JJ.JewelCad.Domain.ProngLayout layout, out IReadOnlyList<JJ.JewelCad.Application.Cad.NativeAssemblySupport> supports, out string error)
    {
        supports = Array.Empty<JJ.JewelCad.Application.Cad.NativeAssemblySupport>();
        spec = null; layout = JJ.JewelCad.Domain.ProngLayout.Uniform; error = "Assembly services unavailable.";
        return _services is not null && _services.GetRequiredService<RhinoRingAssemblyService>().TryRead(document, selected, out spec, out layout, out supports, out error);
    }
    internal NativeAssemblyResult ExecuteNativeAssembly(RhinoDoc document,
        JJ.JewelCad.Application.Cad.NativeRingAssemblyCommand request, CancellationToken cancellationToken) =>
        _services?.GetRequiredService<RhinoRingAssemblyService>().Execute(document, request, cancellationToken) ??
        new NativeAssemblyResult(false, false, false, "Assembly services unavailable.");

    internal JJ.JewelCad.Contracts.RhinoOrnamentResult ExecuteNativeOrnament(RhinoDoc document,
        JJ.JewelCad.Contracts.IpcEnvelope<JJ.JewelCad.Contracts.RhinoToolRequest> request, CancellationToken cancellationToken)
    {
        if (_services is null || request.Validate() is not null || request.Payload.ValidateForOperation(request.Operation) is not null ||
            request.Operation != JJ.JewelCad.Contracts.RhinoIpcOperations.OrnamentOperationExecute || request.Deadline <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Native ornament context is unavailable or invalid.");
        cancellationToken.ThrowIfCancellationRequested();
        return _services.GetRequiredService<RhinoOrnamentCommandService>().Execute(request, document, cancellationToken);
    }

    public string DiagnosticsLogPath => _jsonLoggerProvider?.LogPath ?? string.Empty;

    protected override LoadReturnCode OnLoad(ref string errorMessage)
    {
        _failures = new JJ.JewelCad.Diagnostics.ProcessFailureCapture("RhinoPlugin");
        try
        {
            var versionText = RhinoApp.Version.ToString();
            if (!Version.TryParse(versionText, out var version) || version.Major != 8)
            {
                errorMessage = "JJ-JEWEL-CAD requires a Rhino 8 host. The plugin did not start.";
                _failures?.Dispose();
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
            services.AddSingleton<RhinoRingAssemblyService>();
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
                        : null); // Exact recorded version only; never silently regenerate using a newer definition.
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
            Panels.RegisterPanel(this, typeof(MasterDesignStudioPanel), "JJ Master Design Studio", null);
            Panels.RegisterPanel(this, typeof(DesignIntelligencePanel), "JJ Design Intelligence", null);
            Panels.RegisterPanel(this, typeof(DocumentObjectSearchPanel), "JJ Object Search", null);
            Panels.RegisterPanel(this, typeof(DesignKnowledgePanel), "JJ Design Knowledge", null);
            Panels.RegisterPanel(this, typeof(OperationHistoryPanel), "JJ Operation History", null);
            Panels.RegisterPanel(this, typeof(ViewportLayersPanel), "JJ Viewport & Layers", null);
            Panels.RegisterPanel(this, typeof(AiWorkshopPanel), "JJ AI Workshop", null);
            Panels.RegisterPanel(this, typeof(SmartComponentLibraryPanel), "JJ Smart Components", null);
            Panels.RegisterPanel(this, typeof(JewelleryPropertiesPanel), "JJ Jewellery Properties", null);
            Panels.RegisterPanel(this, typeof(JewelleryRenderingPanel), "JJ Rendering & Visualization", null);
            Panels.RegisterPanel(this, typeof(IntelligentSettingPanel), "JJ Intelligent Stone Setting", null);
            Panels.RegisterPanel(this, typeof(DecorationDesignerPanel), "JJ Surface Decoration", null);
            Panels.RegisterPanel(this, typeof(PatternDesignerPanel), "JJ Pattern & Array Designer", null);
            Panels.RegisterPanel(this, typeof(SurfaceWorkshopPanel), "JJ Advanced Surface Workshop", null);
            Panels.RegisterPanel(this, typeof(CadFileWorkspacePanel), "JJ CAD File Workspace", null);
            Panels.RegisterPanel(this, typeof(JewelleryManufacturingPanel), "JJ Manufacturing Preparation", null);
            Panels.RegisterPanel(this, typeof(JewelleryAnimationPanel), "JJ Animation Studio", null);
            _revisionTracker.Start();
            _ipcServer.Start();

            _logger.LogInformation(new EventId(1000, "PluginLoaded"), "JJ-JEWEL-CAD Rhino plugin lifecycle started.");
            RhinoApp.WriteLine("JJ-JEWEL-CAD Rhino 8 companion loaded. Current-user local IPC is listening.");
            return LoadReturnCode.Success;
        }
        catch (Exception exception)
        {
            _failures?.Record("startup-failed", exception);
            _failures?.Dispose();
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
        _failures?.Dispose();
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

        try { _nativeAi?.Dispose(); } catch (Exception exception) { _logger?.LogWarning(exception, "Native AI client disposal failed."); }
        _nativeAi = null;
        _ipcServer = null;
        _revisionTracker = null;
        _logger = null;
        _services = null;
        _jsonLoggerProvider = null;
    }
}
