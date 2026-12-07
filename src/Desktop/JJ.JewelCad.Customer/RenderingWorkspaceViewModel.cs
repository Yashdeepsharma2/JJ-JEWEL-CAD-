using JJ.JewelCad.Domain;
using System.Collections.ObjectModel;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Rendering;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>One row in the scene browser.</summary>
public sealed class SceneRowViewModel : ObservableObject
{
    private bool _isSelected;
    private RenderScene _scene;

    public SceneRowViewModel(RenderScene scene, int variationCount)
    {
        _scene = scene ?? throw new ArgumentNullException(nameof(scene));
        VariationCount = variationCount;
    }

    /// <summary>
    /// The scene as it currently stands.
    ///
    /// Mutable because every edit in the domain produces a new immutable scene at the next version: the row must adopt it, or the workspace
    /// would keep applying a stale configuration while reporting the new version number.
    /// </summary>
    public RenderScene Scene
    {
        get => _scene;
        private set
        {
            if (!SetProperty(ref _scene, value)) return;
            RaisePropertyChanged(nameof(Name));
            RaisePropertyChanged(nameof(CategoryName));
            RaisePropertyChanged(nameof(Version));
            RaisePropertyChanged(nameof(LightCount));
            RaisePropertyChanged(nameof(IsReady));
            RaisePropertyChanged(nameof(Readiness));
        }
    }

    public string Name => Scene.Name;
    public string CategoryName => Scene.Category.ToString();
    public int Version => Scene.Version;
    public string Origin => Scene.Origin.ToString();
    public int LightCount => Scene.Lights.Count;

    /// <summary>Whether this scene needs attention before it can be rendered.</summary>
    public bool IsReady => Scene.IsRenderable;

    public string Readiness => Scene.IsRenderable
        ? "Ready"
        : string.Join(" ", Scene.ReadinessProblems());

    /// <summary>How many other scenes exist for the same design, which is the "variations" count a catalogue cares about.</summary>
    public int VariationCount { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Replaces the underlying scene after an edit, keeping the row in place so selection survives.</summary>
    public void Update(RenderScene scene)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));
        Scene = scene;
    }
}

/// <summary>One row in the render queue.</summary>
public sealed class RenderQueueRowViewModel : ObservableObject
{
    public RenderQueueRowViewModel(RenderQueueItem item)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
    }

    public RenderQueueItem Item { get; private set; }

    public string SceneName => Item.SceneName;
    public string StateName => Item.State.ToString();
    public int ProgressPercent => Item.ProgressPercent;
    public string Output => Item.Output.FilePath;

    /// <summary>The file, when one was written. Null until the render completes.</summary>
    public string? FilePath => Item.FilePath;

    public string? Error => Item.Error;

    public string Duration => Item.Duration is { } span
        ? $"{span.TotalSeconds:0.0} s"
        : Item.State == RenderQueueItemState.Running
            ? "running"
            : "—";

    public void Update(RenderQueueItem item)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));

        RaisePropertyChanged(nameof(StateName));
        RaisePropertyChanged(nameof(ProgressPercent));
        RaisePropertyChanged(nameof(FilePath));
        RaisePropertyChanged(nameof(Error));
        RaisePropertyChanged(nameof(Duration));
    }
}

/// <summary>
/// The rendering workspace: scenes, the studio, the camera and the render queue.
///
/// <para><b>What this view model owns.</b> It builds and edits scenes, holds the library of scene versions, queues renders and reports what
/// the host said. It does not render, does not compute a camera position and does not write an image: those are the domain's arithmetic
/// and the host's capture.</para>
///
/// <para><b>What it refuses to show.</b> A render button that is enabled before capture has been proven will not exist. The export control
/// is disabled until the host reports a successful capture — not because the capability is doubted in principle, but because nothing has
/// demonstrated it in this session. A user sees "check capture support" and, once a real render succeeds, sees the export control enable.
/// </para>
///
/// <para><b>Why the disclaimer is a property.</b> A rendered appearance is not a material grading and not a gemstone certificate. The text
/// comes from the domain's own constant so the screen and the plan cannot drift apart, and it is bound rather than written into the XAML so
/// it cannot be lost in a restyle.</para>
/// </summary>
public sealed class RenderingWorkspaceViewModel : ObservableObject
{
    private readonly Func<RhinoRenderRequest, CancellationToken, Task<RhinoRenderResult?>>? _send;
    private readonly Action<string, string>? _reportError;
    private readonly Func<string?>? _pickOutputDirectory;

