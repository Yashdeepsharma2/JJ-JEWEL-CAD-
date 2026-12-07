using System.Collections.ObjectModel;
using System.Globalization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The advanced modelling workspace: NURBS curves and surfaces, sweeps, lofts, revolves, SubD forms, decorated
/// surfaces, Booleans and continuity analysis, plus the typed AI command box.
///
/// Three properties make this workspace honest rather than decorative.
///
/// Every readout is a measurement. The preview is built by the domain engine on the UI thread, and the panel prints
/// the part count, the closed-solid count, the volume the engine computed and the engine version that produced it.
/// A preview that cannot be built prints the engine's own error code and adds nothing.
///
/// The AI box cannot emit geometry. A request is interpreted into a closed typed intent, compiled and measured
/// locally, and shown with the restatement of what was understood. Only an explicit Approve-then-generate reaches
/// Rhino, and the wire payload is the same domain configuration the preview measured -- not a re-parse of the text.
///
/// Failure never erases what is on screen. A regeneration that Rhino refuses leaves the previous geometry in the
/// document and the view model says so, because a workspace that blanked the preview on an error would be lying
/// about the model that is still there.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private IAdvancedGeometryModellingService _surfaceHost = null!;
    private AdvancedGeometryEngine _surfaceEngine = null!;
    private AdvancedGeometryCommandCompiler _surfaceCompiler = null!;

    private string _surfaceDesignId = Guid.NewGuid().ToString("D");
    private string _surfaceComponentId = Guid.NewGuid().ToString("N");
    private string _surfaceAiRequest =
        "Create an organic floral pendant with smooth curved surfaces, a raised center and a symmetrical " +
        "decorative pattern.";

    private string _surfaceCategory = nameof(AdvancedGeometryCategory.DecorativeSurface);
    private string _surfaceSubdPrimitive = nameof(SubdPrimitive.Torus);
    private string _surfaceDecoration = nameof(JJ.JewelCad.Domain.SurfaceDecoration.RepeatingMotif);
    private string _surfaceSize = "30";
    private string _surfaceDepth = "0.8";
    private string _surfaceRepeats = "12";
    private string _surfaceSections = "32";
    private string _surfaceDegree = "3";
    private bool _surfaceSymmetric = true;

    private bool _surfaceHasPlan;
    private bool _surfacePlanApproved;
    private string _surfacePlanSummary = string.Empty;
    private string _surfacePlanRestatement = string.Empty;
    private string _surfaceValidationStatus = "No advanced geometry has been planned yet.";
    private string _surfaceVolumeReadout = "-";
    private string _surfaceSolidReadout = "-";
    private string _surfaceEngineReadout = AdvancedGeometryEngine.Version;
    private string _surfaceContinuityReadout = "Continuity has not been measured.";
    private bool _surfaceIsBusy;

    private AdvancedGeometryIntent? _surfaceIntent;
    private IReadOnlyList<GeometryValidationIssue> _surfaceIssues = Array.Empty<GeometryValidationIssue>();
    private IReadOnlyList<AdvancedGeometryCompiledStep> _surfaceSteps =
        Array.Empty<AdvancedGeometryCompiledStep>();

    public ObservableCollection<string> SurfaceCategoryList { get; } = new(
        Enum.GetNames(typeof(AdvancedGeometryCategory)));

    public ObservableCollection<string> SurfaceSubdPrimitiveList { get; } = new(
        Enum.GetNames(typeof(SubdPrimitive)));

    public ObservableCollection<string> SurfaceDecorationList { get; } = new(
        Enum.GetNames(typeof(SurfaceDecoration)));

    public ObservableCollection<GeometryValidationIssue> SurfaceIssues { get; } = new();

    public RelayCommand InterpretSurfaceRequestCommand { get; private set; } = null!;
    public AsyncRelayCommand GenerateSurfaceCommand { get; private set; } = null!;
    public AsyncRelayCommand RegenerateSurfaceCommand { get; private set; } = null!;
    public RelayCommand NewSurfaceDesignCommand { get; private set; } = null!;
    public AsyncRelayCommand InspectSurfaceCommand { get; private set; } = null!;

    private void InitializeSurface(IAdvancedGeometryModellingService host)
    {
        _surfaceHost = host ?? throw new ArgumentNullException(nameof(host));
        _surfaceEngine = new AdvancedGeometryEngine();
        _surfaceCompiler = new AdvancedGeometryCommandCompiler(_surfaceEngine);

        InterpretSurfaceRequestCommand = new RelayCommand(InterpretSurfaceRequest);
        GenerateSurfaceCommand = new AsyncRelayCommand(GenerateSurfaceAsync, CanGenerateSurface);
        GenerateSurfaceCommand.ExecutionFailed += (_, e) =>
            ReportFailure(e.Exception, "Advanced geometry generation failed. No unreviewed operation was sent.");
        RegenerateSurfaceCommand = new AsyncRelayCommand(RegenerateSurfaceAsync, CanRegenerateSurface);
        RegenerateSurfaceCommand.ExecutionFailed += (_, e) =>
            ReportFailure(e.Exception, "Advanced geometry regeneration failed. The previous geometry is unchanged.");
        InspectSurfaceCommand = new AsyncRelayCommand(InspectSurfaceAsync, CanInspectSurface);
        NewSurfaceDesignCommand = new RelayCommand(NewSurfaceDesign);
    }

    // ---- inputs ------------------------------------------------------------------------------------

    public string SurfaceAiRequest
    {
        get => _surfaceAiRequest;
        set
        {
            if (!SetProperty(ref _surfaceAiRequest, value)) return;
            // Editing the request invalidates the plan: an approved plan describes the text that produced it.
            _surfaceHasPlan = false;
            _surfacePlanApproved = false;
            RaisePropertyChanged(nameof(SurfaceCanGenerate));
            GenerateSurfaceCommand.RaiseCanExecuteChanged();
        }
    }

    public string SurfaceCategory
    {
        get => _surfaceCategory;
        set
        {
            if (!SetProperty(ref _surfaceCategory, value)) return;
            InvalidateSurfacePlan();
            RaisePropertyChanged(nameof(SurfaceIsSubd));
            RaisePropertyChanged(nameof(SurfaceIsDecorative));
        }
    }

    public string SurfaceSubdPrimitive
    {
        get => _surfaceSubdPrimitive;
        set
        {
            if (SetProperty(ref _surfaceSubdPrimitive, value)) InvalidateSurfacePlan();
        }
    }

    public string SurfaceDecoration
    {
        get => _surfaceDecoration;
        set
        {
            if (SetProperty(ref _surfaceDecoration, value)) InvalidateSurfacePlan();
        }
    }

    public string SurfaceSize
    {
        get => _surfaceSize;
        set
        {
            if (SetProperty(ref _surfaceSize, value)) InvalidateSurfacePlan();
        }
    }

    public string SurfaceDepth
    {
        get => _surfaceDepth;
        set
        {
            if (SetProperty(ref _surfaceDepth, value)) InvalidateSurfacePlan();
        }
    }

    public string SurfaceRepeats
    {
        get => _surfaceRepeats;
        set
        {
            if (SetProperty(ref _surfaceRepeats, value)) InvalidateSurfacePlan();
        }
    }

    public string SurfaceSections
    {
        get => _surfaceSections;
        set
        {
            if (SetProperty(ref _surfaceSections, value)) InvalidateSurfacePlan();
        }
    }

    public string SurfaceDegree
    {
        get => _surfaceDegree;
        set
        {
            if (SetProperty(ref _surfaceDegree, value)) InvalidateSurfacePlan();
        }
    }

    public bool SurfaceSymmetric
    {
        get => _surfaceSymmetric;
        set
        {
            if (SetProperty(ref _surfaceSymmetric, value)) InvalidateSurfacePlan();
        }
    }

    public bool SurfaceIsSubd => _surfaceCategory == nameof(AdvancedGeometryCategory.SubdForm);
    public bool SurfaceIsDecorative => _surfaceCategory == nameof(AdvancedGeometryCategory.DecorativeSurface);
    public bool SurfaceHasPlan => _surfaceHasPlan;
    public bool SurfacePlanApproved => _surfacePlanApproved;
    public bool SurfaceIsBusy => _surfaceIsBusy;

    public bool SurfaceCanGenerate => _surfaceHasPlan && !_surfaceIsBusy;

    public string SurfacePlanSummary
    {
        get => _surfacePlanSummary;
        private set => SetProperty(ref _surfacePlanSummary, value);
    }

    /// <summary>The restatement of what the request was understood to ask for. Shown before approval, always.</summary>
    public string SurfacePlanRestatement
    {
        get => _surfacePlanRestatement;
        private set => SetProperty(ref _surfacePlanRestatement, value);
    }

    public string SurfaceValidationStatus
    {
        get => _surfaceValidationStatus;
        private set => SetProperty(ref _surfaceValidationStatus, value);
    }

    public string SurfaceVolumeReadout
    {
        get => _surfaceVolumeReadout;
        private set => SetProperty(ref _surfaceVolumeReadout, value);
    }

    public string SurfaceSolidReadout
    {
        get => _surfaceSolidReadout;
        private set => SetProperty(ref _surfaceSolidReadout, value);
    }

    public string SurfaceEngineReadout
    {
        get => _surfaceEngineReadout;
        private set => SetProperty(ref _surfaceEngineReadout, value);
    }

    public string SurfaceContinuityReadout
    {
        get => _surfaceContinuityReadout;
        private set => SetProperty(ref _surfaceContinuityReadout, value);
    }

    // ---- plan --------------------------------------------------------------------------------------

    /// <summary>
    /// Interprets the request and measures it locally. Nothing reaches Rhino: this is the preview, and it is built
    /// from the same domain configuration the wire payload will carry.
    /// </summary>
    private void InterpretSurfaceRequest()
    {
        try
        {
            BuildSurfacePlan(_surfaceAiRequest);
        }
        catch (DomainValidationException exception)
        {
            ClearSurfacePlan("The request could not be interpreted: " + exception.Message);
        }
    }

    private void BuildSurfacePlan(string requestText)
    {
        var intent = _surfaceCompiler.Interpret(requestText);
        ApplyIntentToEditors(intent);
        var plan = _surfaceCompiler.Compile(intent, _surfaceComponentId);

        _surfaceIntent = intent;
        _surfaceSteps = plan.Steps;
        _surfaceIssues = plan.Issues;
        _surfaceHasPlan = true;
        _surfacePlanApproved = false;

        SurfaceIssues.Clear();
        foreach (var issue in plan.Issues) SurfaceIssues.Add(issue);

        SurfacePlanRestatement = "Understood as: " + intent.Describe() + ".";
        SurfacePlanSummary = plan.Summary;
        SurfaceValidationStatus = plan.Succeeded
            ? $"Preview built and measured: {plan.SolidCount} closed solid(s). Nothing has been sent to Rhino."
            : "The plan was rejected. Nothing was built and nothing will be sent to Rhino.";
        SurfaceVolumeReadout = plan.Succeeded
            ? plan.TotalVolumeCubicMillimeters.ToString("0.000", CultureInfo.InvariantCulture) + " mm3"
            : "-";
        SurfaceSolidReadout = plan.Succeeded
            ? $"{plan.SolidCount} closed, {plan.Steps.Sum(step => step.Geometry.Parts.Count) - plan.SolidCount} " +
              "open or non-solid"
            : "-";
        SurfaceEngineReadout = AdvancedGeometryEngine.Version;
        RaisePropertyChanged(nameof(SurfaceHasPlan));
        GenerateSurfaceCommand.RaiseCanExecuteChanged();
        RegenerateSurfaceCommand.RaiseCanExecuteChanged();
        InspectSurfaceCommand.RaiseCanExecuteChanged();
    }

    /// <summary>
    /// Reflects the interpreted intent back into the editors, so the user sees exactly which numbers the request
    /// resolved to and can correct one without retyping the sentence.
    /// </summary>
    private void ApplyIntentToEditors(AdvancedGeometryIntent intent)
    {
        _surfaceCategory = intent.Category.ToString();
        if (intent.SubdPrimitive is { } primitive) _surfaceSubdPrimitive = primitive.ToString();
        _surfaceDecoration = intent.Decoration.ToString();
        _surfaceSize = intent.SizeMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
        _surfaceDepth = intent.DepthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
        _surfaceRepeats = intent.RepeatCount.ToString(CultureInfo.InvariantCulture);
        _surfaceSections = intent.Sections.ToString(CultureInfo.InvariantCulture);
        _surfaceDegree = intent.Degree.ToString(CultureInfo.InvariantCulture);
        _surfaceSymmetric = intent.Symmetric;
        RaisePropertyChanged(nameof(SurfaceCategory));
        RaisePropertyChanged(nameof(SurfaceSubdPrimitive));
        RaisePropertyChanged(nameof(SurfaceDecoration));
        RaisePropertyChanged(nameof(SurfaceSize));
        RaisePropertyChanged(nameof(SurfaceDepth));
        RaisePropertyChanged(nameof(SurfaceRepeats));
        RaisePropertyChanged(nameof(SurfaceSections));
        RaisePropertyChanged(nameof(SurfaceDegree));
        RaisePropertyChanged(nameof(SurfaceSymmetric));
        RaisePropertyChanged(nameof(SurfaceIsSubd));
        RaisePropertyChanged(nameof(SurfaceIsDecorative));
    }

    private void NewSurfaceDesign()
    {
        _surfaceDesignId = Guid.NewGuid().ToString("D");
        _surfaceComponentId = Guid.NewGuid().ToString("N");
        ClearSurfacePlan("A new advanced-geometry identity was created. Nothing has been sent to Rhino.");
    }

    private void InvalidateSurfacePlan()
    {
        _surfaceHasPlan = false;
        _surfacePlanApproved = false;
        GenerateSurfaceCommand.RaiseCanExecuteChanged();
        RegenerateSurfaceCommand.RaiseCanExecuteChanged();
        RaisePropertyChanged(nameof(SurfaceHasPlan));
        SurfaceValidationStatus = "A parameter changed. Re-interpret the request before generating.";
    }

    private void ClearSurfacePlan(string status)
    {
        _surfaceHasPlan = false;
        _surfacePlanApproved = false;
        _surfaceIntent = null;
        _surfaceSteps = Array.Empty<AdvancedGeometryCompiledStep>();
        _surfaceIssues = Array.Empty<GeometryValidationIssue>();
        SurfaceIssues.Clear();
        SurfacePlanSummary = string.Empty;
        SurfacePlanRestatement = string.Empty;
        SurfaceValidationStatus = status;
        SurfaceVolumeReadout = "-";
        SurfaceSolidReadout = "-";
        RaisePropertyChanged(nameof(SurfaceHasPlan));
        GenerateSurfaceCommand.RaiseCanExecuteChanged();
        RegenerateSurfaceCommand.RaiseCanExecuteChanged();
        InspectSurfaceCommand.RaiseCanExecuteChanged();
    }

    // ---- host operations ---------------------------------------------------------------------------

    private bool CanGenerateSurface() => _surfaceHasPlan && !_surfaceIsBusy;
    private bool CanRegenerateSurface() => _surfaceHasPlan && !_surfaceIsBusy;
    private bool CanInspectSurface() => !_surfaceIsBusy;

    private Task GenerateSurfaceAsync(CancellationToken cancellationToken) =>
        SendSurfaceAsync(SurfaceModellingOperation.Generate, cancellationToken);

    private Task RegenerateSurfaceAsync(CancellationToken cancellationToken) =>
        SendSurfaceAsync(SurfaceModellingOperation.Regenerate, cancellationToken);

    private async Task InspectSurfaceAsync(CancellationToken cancellationToken)
    {
        if (_surfaceIsBusy) return;
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
        {
            SurfaceValidationStatus = "No active Rhino document is available, so there is nothing to inspect.";
            return;
        }

        _surfaceIsBusy = true;
        RaisePropertyChanged(nameof(SurfaceIsBusy));
        try
        {
            var request = AdvancedGeometryModellingRequest.For(SurfaceModellingOperation.Inspect,
                ParseCategory(_surfaceCategory), string.Empty, document.DocumentId, _surfaceDesignId,
                _surfaceComponentId, document.Revision);
            var result = await _surfaceHost.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
            SurfaceValidationStatus = result.Succeeded
                ? $"Rhino reports {result.Objects.Count} object(s) for this component; " +
                  $"{result.SolidCount} are closed solids."
                : $"Inspection failed: {Describe(result)}";
            SurfaceIssues.Clear();
            foreach (var issue in result.Issues) SurfaceIssues.Add(issue);
        }
        finally
        {
            _surfaceIsBusy = false;
            RaisePropertyChanged(nameof(SurfaceIsBusy));
        }
    }

    /// <summary>
    /// Sends the approved plan to Rhino. The payload is rebuilt from the same intent the preview measured, so the
    /// host cannot build a different shape from the one the user approved.
    /// </summary>
    private async Task SendSurfaceAsync(SurfaceModellingOperation operation,
        CancellationToken cancellationToken)
    {
        if (_surfaceIsBusy || _surfaceIntent is null) return;
        var intent = _surfaceIntent;
        var plan = _surfaceCompiler.Compile(intent, _surfaceComponentId);
        if (!plan.Succeeded)
        {
            SurfaceValidationStatus = "The plan is not valid, so nothing was sent to Rhino: " + plan.Summary;
            return;
        }

        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
        {
            SurfaceValidationStatus =
                "No active Rhino document is available. Open a document and refresh before generating.";
            return;
        }

        // The confirmation states what will be built and what the limitation is, because both are the user's to
        // accept. A generation that skipped this would be the AI acting inside Rhino without consent.
        var descriptor = DescribePlan(intent, plan);
        var confirmation =
            $"Build {descriptor.Label} in Rhino document '{document.Name}' (revision {document.Revision})?\n\n" +
            $"Design {_surfaceDesignId}\nComponent {_surfaceComponentId}\n" +
            $"{descriptor.Parts} part(s), {descriptor.Solids} closed solid(s), {descriptor.Volume:0.000} mm3\n\n" +
            $"{descriptor.Detail}\n" +
            "Rhino replaces only this component's managed advanced geometry, and only after every part passes " +
            "validation. Continue?";
        var confirmed = await _userInteraction
            .ConfirmAsync("Generate advanced geometry in Rhino", confirmation, cancellationToken)
            .ConfigureAwait(true);
        if (!confirmed)
        {
            SurfaceValidationStatus = "Generation canceled. No Rhino operation was sent.";
            return;
        }

        _surfaceIsBusy = true;
        RaisePropertyChanged(nameof(SurfaceIsBusy));
        GenerateSurfaceCommand.RaiseCanExecuteChanged();
        RegenerateSurfaceCommand.RaiseCanExecuteChanged();
        try
        {
            var approvalId = NewApprovalId();
            var request = new AdvancedGeometryModellingRequest(
                operation, intent.Category, approvalId, document.DocumentId, _surfaceDesignId,
                _surfaceComponentId, document.Revision,
                ControlPoints: null,
                Degree: intent.Degree,
                Sweep: null,
                Loft: intent.Category == AdvancedGeometryCategory.DecorativeSurface
                    ? PanelFor(intent)
                    : null,
                Revolve: null,
                Subd: intent.Category == AdvancedGeometryCategory.SubdForm
                    ? new SubdConfiguration(intent.SubdPrimitive ?? SubdPrimitive.Torus, intent.SizeMillimeters)
                    : null,
                Decoration: intent.Category == AdvancedGeometryCategory.DecorativeSurface
                    ? new SurfaceDecorationBuilder.DecorationConfiguration(intent.Decoration, intent.DepthMillimeters, intent.RepeatCount,
                        intent.Symmetric)
                    : null);

            var result = await _surfaceHost.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);

            if (result.Succeeded)
            {
                _surfacePlanApproved = true;
                RaisePropertyChanged(nameof(SurfacePlanApproved));
                SurfaceValidationStatus =
                    $"Rhino created {result.Objects.Count} object(s); {result.SolidCount} are closed solids; " +
                    $"{result.TotalVolumeCubicMillimeters.ToString("0.000", CultureInfo.InvariantCulture)} mm3. " +
                    "Undo in Rhino reverses this operation.";
                SurfaceVolumeReadout =
                    result.TotalVolumeCubicMillimeters.ToString("0.000", CultureInfo.InvariantCulture) + " mm3";
                SurfaceSolidReadout = $"{result.SolidCount} closed solid(s)";
                SurfaceContinuityReadout = result.AchievedContinuity == ContinuityLevel.Disconnected
                    ? "Continuity was not measured for this operation."
                    : $"Measured continuity: {result.AchievedContinuity}.";
            }
            else
            {
                // The previous geometry is still in the document unless the result says otherwise. Saying so is the
                // difference between an error message and a lie about the model.
                SurfaceValidationStatus = result.IsShowingPreviousGeometry
                    ? $"Generation failed: {Describe(result)} The version {result.RecoveredFromVersion} that was " +
                      "already in the document is unchanged."
                    : $"Generation failed: {Describe(result)}";
            }

            SurfaceIssues.Clear();
            foreach (var issue in result.Issues) SurfaceIssues.Add(issue);
        }
        finally
        {
            _surfaceIsBusy = false;
            RaisePropertyChanged(nameof(SurfaceIsBusy));
            GenerateSurfaceCommand.RaiseCanExecuteChanged();
            RegenerateSurfaceCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// What the confirmation says: the measured numbers from the same plan the preview displayed, never a promise
    /// about what the host will produce.
    /// </summary>
    private static (string Label, int Parts, int Solids, double Volume, string Detail) DescribePlan(
        AdvancedGeometryIntent intent, AdvancedGeometryPlanResult plan)
    {
        var parts = 0;
        foreach (var step in plan.Steps) parts += step.Geometry.Parts.Count;
        var detail = intent.Category == AdvancedGeometryCategory.SubdForm
            ? "A SubD form is a control cage; the limit surface is Rhino's, and a later conversion to NURBS or " +
              "mesh does not preserve cage editing."
            : intent.Category == AdvancedGeometryCategory.DecorativeSurface
                ? "The relief is built as separate closed solids on the base surface. The base surface is not " +
                  "modified, and lettering needs a host font."
                : "This is design geometry, not a certified castable or machinable form.";
        return (intent.Category.ToString(), parts, plan.SolidCount, plan.TotalVolumeCubicMillimeters, detail);
    }

    /// <summary>The loft configuration the decorated panel is built through, shared with the compiled preview.</summary>
    private LoftConfiguration PanelFor(AdvancedGeometryIntent intent)
    {
        var columns = Math.Clamp((int)Math.Round(intent.SizeMillimeters), 4, 64);
        return new LoftConfiguration(
            Math.Clamp(intent.RepeatCount, 2, AdvancedGeometryBounds.MaximumSections),
            columns, closedSections: true, capEnds: true);
    }

    private AdvancedGeometryCategory ParseCategory(string value) =>
        Enum.TryParse<AdvancedGeometryCategory>(value, out var category) &&
        Enum.IsDefined(typeof(AdvancedGeometryCategory), category)
            ? category
            : AdvancedGeometryCategory.DecorativeSurface;

    private static string Describe(AdvancedGeometryModellingResult result)
    {
        if (result.Issues.Count == 0) return result.FailureCode ?? "Rhino reported no detail.";
        foreach (var issue in result.Issues)
            if (issue.Severity == GeometryValidationSeverity.Error)
                return $"{issue.Code}: {issue.Message}";
        return result.FailureCode ?? result.Issues[0].Message;
    }

    private static string NewApprovalId()
    {
        var bytes = new byte[32];
        using var random = System.Security.Cryptography.RandomNumberGenerator.Create();
        random.GetBytes(bytes);
        var builder = new System.Text.StringBuilder(64);
        foreach (var value in bytes) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }
}