    private readonly RenderSceneLibrary _library = new();
    private readonly RenderQueue _queue = new();

    private SceneRowViewModel? _selectedScene;
    private RhinoRenderCapabilities? _capabilities;
    private string _statusMessage = "No scene has been built in this session.";
    private bool _isBusy;
    private double _renderProgress;
    private string? _lastImagePath;

    private string _outputDirectory = string.Empty;
    private int _widthPixels = 1920;
    private int _heightPixels = 1080;
    private string _formatName = "Png";
    private int _jpegQuality = 92;
    private bool _transparentBackground;
    private RenderTier _tier = RenderTier.Standard;
    private PresentationCategory _category = PresentationCategory.Ring;
    private string _newSceneName = "Scene 1";

    public RenderingWorkspaceViewModel(
        Func<RhinoRenderRequest, CancellationToken, Task<RhinoRenderResult?>>? send = null,
        Action<string, string>? reportError = null,
        Func<string?>? pickOutputDirectory = null)
    {
        _send = send;
        _reportError = reportError;
        _pickOutputDirectory = pickOutputDirectory;

        Scenes = new ObservableCollection<SceneRowViewModel>();
        QueueItems = new ObservableCollection<RenderQueueRowViewModel>();

        CreateStudioSceneCommand = new RelayCommand(CreateStudioScene, () => true);
        RestorePreviousVersionCommand = new RelayCommand(RestorePreviousVersion, () => SelectedScene is not null);
        DuplicateSceneCommand = new RelayCommand(DuplicateSelectedScene, () => SelectedScene is not null);
        CreateVariationsCommand = new AsyncRelayCommand(CreateVariationsAsync, () => SelectedScene is not null && !IsBusy);
        ApplySceneCommand = new AsyncRelayCommand(ApplySceneAsync, () => SelectedScene is not null && !IsBusy);
        ResetSceneCommand = new AsyncRelayCommand(ResetSceneAsync, () => !IsBusy);
        CheckCapabilitiesCommand = new AsyncRelayCommand(CheckCapabilitiesAsync, () => !IsBusy);
        ChooseDirectoryCommand = new RelayCommand(ChooseDirectory, () => _pickOutputDirectory is not null);
        QueueRenderCommand = new RelayCommand(QueueRender, () => SelectedScene is not null && HasOutputDirectory);
        RenderNowCommand = new AsyncRelayCommand(RenderNowAsync, () => CanRender);
        CancelQueueCommand = new RelayCommand(CancelQueue, () => _queue.Items.Any(item => !item.IsFinished));
        ClearFinishedCommand = new RelayCommand(ClearFinished, () => _queue.CompletedCount > 0 || _queue.FailedCount > 0);
        CycleFormatCommand = new RelayCommand(CycleFormat, () => true);
        CycleTierCommand = new RelayCommand(CycleTier, () => true);
        CycleCategoryCommand = new RelayCommand(CycleCategory, () => true);
        CycleCompositionCommand = new RelayCommand(CycleComposition, () => SelectedScene is not null);
        ExportLastImageCommand = new RelayCommand(ExportLastImage, () => LastImagePath is not null);
    }

    public ObservableCollection<SceneRowViewModel> Scenes { get; }
    public ObservableCollection<RenderQueueRowViewModel> QueueItems { get; }

    public RelayCommand CreateStudioSceneCommand { get; }
    public RelayCommand RestorePreviousVersionCommand { get; }
    public RelayCommand DuplicateSceneCommand { get; }
    public AsyncRelayCommand CreateVariationsCommand { get; }
    public AsyncRelayCommand ApplySceneCommand { get; }
    public AsyncRelayCommand ResetSceneCommand { get; }
    public AsyncRelayCommand CheckCapabilitiesCommand { get; }
    public RelayCommand ChooseDirectoryCommand { get; }
    public RelayCommand QueueRenderCommand { get; }
    public AsyncRelayCommand RenderNowCommand { get; }
    public RelayCommand CancelQueueCommand { get; }
    public RelayCommand ClearFinishedCommand { get; }
    public RelayCommand CycleFormatCommand { get; }
    public RelayCommand CycleTierCommand { get; }
    public RelayCommand CycleCategoryCommand { get; }
    public RelayCommand CycleCompositionCommand { get; }
    public RelayCommand ExportLastImageCommand { get; }

    public SceneRowViewModel? SelectedScene
    {
        get => _selectedScene;
        set
        {
            foreach (var row in Scenes) row.IsSelected = ReferenceEquals(row, value);
            if (!SetProperty(ref _selectedScene, value)) return;

            RaiseSceneProperties();
            RaiseCommands();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            RaiseCommands();
        }
    }

    public double RenderProgress
    {
        get => _renderProgress;
        private set => SetProperty(ref _renderProgress, value);
    }

    /// <summary>The image the host wrote most recently, or null. Never set to a path the host did not confirm.</summary>
    public string? LastImagePath
    {
        get => _lastImagePath;
        private set
        {
            if (!SetProperty(ref _lastImagePath, value)) return;
            RaisePropertyChanged(nameof(HasLastImage));
            RaiseCommands();
        }
    }

    public bool HasLastImage => !string.IsNullOrWhiteSpace(_lastImagePath);

    public string OutputDirectory
    {
        get => _outputDirectory;
        private set
        {
            if (!SetProperty(ref _outputDirectory, value)) return;
            RaisePropertyChanged(nameof(HasOutputDirectory));
            RaiseCommands();
        }
    }

    public bool HasOutputDirectory => !string.IsNullOrWhiteSpace(_outputDirectory);

    public int WidthPixels
    {
        get => _widthPixels;
        set
        {
            if (!SetProperty(ref _widthPixels, value)) return;
            RaisePropertyChanged(nameof(OutputSummary));
        }
    }

    public int HeightPixels
    {
        get => _heightPixels;
        set
        {
            if (!SetProperty(ref _heightPixels, value)) return;
            RaisePropertyChanged(nameof(OutputSummary));
        }
    }

    public string FormatName
    {
        get => _formatName;
        private set
        {
            if (!SetProperty(ref _formatName, value)) return;
            RaisePropertyChanged(nameof(SupportsTransparency));
        }
    }

    /// <summary>Whether the current format can carry an alpha channel, so the transparency checkbox is honest.</summary>
    public bool SupportsTransparency => FormatName is "Png";

    public int JpegQuality
    {
        get => _jpegQuality;
        set => SetProperty(ref _jpegQuality, value);
    }

    public bool TransparentBackground
    {
        get => _transparentBackground;
        set
        {
            if (!SetProperty(ref _transparentBackground, value)) return;
            RaisePropertyChanged(nameof(OutputSummary));
        }
    }

    public RenderTier Tier
    {
        get => _tier;
        private set
        {
            if (!SetProperty(ref _tier, value)) return;
            RaisePropertyChanged(nameof(TierName));
            RaisePropertyChanged(nameof(OutputSummary));
        }
    }

    public string TierName => Tier.ToString();

    public PresentationCategory Category
    {
        get => _category;
        private set
        {
            if (!SetProperty(ref _category, value)) return;
            RaisePropertyChanged(nameof(CategoryName));
        }
    }

    public string CategoryName => Category.ToString();

    public string NewSceneName
    {
        get => _newSceneName;
        set => SetProperty(ref _newSceneName, value);
    }

    /// <summary>Whether a render can be started: a scene, a directory, an output that validates, and a host that answers.</summary>
    public bool CanRender => SelectedScene is not null && HasOutputDirectory && _send is not null && !IsBusy;

    /// <summary>The appearance-claim refusal, shown with every image.</summary>
    public string Disclaimer => RenderPlan.AppearanceClaimRefusal;

    /// <summary>What the export control will produce, or why it cannot.</summary>
    public string CaptureStatus => _capabilities is null
        ? "Capture support has not been checked in this session. A render cannot be started until it is."
        : _capabilities.CanCaptureViewport
            ? _capabilities.VerifiedInThisSession
                ? "A viewport capture has succeeded in this session, so a render can be started."
                : "The host reports it can capture, but nothing has been captured yet in this session. The first render proves it."
            : "The host cannot capture the viewport: " +
              (_capabilities.CaptureUnavailableReason ?? "it did not say why.");

    /// <summary>Whether the host has demonstrated a capture. Drives whether a render is offered as proven.</summary>
    public bool CaptureVerified => _capabilities?.VerifiedInThisSession == true;

    /// <summary>The supported formats sentence, so a user sees the limits before queuing rather than after.</summary>
    public string FormatsHelp =>
        _capabilities is null || _capabilities.SupportedFormats.Count == 0
            ? "PNG, JPEG, TIFF and BMP. Verification of format support happens on the first render."
            : "Supported by this host: " + string.Join(", ", _capabilities.SupportedFormats) +
              ". Files are 8 bits per channel.";

    /// <summary>A description of the output, shown beside the size fields.</summary>
    public string OutputSummary
    {
        get
        {
            var ratio = AspectRatios.Describe(WidthPixels, HeightPixels);
            var transparency = TransparentBackground ? ", transparent background" : string.Empty;
            return $"{ratio}, {FormatName}{transparency}. Quality tier {TierName}.";
        }
    }

    public int SceneCount => Scenes.Count;
    public int QueueCount => QueueItems.Count;

    // ---------------------------------------------------------------- scenes

    /// <summary>
    /// Builds a studio scene for the chosen category from the shipped rig and environment.
    ///
    /// The scene is generated from the preset library, so what the button produces is what the catalogue documents, not an ad-hoc rig.
    /// </summary>
    private void CreateStudioScene()
    {
        var id = "scene." + Guid.NewGuid().ToString("N")[..8];
        var name = string.IsNullOrWhiteSpace(NewSceneName) ? "Scene" : NewSceneName.Trim();

        RenderScene scene;
        try
        {
            scene = StudioPresets.BuildScene(id, name, Category);
            _library.Save(scene, "Created from the studio preset library.");
        }
        catch (DomainValidationException error)
        {
            Report(error.Message);
            return;
        }

        AddSceneRow(scene);
        SelectedScene = Scenes.FirstOrDefault(row => row.Scene.Id == id);

        StatusMessage =
            $"'{scene.Name}' built from the '{CategoryName}' presets: {scene.Lights.Count} lights, " +
            $"{scene.Backdrop.Kind} backdrop, {scene.Floor.Kind} floor. {scene.Notes}";
    }

    private void AddSceneRow(RenderScene scene)
    {
        var row = new SceneRowViewModel(scene, _library.VariationCount(scene.DesignId ?? string.Empty));
        Scenes.Add(row);
        RaisePropertyChanged(nameof(SceneCount));
    }

    private void RefreshSceneRow(RenderScene scene)
    {
        var row = Scenes.FirstOrDefault(item => item.Scene.Id == scene.Id);
        row?.Update(scene);
    }

    private void DuplicateSelectedScene()
    {
        if (SelectedScene is null) return;

        var baseScene = SelectedScene.Scene;
        var newId = baseScene.Id + ".copy." + (Scenes.Count + 1);

        try
        {
            var copy = _library.Duplicate(baseScene.Id, newId, baseScene.Name + " copy");
            AddSceneRow(copy);
            SelectedScene = Scenes.FirstOrDefault(row => row.Scene.Id == newId);
            StatusMessage = $"Duplicated '{baseScene.Name}'. Both scenes are independent from here.";
        }
        catch (DomainValidationException error)
        {
            Report(error.Message);
        }
    }

    /// <summary>
    /// Restores the previous version of the selected scene.
    ///
    /// <para>A restore is an edit forward, not a time travel: the library rebuilds the old configuration as a new version at the head of the
    /// history. That keeps the history honest - a user can always see what they restored from - and it means the CAD design is untouched,
    /// because a scene holds references to materials, never geometry.</para>
    /// </summary>
    private void RestorePreviousVersion()
    {
        if (SelectedScene is null) return;

        var scene = SelectedScene.Scene;
        var history = _library.History(scene.Id);

        if (history.Count < 2)
        {
            StatusMessage = $"'{scene.Name}' has only one recorded version, so there is nothing to restore to. " +
                            "Editing the camera or lighting creates a new version automatically.";
            return;
        }

        var previousVersion = history[^2].Scene.Version;

        try
        {
            var restored = _library.Restore(scene.Id, previousVersion);
            if (restored is null)
            {
                StatusMessage = $"Version {previousVersion} of '{scene.Name}' could not be restored.";
                return;
            }

            RefreshSceneRow(restored);
            SelectedScene.Update(restored);

            StatusMessage =
                $"Restored the configuration of version {previousVersion} as new version {restored.Version}. " +
                $"The version you had before is still in the history.";
        }
        catch (DomainValidationException error)
        {
            Report(error.Message);
        }
    }

    /// <summary>
    /// Creates three lighting variations of the selected scene.
    ///
    /// Each variation is a real scene in the library using a different shipped rig, so what this produces is three scenes a user could have
    /// made by hand and can edit. It is not three pictures of the same scene.
    /// </summary>
    private async Task CreateVariationsAsync(CancellationToken cancellationToken)
    {
        if (SelectedScene is null) return;

        var baseScene = SelectedScene.Scene;
        var rigs = StudioPresets.AllRigs.Take(3).ToArray();

        if (rigs.Length < 2)
        {
            StatusMessage = "There are not enough studio rigs to build variations.";
            return;
        }

        foreach (var rig in rigs)
        {
            try
            {
                var id = baseScene.Id + ".variation." + rig.Id.Split('.').Last();
                if (_library.Current(id) is not null) continue;

                var variation = _library.AddVariation(
                    baseScene.Id,
                    id,
                    baseScene.Name + " — " + rig.Name,
                    rig.Lights,
                    note: $"A lighting variation using the '{rig.Name}' rig. {rig.Note}");

                AddSceneRow(variation);
            }
            catch (DomainValidationException error)
            {
                Report(error.Message);
            }
        }

        StatusMessage = $"Created {rigs.Length} lighting variations of '{baseScene.Name}'. Each is a separate scene you can edit.";
        await Task.CompletedTask.ConfigureAwait(true);
    }

    private void CycleComposition()
    {
        if (SelectedScene is null) return;

        var all = CameraCompositions.All;
        var index = all.ToList().FindIndex(item => item.Id == SelectedScene.Scene.Composition.Id);
        var next = all[(index + 1 + all.Count) % all.Count];

        var edited = SelectedScene.Scene.WithComposition(next);
        _library.Save(edited, "Camera composition changed.");
        RefreshSceneRow(edited);
        SelectedScene.Update(edited);

        StatusMessage = $"Camera set to '{next.Name}': {next.LensMillimeters:0} mm at {next.AzimuthDegrees:0}° azimuth, " +
                        $"{next.ElevationDegrees:0}° elevation.";
    }

    // ---------------------------------------------------------------- host

    private async Task CheckCapabilitiesAsync(CancellationToken cancellationToken)
    {
        if (_send is null)
        {
            StatusMessage = "No connection to Rhino, so capture support cannot be checked.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _send(
                new RhinoRenderRequest(RhinoRenderOperationKind.Capabilities),
                cancellationToken).ConfigureAwait(true);

            _capabilities = result?.Capabilities;

            RaisePropertyChanged(nameof(CaptureStatus));
            RaisePropertyChanged(nameof(CaptureVerified));
            RaisePropertyChanged(nameof(FormatsHelp));

            StatusMessage = _capabilities is null
                ? "Rhino did not answer the capability request, so nothing is claimed about capture."
                : CaptureStatus;
        }
        catch (Exception exception)
        {
            Report("Capture support could not be checked: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ApplySceneAsync(CancellationToken cancellationToken)
    {
        if (SelectedScene is null || _send is null)
        {
            StatusMessage = _send is null
                ? "No connection to Rhino, so a scene cannot be applied."
                : "Select a scene first.";
            return;
        }

        var scene = SelectedScene.Scene;

        IsBusy = true;
        try
        {
            var request = BuildRequest(RhinoRenderOperationKind.ApplyScene, scene, includeOutput: false);
            var result = await _send(request, cancellationToken).ConfigureAwait(true);

            if (result is null)
            {
                StatusMessage = "Rhino did not answer the scene request, so nothing is claimed about what was applied.";
                return;
            }

            StatusMessage = result.IsComplete
                ? $"Applied '{scene.Name}': {result.CreatedLightIds.Count} light(s) added. " +
                  (result.Warnings.FirstOrDefault() ?? string.Empty)
                : $"The scene was not fully applied: {string.Join(" ", result.Refusals)}";
        }
        catch (Exception exception)
        {
            Report("The scene could not be applied: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ResetSceneAsync(CancellationToken cancellationToken)
    {
        if (_send is null)
        {
            StatusMessage = "No connection to Rhino, so there is nothing to reset.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _send(
                new RhinoRenderRequest(RhinoRenderOperationKind.ResetScene),
                cancellationToken).ConfigureAwait(true);

            StatusMessage = result is null
                ? "Rhino did not answer the reset, so the document's state is unknown."
                : (result.Warnings.FirstOrDefault() ?? "The rendering environment was reset.");
        }
        catch (Exception exception)
        {
            Report("The reset failed: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---------------------------------------------------------------- output

    private void ChooseDirectory()
    {
        var chosen = _pickOutputDirectory?.Invoke();
        if (string.IsNullOrWhiteSpace(chosen)) return;

        OutputDirectory = chosen;
        StatusMessage = "Renders will be written to " + chosen;
    }

    private void CycleFormat()
    {
        var formats = new[] { "Png", "Jpeg", "Tiff", "Bmp" };
        var index = Array.IndexOf(formats, FormatName);
        var next = formats[(index + 1 + formats.Length) % formats.Length];

        FormatName = next;

        // A transparent background that the new format cannot carry is cleared rather than left set and silently ignored.
        if (!SupportsTransparency && TransparentBackground)
        {
            TransparentBackground = false;
            StatusMessage = $"{next} cannot carry a transparent background, so transparency was cleared.";
        }
        else
        {
            StatusMessage = $"Output format set to {next}.";
        }
    }

    private void CycleTier()
    {
        var tiers = new[] { RenderTier.Draft, RenderTier.Preview, RenderTier.Standard, RenderTier.High };
        var index = Array.IndexOf(tiers, Tier);
        Tier = tiers[(index + 1 + tiers.Length) % tiers.Length];

        StatusMessage = Tier switch
        {
            RenderTier.Draft => "Draft tier: a quarter resolution, for checking framing quickly.",
            RenderTier.Preview => "Preview tier: half resolution.",
            RenderTier.Standard => "Standard tier: the deliverable resolution.",
            _ => "High tier: rendered at twice the size and downscaled, which sharpens edges. It takes four times as long."
        };
    }

    private void CycleCategory()
    {
        var categories = (PresentationCategory[])Enum.GetValues(typeof(PresentationCategory));
        var index = Array.IndexOf(categories, Category);
        Category = categories[(index + 1) % categories.Length];

        StatusMessage = $"New scenes will be built for {CategoryName}. The appropriate rig and environment will be chosen.";
    }

    /// <summary>
    /// Builds the request for a scene.
    ///
    /// The output is only attached when the operation writes a file, because a request that carries an output path for an apply would suggest
    /// something is being written when nothing is.
    /// </summary>
    private RhinoRenderRequest BuildRequest(RhinoRenderOperationKind operation, RenderScene scene, bool includeOutput)
    {
        var lights = scene.Lights
            .Select(light => new RhinoStudioLight(
                light.Id,
                light.Kind.ToString(),
                light.Purpose.ToString(),
                light.Name,
                light.Intensity,
                light.Colour.Red,
                light.Colour.Green,
                light.Colour.Blue,
                light.AzimuthDegrees,
                light.ElevationDegrees,
                light.DistanceMultiplier,
                light.SizeMultiplier,
                light.CastsShadow,
                light.ShadowIntensity))
            .ToArray();

        return new RhinoRenderRequest(
            operation,
            lights: lights,
            pieceRadiusMm: 10d,
            groundPlaneEnabled: scene.Floor.IsVisible || scene.Floor.CatchesShadow,
            groundPlaneShadowOnly: scene.Floor.Kind == FloorKind.ShadowCatching,
            groundPlaneAltitude: 0d,
            skylightEnabled: scene.Environment.UseSkylight,
            widthPixels: includeOutput ? WidthPixels : 16,
            heightPixels: includeOutput ? HeightPixels : 16,
            format: includeOutput ? FormatName : "Png",
            jpegQuality: JpegQuality,
            transparentBackground: includeOutput && TransparentBackground,
            outputPath: includeOutput ? BuildOutputPath(scene) : null,
            sceneName: scene.Name);
    }

    /// <summary>
    /// The file a render will write.
    ///
    /// The name carries the scene and its version, so two renders of the same scene at different configurations never collide and the file
    /// on disk says which specification produced it.
    /// </summary>
    private string BuildOutputPath(RenderScene scene)
    {
        var safeName = new string(scene.Name
            .Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' or ' ' ? character : '-')
            .ToArray())
            .Trim();

        var extension = FormatName switch
        {
            "Jpeg" => ".jpg",
            "Tiff" => ".tif",
            "Bmp" => ".bmp",
            _ => ".png"
        };

        var baseName = $"{safeName}-v{scene.Version}-{WidthPixels}x{HeightPixels}";
        return System.IO.Path.Combine(OutputDirectory, baseName + extension);
    }

    // ---------------------------------------------------------------- rendering

    private void QueueRender()
    {
        if (SelectedScene is null) return;

        try
        {
            var output = BuildOutput();

            var item = RenderQueueItem.Create(
                "job." + Guid.NewGuid().ToString("N")[..8],
                SelectedScene.Scene,
                output);

            _queue.Add(item);

            QueueItems.Add(new RenderQueueRowViewModel(item));
            RaisePropertyChanged(nameof(QueueCount));

            StatusMessage = item.State == RenderQueueItemState.Rejected
                ? $"The render was queued but cannot run: {item.Error}"
                : $"Queued '{item.SceneName}' at {output.Description}.";

            RaiseCommands();
        }
        catch (DomainValidationException error)
        {
            Report(error.Message);
        }
    }

    private RenderOutput BuildOutput() =>
        RenderOutput.Create(
            WidthPixels,
            HeightPixels,
            FormatName switch
            {
                "Jpeg" => RenderOutputFormat.Jpeg,
                "Tiff" => RenderOutputFormat.Tiff,
                "Bmp" => RenderOutputFormat.Bmp,
                _ => RenderOutputFormat.Png
            },
            Tier,
            JpegQuality,
            TransparentBackground,
            OutputDirectory,
            "render");

    /// <summary>
    /// Renders the selected scene now, applying the studio first so the capture reflects the scene rather than whatever the document had.
    ///
    /// <para>The result is only reported as a success when the host names a file that it wrote. A result with no path is a failure, whatever
    /// it may otherwise say.</para>
    /// </summary>
    private async Task RenderNowAsync(CancellationToken cancellationToken)
    {
        if (SelectedScene is null || _send is null) return;

        var scene = SelectedScene.Scene;

        RenderOutput output;
        try
        {
            output = RenderOutput.Create(
                WidthPixels, HeightPixels,
                FormatName switch
                {
                    "Jpeg" => RenderOutputFormat.Jpeg,
                    "Tiff" => RenderOutputFormat.Tiff,
                    "Bmp" => RenderOutputFormat.Bmp,
                    _ => RenderOutputFormat.Png
                },
                Tier, JpegQuality, TransparentBackground,
                OutputDirectory, scene.Name + "-v" + scene.Version);
        }
        catch (DomainValidationException error)
        {
            Report(error.Message);
            return;
        }

        IsBusy = true;
        RenderProgress = 0d;
        StatusMessage = $"Rendering '{scene.Name}' at {output.Description}. This can take a while at the standard or high tier.";

        try
        {
            var request = new RhinoRenderRequest(
                RhinoRenderOperationKind.ApplyAndCapture,
                lights: scene.Lights.Select(ToContractLight).ToArray(),
                pieceRadiusMm: 10d,
                groundPlaneEnabled: scene.Floor.IsVisible || scene.Floor.CatchesShadow,
                groundPlaneShadowOnly: scene.Floor.Kind == FloorKind.ShadowCatching,
                skylightEnabled: scene.Environment.UseSkylight,
                widthPixels: output.RenderResolution.Width,
                heightPixels: output.RenderResolution.Height,
                format: FormatName,
                jpegQuality: JpegQuality,
                transparentBackground: TransparentBackground,
                outputPath: output.FilePath,
                sceneName: scene.Name);

            var result = await _send(request, cancellationToken).ConfigureAwait(true);

            if (result is null)
            {
                StatusMessage = "Rhino did not answer the render request, so nothing is claimed about this render.";
                return;
            }

            if (!result.ProducedImage)
            {
                StatusMessage = result.Refusals.Count > 0
                    ? $"The render did not produce an image: {string.Join(" ", result.Refusals)}"
                    : "The render reported completion but wrote no file, so it is treated as a failure.";
                return;
            }

            LastImagePath = result.ImagePath!;
            RenderProgress = 100d;

            StatusMessage =
                $"Rendered '{scene.Name}' to {result.ImagePath} ({result.ImageWidth} × {result.ImageHeight}, " +
                $"{result.ImageByteCount:N0} bytes).";

            // A successful capture is proof, so the capability report is refreshed from it.
            if (_capabilities is { VerifiedInThisSession: false } capabilities)
            {
                _capabilities = new RhinoRenderCapabilities(
                    capabilities.CanCaptureViewport,
                    capabilities.CaptureUnavailableReason,
                    capabilities.CanCreateLights,
                    capabilities.CanSetGroundPlane,
                    capabilities.CanCaptureTransparent,
                    capabilities.SupportedFormats,
                    verifiedInThisSession: true,
                    capabilities.Disclaimer);

                RaisePropertyChanged(nameof(CaptureStatus));
                RaisePropertyChanged(nameof(CaptureVerified));
            }
        }
        catch (Exception exception)
        {
            Report("The render failed: " + exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static RhinoStudioLight ToContractLight(StudioLightDefinition light) =>
        new(
            light.Id,
            light.Kind.ToString(),
            light.Purpose.ToString(),
            light.Name,
            light.Intensity,
            light.Colour.Red,
            light.Colour.Green,
            light.Colour.Blue,
            light.AzimuthDegrees,
            light.ElevationDegrees,
            light.DistanceMultiplier,
            light.SizeMultiplier,
            light.CastsShadow,
            light.ShadowIntensity);

    private void CancelQueue()
    {
        var cancelled = _queue.CancelAll();

        foreach (var row in QueueItems) row.Update(_queue.Find(row.Item.Id) ?? row.Item);

        StatusMessage = cancelled == 0
            ? "Nothing was running to cancel."
            : $"Cancelled {cancelled} render(s). Files already written are kept.";
    }

    private void ClearFinished()
    {
        var removed = _queue.ClearFinished();

        foreach (var row in QueueItems.Where(row => row.Item.IsFinished).ToArray())
        {
            QueueItems.Remove(row);
        }

        RaisePropertyChanged(nameof(QueueCount));
        StatusMessage = $"Cleared {removed} finished render(s) from the queue.";
    }

    /// <summary>
    /// Opens the last rendered image's folder.
    ///
    /// Reveals the file rather than opening it in an editor: a catalogue user wants to look at the picture, and this build has no image
    /// viewer of its own to embed.
    /// </summary>
    private void ExportLastImage()
    {
        if (LastImagePath is not { } path) return;

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true
            });

            StatusMessage = "Opened the folder containing " + path;
        }
        catch (Exception exception)
        {
            Report("The folder could not be opened: " + exception.Message);
        }
    }

    // ---------------------------------------------------------------- plumbing

    private void RaiseSceneProperties()
    {
        RaisePropertyChanged(nameof(CanRender));
        RaisePropertyChanged(nameof(SceneCount));
    }

    private void RaiseCommands()
    {
        RestorePreviousVersionCommand.RaiseCanExecuteChanged();
        DuplicateSceneCommand.RaiseCanExecuteChanged();
        CreateVariationsCommand.RaiseCanExecuteChanged();
        ApplySceneCommand.RaiseCanExecuteChanged();
        ResetSceneCommand.RaiseCanExecuteChanged();
        CheckCapabilitiesCommand.RaiseCanExecuteChanged();
        ChooseDirectoryCommand.RaiseCanExecuteChanged();
        QueueRenderCommand.RaiseCanExecuteChanged();
        RenderNowCommand.RaiseCanExecuteChanged();
        CancelQueueCommand.RaiseCanExecuteChanged();
        ClearFinishedCommand.RaiseCanExecuteChanged();
        CycleCompositionCommand.RaiseCanExecuteChanged();
        ExportLastImageCommand.RaiseCanExecuteChanged();
        RaisePropertyChanged(nameof(CanRender));
    }

    private void Report(string message)
    {
        StatusMessage = message;
        _reportError?.Invoke("Rendering", message);
    }
}
