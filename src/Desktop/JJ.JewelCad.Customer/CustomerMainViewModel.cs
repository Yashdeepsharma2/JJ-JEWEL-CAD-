using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Presentation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel : ObservableObject
{
    private const int MaximumPromptCharacters = 16_000;
    private const int MaximumAttachmentCount = 4;
    private const int MaximumAttachmentBytes = DesignDocumentReader.MaximumBytes;
    private const int MaximumAttachmentCharacters = 12_000;
    private static readonly IReadOnlyList<string> SupportedAttachmentExtensions = Array.AsReadOnly(new[] { ".txt", ".md", ".csv", ".docx" });

    private readonly IRhinoDocumentSessionService _rhino;
    private readonly ICadDocumentService _documents;
    private readonly JJ.JewelCad.Licensing.MachineLicenseClient _machineLicensing;
    private readonly ISecretStore _secretStore;
    private readonly IApplicationSettingsService _settings;
    private readonly IApplicationConfiguration _configuration;
    private readonly IOptions<SupabaseOptions> _supabase;
    private readonly IAiModelCatalog _modelCatalog;
    private readonly IAiProviderService _aiProvider;
    private readonly IDesignPlanService _plans;
    private readonly IUserInteractionService _userInteraction;
    private readonly ITextAttachmentPicker _attachmentPicker;
    private readonly ILogger<CustomerMainViewModel> _logger;
    private readonly ObservableCollection<TextAttachmentViewModel> _attachments = new();
    private readonly ObservableCollection<ConversationMessageViewModel> _conversationMessages = new();
    private IReadOnlyList<AiProviderDescriptor> _availableProviders = Array.Empty<AiProviderDescriptor>();
    private IReadOnlyList<AiModelDescriptor> _availableModels = Array.Empty<AiModelDescriptor>();
    private AiProviderDescriptor? _selectedProvider;
    private AiModelDescriptor? _selectedModel;
    private DesignPlan? _currentPlan;
    private string _status = "Ready";
    private string _rhinoStatus = "Rhino is not connected";
    private string _userStatus = "Checking machine plan";
    private string _theme = "System";
    private string _units = "Millimeters";
    private string _prompt = string.Empty;
    private string _toolSearchText = string.Empty;
    private string _planPreview = "No design plan yet. Draft a brief and create a typed plan to begin.";
    private string _activeDocumentName = "No active Rhino document";
    private string _activeDocumentRevision = "—";
    private string _rhinoVersion = "—";
    private bool _hasAiConsent;
    private bool _approvalConfirmed;
    private bool _isMachineLicensed;
    private bool _isRhinoConnected;
    private bool _showToolsPanel = true;
    private bool _showAiPanel = true;
    private bool _hasStoredProviderCredential;
    private bool _isProviderCredentialCheckComplete;
    private bool _credentialMutationPending;
    private bool _planExecutionAttempted;
    private bool _isStatusError;
    private double _toolsPanelWidth = WindowPlacementState.Default.ToolsPanelWidth;
    private double _aiPanelWidth = WindowPlacementState.Default.AiPanelWidth;
    private CancellationTokenSource? _credentialCheckCancellation;
    private readonly JJ.JewelCad.Infrastructure.Http.AiModelDiscoveryService _modelDiscovery;

    public CustomerMainViewModel(
        IRhinoDocumentSessionService rhino,
        ICadDocumentService documents,
        JJ.JewelCad.Licensing.MachineLicenseClient machineLicensing,
        ISecretStore secretStore,
        IApplicationSettingsService settings,
        IApplicationConfiguration configuration,
        IOptions<SupabaseOptions> supabase,
        IAiModelCatalog modelCatalog,
        JJ.JewelCad.Infrastructure.Http.AiModelDiscoveryService modelDiscovery,
        IAiProviderService aiProvider,
        JJ.JewelCad.AI.JewelleryProposalService visionProposals,
        IDesignPlanService plans,
        IRingBandModellingService ringBand,
        IRingDesignModellingService ringDesign,
        RingDesignTemplateLibrary ringDesignTemplates,
        IGemstoneModellingService gemstone,
        GemstoneCatalogue gemstoneCatalogue,
        ISettingModellingService settingModelling,
        IOrnamentModellingService ornaments,
        OrnamentDesignService ornamentDesign,
        OrnamentTemplateLibrary ornamentTemplates,
        IWristwearModellingService wristwear,
        IAdvancedGeometryModellingService advancedGeometry,
        ComponentLibraryService componentLibrary,
        ComponentAiAdvisor componentAdvisor,
        IComponentInsertionService componentInsertion,
        IComponentLibraryStore componentStore,
        IComponentLibraryFilePicker componentFilePicker,
        IAuditLog auditLog,
        IUserInteractionService userInteraction,
        ITextAttachmentPicker attachmentPicker,
        ILogger<CustomerMainViewModel> logger)
    {
        _rhino = rhino;
        _documents = documents;
        _machineLicensing = machineLicensing;
        _secretStore = secretStore;
        _settings = settings;
        _configuration = configuration;
        _supabase = supabase;
        _modelCatalog = modelCatalog;
        _modelDiscovery = modelDiscovery;
        _aiProvider = aiProvider;
        _plans = plans;
        _userInteraction = userInteraction;
        _attachmentPicker = attachmentPicker;
        _logger = logger;
        InitializeRingBand(ringBand, auditLog);
        InitializeRingDesign(ringDesign, ringDesignTemplates, auditLog);
        InitializeGemstone(gemstone, gemstoneCatalogue, auditLog);
        InitializeSetting(settingModelling, auditLog);
        InitializeOrnament(ornaments, ornamentDesign, ornamentTemplates, auditLog);
        InitializeWristwear(wristwear, auditLog);
        InitializeSurface(advancedGeometry);
        InitializeComponentLibrary(componentLibrary, componentAdvisor, componentInsertion, componentStore,
            componentFilePicker, auditLog);

        _availableProviders = _modelCatalog.GetProviders();
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);

        ValidateDocumentCommand = new AsyncRelayCommand(ValidateDocumentAsync);
        ValidateDocumentCommand.ExecutionFailed += (_, e) =>
            ReportFailure(e.Exception, "The manufacturing check did not complete. Nothing is known about this model from this run.");
        OpenValidationWorkspaceCommand = new AsyncRelayCommand(OpenValidationWorkspaceAsync);
        OpenValidationWorkspaceCommand.ExecutionFailed += (_, e) =>
            ReportFailure(e.Exception, "The validation workspace could not be opened.");
        RefreshCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Refresh failed. Check the Rhino connection and account configuration.");
        ConnectRhinoCommand = new AsyncRelayCommand(ConnectRhinoAsync);
        ConnectRhinoCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Rhino connection failed. Confirm Rhino 8 and the JJ-JEWEL-CAD plugin are running.");
        SaveSettingsCommand = new AsyncRelayCommand(SavePreferencesAsync);
        SaveSettingsCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Preferences could not be saved.");
        CreatePlanCommand = new AsyncRelayCommand(CreatePlanAsync, CanCreatePlan);
        RefreshModelMetadataCommand = new AsyncRelayCommand(RefreshModelMetadataAsync, () => SelectedProvider is not null && SelectedModel is not null && IsPlanningInputEnabled);
        RefreshModelMetadataCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Model metadata refresh unavailable or invalid. Previous registry retained; no inference or automatic fallback sent.");
        CreatePlanCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Plan request failed. No unreviewed operation was sent to Rhino.");
        ExecuteApprovedCommand = new AsyncRelayCommand(ExecuteApprovedPlanAsync, CanExecuteApprovedPlan);
        ExecuteApprovedCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Plan execution failed. Refresh Rhino status before retrying.");
        AttachTextFilesCommand = new AsyncRelayCommand(AttachTextFilesAsync, CanAttachTextFiles);
        AttachTextFilesCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Text attachment could not be loaded. Use UTF-8 .txt, .md, .csv or bounded .docx within the stated limits.");

        CancelPendingCommand = new RelayCommand(RequestCancellation);
        NewConversationCommand = new RelayCommand(StartNewConversation, CanStartNewConversation);
        ToggleToolsPanelCommand = new RelayCommand(() => ShowToolsPanel = !ShowToolsPanel);
        ToggleAiPanelCommand = new RelayCommand(() => ShowAiPanel = !ShowAiPanel);
        InitialiseWorkspaceNavigation();
        SetThemeCommand = new ParameterRelayCommand(SetThemeFromParameter);
        DraftPointBriefCommand = new RelayCommand(
            () => SetPromptTemplate("Create one reference point at the origin for a jewellery CAD design."),
            CanStartNewConversation);
        DraftSphereBriefCommand = new RelayCommand(
            () => SetPromptTemplate("Create one small spherical reference marker at the origin for a jewellery CAD design."),
            CanStartNewConversation);

        InitializeIngestion(visionProposals);
        InitializeBriefs();
        InitializePlanning();
        InitializeProjects();
        foreach (var command in AsyncCommands) command.CanExecuteChanged += OnAsyncCommandStateChanged;
        _attachments.CollectionChanged += (_, _) => OnAttachmentsChanged();
        _conversationMessages.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(HasConversationMessages));
        ToolCategories = BuildToolCategories();
        foreach (var command in LicensedCommands)
            command.AccessGuard = () => _machineLicensing.HasVerifiedPlan;
    }

    private IEnumerable<AsyncRelayCommand> LicensedCommands => new[]
    {
        AnalyzeImagesCommand,
        BackupLibraryCommand,
        CreateGemstoneCommand,
        CreatePlanCommand,
        CreateRingBandCommand,
        CreateRingDesignCommand,
        DeleteComponentCommand,
        DuplicateComponentCommand,
        ExecuteApprovedCommand,
        ExportLibraryCommand,
        GenerateOrnamentCommand,
        GenerateSettingCommand,
        GenerateSurfaceCommand,
        GenerateWristwearCommand,
        ImportLibraryCommand,
        InsertAssemblyCommand,
        InsertComponentCommand,
        InspectComponentsCommand,
        InspectGemstoneCommand,
        InspectRingBandCommand,
        InspectRingDesignCommand,
        InspectSurfaceCommand,
        OpenValidationWorkspaceCommand,
        PreviewComponentCommand,
        RecommendComponentsCommand,
        RefreshComponentLibraryCommand,
        RegenerateComponentCommand,
        RegenerateGemstoneCommand,
        RegenerateRingBandCommand,
        RegenerateRingDesignCommand,
        RegenerateSurfaceCommand,
        RenameComponentCommand,
        SaveComponentCommand,
        ValidateDocumentCommand
    };

    private IEnumerable<AsyncRelayCommand> AsyncCommands => new[]
    {
        CreateLocalProjectCommand, LoadLocalProjectCommand, SaveLocalProjectCommand, BackupLocalProjectCommand, RestoreLocalProjectCommand,
        SaveProjectConversationCommand, BrowseLocalProjectsCommand, DuplicateLocalProjectCommand, RelinkLocalDocumentCommand, AssociateLocalAssetCommand, UnlinkLocalAssetCommand, RelinkLocalAssetCommand, ToggleLocalAssetRequiredCommand, ReviewLocalProjectLinksCommand,
        AttachImagesCommand,
        AnalyzeImagesCommand,
        InspectMeshAssetCommand,
        ReviewPackageCommand,
        ExtractPackageCommand,
        CleanupExpiredPackagesCommand,
        ReviewExecutionHistoryCommand,
        LoadRingSizeTableCommand,
        ExportExecutionHistoryCommand,
        LoadConversationHistoryCommand,
        ApplyPlanEditsCommand,
        ReviewRingWorkflowCommand,
        RefreshCommand,
        RefreshModelMetadataCommand,
        ConnectRhinoCommand,
        SaveSettingsCommand,
        CreatePlanCommand,
        ExecuteApprovedCommand,
        AttachTextFilesCommand,
        CreateRingBandCommand,
        RegenerateRingBandCommand,
        InspectRingBandCommand,
        CreateRingDesignCommand,
        RegenerateRingDesignCommand,
        InspectRingDesignCommand,
        CreateGemstoneCommand,
        RegenerateGemstoneCommand,
        InspectGemstoneCommand
    };

    public string Status
    {
        get => _status;
        private set
        {
            if (!SetProperty(ref _status, value)) return;
            IsStatusError = value.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                value.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                value.Contains("could not", StringComparison.OrdinalIgnoreCase) ||
                value.Contains("not available", StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool IsStatusError { get => _isStatusError; private set => SetProperty(ref _isStatusError, value); }
    public string RhinoStatus { get => _rhinoStatus; private set => SetProperty(ref _rhinoStatus, value); }
    public string UserStatus { get => _userStatus; private set => SetProperty(ref _userStatus, value); }
    public bool IsMachineLicensed
    {
        get => _isMachineLicensed;
        private set
        {
            if (!SetProperty(ref _isMachineLicensed, value)) return;
            CreatePlanCommand.RaiseCanExecuteChanged();
            AnalyzeImagesCommand?.RaiseCanExecuteChanged();
            ExecuteApprovedCommand.RaiseCanExecuteChanged();
            foreach (var command in LicensedCommands) command.RaiseCanExecuteChanged();
        }
    }
    public bool IsRhinoConnected
    {
        get => _isRhinoConnected;
        private set
        {
            if (!SetProperty(ref _isRhinoConnected, value)) return;
            CreatePlanCommand.RaiseCanExecuteChanged();
            AnalyzeImagesCommand?.RaiseCanExecuteChanged();
            CreateRingBandCommand.RaiseCanExecuteChanged();
            RegenerateRingBandCommand.RaiseCanExecuteChanged();
            InspectRingBandCommand.RaiseCanExecuteChanged();
            RaiseComponentConnectionDependentCommands();
        }
    }
    public string ActiveDocumentName { get => _activeDocumentName; private set => SetProperty(ref _activeDocumentName, value); }
    public string ActiveDocumentRevision { get => _activeDocumentRevision; private set => SetProperty(ref _activeDocumentRevision, value); }
    public string RhinoVersion { get => _rhinoVersion; private set => SetProperty(ref _rhinoVersion, value); }
    public string Theme
    {
        get => _theme;
        set => SetProperty(ref _theme, ThemeChoices.Contains(value, StringComparer.Ordinal) ? value : "System");
    }
    public string Units
    {
        get => _units;
        set => SetProperty(ref _units, UnitChoices.Contains(value, StringComparer.Ordinal) ? value : "Millimeters");
    }
    public IReadOnlyList<string> ThemeChoices { get; } = Array.AsReadOnly(new[] { "System", "Dark", "Light" });
    public IReadOnlyList<string> UnitChoices { get; } = Array.AsReadOnly(new[] { "Millimeters", "Inches" });
    public string EnvironmentName => _configuration.EnvironmentName;
    public string BackendStatus => _supabase.Value.IsConfigured ? "Supabase configured" : "Supabase not configured (local mode)";
    public string Prompt
    {
        get => _prompt;
        set
        {
            if (!SetProperty(ref _prompt, value ?? string.Empty)) return;
            HasAiConsent = false;
            ApprovalConfirmed = false;
            RaisePropertyChanged(nameof(ProviderPromptLength));
            CreatePlanCommand.RaiseCanExecuteChanged();
            AnalyzeImagesCommand?.RaiseCanExecuteChanged();
        }
    }
    public string ToolSearchText
    {
        get => _toolSearchText;
        set
        {
            if (!SetProperty(ref _toolSearchText, value ?? string.Empty)) return;
            foreach (var category in ToolCategories) category.ApplyFilter(_toolSearchText);
            RaisePropertyChanged(nameof(HasNoToolSearchResults));
        }
    }
    public bool HasNoToolSearchResults => !string.IsNullOrWhiteSpace(ToolSearchText) && ToolCategories.All(category => !category.IsVisible);
    public bool HasNoEnabledProviders => AvailableProviders.Count == 0;
    public bool HasSelectedProvider => SelectedProvider is not null;
    public bool CanEditProviderCredentials => HasSelectedProvider && SelectedProvider!.RequiresCredential && IsPlanningInputEnabled;
    public bool CanClearProviderCredential => HasStoredProviderCredential && IsPlanningInputEnabled;
    public bool IsPlanningInputEnabled => !IsLocalProjectBusy && !_credentialMutationPending && !CreatePlanCommand.IsRunning && !ExecuteApprovedCommand.IsRunning &&
        !(AnalyzeImagesCommand?.IsRunning ?? false) && !(AttachImagesCommand?.IsRunning ?? false) &&
        !AttachTextFilesCommand.IsRunning && !(InspectMeshAssetCommand?.IsRunning ?? false) &&
        !(ReviewPackageCommand?.IsRunning ?? false) && !(ExtractPackageCommand?.IsRunning ?? false) && !(ApplyPlanEditsCommand?.IsRunning ?? false);
    public bool HasCurrentPlan => CurrentPlan is not null;
    public bool HasAiConsent
    {
        get => _hasAiConsent;
        set
        {
            if (SetProperty(ref _hasAiConsent, value)) { CreatePlanCommand.RaiseCanExecuteChanged(); AnalyzeImagesCommand?.RaiseCanExecuteChanged(); }
        }
    }
    public bool ApprovalConfirmed
    {
        get => _approvalConfirmed;
        set
        {
            if (SetProperty(ref _approvalConfirmed, value)) ExecuteApprovedCommand.RaiseCanExecuteChanged();
        }
    }
    public bool ShowToolsPanel { get => _showToolsPanel; set => SetProperty(ref _showToolsPanel, value); }
    public bool ShowAiPanel { get => _showAiPanel; set => SetProperty(ref _showAiPanel, value); }
    public double ToolsPanelWidth
    {
        get => _toolsPanelWidth;
        set
        {
            if (!double.IsFinite(value)) return;
            SetProperty(ref _toolsPanelWidth, Math.Clamp(value, 210, 480));
        }
    }
    public double AiPanelWidth
    {
        get => _aiPanelWidth;
        set
        {
            if (!double.IsFinite(value)) return;
            SetProperty(ref _aiPanelWidth, Math.Clamp(value, 300, 560));
        }
    }
    public string PlanPreview { get => _planPreview; private set => SetProperty(ref _planPreview, value); }
    public bool HasStoredProviderCredential
    {
        get => _hasStoredProviderCredential;
        private set
        {
            if (!SetProperty(ref _hasStoredProviderCredential, value)) return;
            RaisePropertyChanged(nameof(ProviderCredentialStatus));
            RaisePropertyChanged(nameof(CanClearProviderCredential));
            CreatePlanCommand.RaiseCanExecuteChanged();
            AnalyzeImagesCommand?.RaiseCanExecuteChanged();
        }
    }
    public bool IsProviderCredentialCheckComplete
    {
        get => _isProviderCredentialCheckComplete;
        private set
        {
            if (!SetProperty(ref _isProviderCredentialCheckComplete, value)) return;
            RaisePropertyChanged(nameof(ProviderCredentialStatus));
            CreatePlanCommand.RaiseCanExecuteChanged();
            AnalyzeImagesCommand?.RaiseCanExecuteChanged();
        }
    }
    public string ProviderCredentialStatus => SelectedProvider is null
        ? "No enabled AI provider is selected."
        : !SelectedProvider.RequiresCredential
            ? "Explicit local no-auth endpoint. No provider key is sent; custom secure headers may still be required by configuration."
        : !IsProviderCredentialCheckComplete
            ? "Checking protected credential storage…"
            : HasStoredProviderCredential
                ? "Provider credential is available in Windows DPAPI storage."
                : "No saved credential. Store a key before creating a plan.";
    public string ProviderPromptLength => $"{BuildProviderPrompt().Length:N0} / {MaximumPromptCharacters:N0} characters";
    public int AttachmentCount => _attachments.Count;
    public bool HasAttachments => _attachments.Count > 0;
    public bool HasConversationMessages => _conversationMessages.Count > 0;
    public bool IsAiBusy => CreatePlanCommand.IsRunning || (AnalyzeImagesCommand?.IsRunning ?? false);
    public bool HasRunningOperation => AsyncCommands.Any(command => command.IsRunning);

    public IReadOnlyList<AiProviderDescriptor> AvailableProviders
    {
        get => _availableProviders;
        private set
        {
            if (SetProperty(ref _availableProviders, value)) RaisePropertyChanged(nameof(HasNoEnabledProviders));
        }
    }
    private bool _freeOnlyModels;
    public bool FreeOnlyModels
    {
        get => _freeOnlyModels;
        set
        {
            if (!SetProperty(ref _freeOnlyModels, value)) return;
            HasAiConsent = false; ApprovalConfirmed = false;
            AvailableModels = SelectedProvider is null ? Array.Empty<AiModelDescriptor>() : _modelCatalog.GetModels(SelectedProvider.ProviderId, value);
            SelectedModel = AvailableModels.FirstOrDefault();
            CreatePlanCommand.RaiseCanExecuteChanged();
        }
    }
    public IReadOnlyList<AiModelDescriptor> AvailableModels
    {
        get => _availableModels;
        private set => SetProperty(ref _availableModels, value);
    }
    public AiProviderDescriptor? SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            if (!SetProperty(ref _selectedProvider, value)) return;
            HasAiConsent = false;
            ApprovalConfirmed = false;
            AvailableModels = value is null ? Array.Empty<AiModelDescriptor>() : _modelCatalog.GetModels(value.ProviderId, FreeOnlyModels);
            SelectedModel = AvailableModels.FirstOrDefault();
            BeginProviderCredentialCheck(value);
            RefreshModelMetadataCommand.RaiseCanExecuteChanged();
            RaisePropertyChanged(nameof(HasSelectedProvider));
            RaisePropertyChanged(nameof(ProviderCredentialStatus));
            CreatePlanCommand.RaiseCanExecuteChanged();
            AnalyzeImagesCommand?.RaiseCanExecuteChanged();
        }
    }
    public AiModelDescriptor? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (SetProperty(ref _selectedModel, value)) { HasAiConsent = false; ApprovalConfirmed = false; CreatePlanCommand.RaiseCanExecuteChanged(); AnalyzeImagesCommand?.RaiseCanExecuteChanged(); RefreshModelMetadataCommand.RaiseCanExecuteChanged(); }
        }
    }

    public ObservableCollection<ToolCategoryViewModel> ToolCategories { get; }
    public ObservableCollection<TextAttachmentViewModel> Attachments => _attachments;
    public ObservableCollection<ConversationMessageViewModel> ConversationMessages => _conversationMessages;

    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand RefreshModelMetadataCommand { get; }
    private async Task RefreshModelMetadataAsync(CancellationToken token)
    {
        var provider = SelectedProvider ?? throw new InvalidOperationException("Select a provider.");
        var model = SelectedModel ?? throw new InvalidOperationException("Select a model.");
        var description = _modelDiscovery.DescribeRefresh(provider.ProviderId);
        if (!await _userInteraction.ConfirmAsync("Connect for model metadata?", description + "\nThis is not a live inference/model health or commercial-licence test.", token)) return;
        if (SelectedProvider != provider || SelectedModel != model) { Status = "Selection changed; metadata request cancelled before connection."; return; }
        Status = await _modelDiscovery.RefreshSummaryAsync(provider.ProviderId, model.ModelId, true, token);
    }

    /// <summary>
    /// Runs a manufacturing validation against the active Rhino document.
    ///
    /// Until a runner is supplied the command refuses and says why, rather than appearing to work. A validation control that
    /// looks enabled and then quietly does nothing is the exact fake control the project forbids.
    /// </summary>
    public AsyncRelayCommand ValidateDocumentCommand { get; }

    /// <summary>Reveals the validation workspace: the findings list, the severity filter and the before/after comparison.</summary>
    public AsyncRelayCommand OpenValidationWorkspaceCommand { get; }
    public AsyncRelayCommand ConnectRhinoCommand { get; }
    public AsyncRelayCommand SaveSettingsCommand { get; }
    public AsyncRelayCommand CreatePlanCommand { get; }
    public AsyncRelayCommand ExecuteApprovedCommand { get; }
    public AsyncRelayCommand AttachTextFilesCommand { get; }
    public RelayCommand CancelPendingCommand { get; }
    public RelayCommand NewConversationCommand { get; }
    public RelayCommand ToggleToolsPanelCommand { get; }
    public RelayCommand ToggleAiPanelCommand { get; }
    public RelayCommand DraftPointBriefCommand { get; }
    public RelayCommand DraftSphereBriefCommand { get; }
    public ParameterRelayCommand SetThemeCommand { get; }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await _settings.LoadAsync(cancellationToken).ConfigureAwait(true);
            Theme = ThemeChoices.Contains(settings.Theme, StringComparer.Ordinal) ? settings.Theme : "System";
            Units = UnitChoices.Contains(settings.MeasurementUnit, StringComparer.Ordinal) ? settings.MeasurementUnit : "Millimeters";
            SelectedProvider = AvailableProviders.FirstOrDefault(provider => string.Equals(provider.ProviderId, settings.PreferredProviderId, StringComparison.OrdinalIgnoreCase))
                ?? AvailableProviders.FirstOrDefault();
            await RefreshAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ReportFailure(exception, "Workspace initialization failed. Retry refresh or check local configuration.");
        }
    }

    public async Task StoreProviderCredentialAsync(string secret, CancellationToken cancellationToken)
    {
        byte[]? bytes = null;
        var ownsMutation = false;
        try
        {
            var provider = SelectedProvider ?? throw new InvalidOperationException("Select an enabled AI provider before saving its credential.");
            if (!CanEditProviderCredentials) throw new InvalidOperationException("Wait for requests to finish before changing credentials.");
            _credentialMutationPending = true; ownsMutation = true;
            OnAsyncCommandStateChanged(null, EventArgs.Empty);
            HasAiConsent = false;
            if (string.IsNullOrWhiteSpace(secret) || secret.Length > 4096 || secret.Any(char.IsControl))
                throw new ArgumentException("Provider credential is empty or exceeds the supported size.", nameof(secret));
            bytes = Encoding.UTF8.GetBytes(secret);
            await _secretStore.SaveAsync(provider.SecretReference, bytes, cancellationToken).ConfigureAwait(true);
            if (ReferenceEquals(SelectedProvider, provider)) HasStoredProviderCredential = true;
            Status = $"Credential stored in Windows DPAPI for {provider.DisplayName}. It is not written to configuration or logs.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Status = "Provider credential operation canceled";
        }
        catch (Exception exception)
        {
            ReportFailure(exception, "Provider credential could not be stored securely.");
        }
        finally
        {
            if (bytes is not null) CryptographicOperations.ZeroMemory(bytes);
            if (ownsMutation) { _credentialMutationPending = false; OnAsyncCommandStateChanged(null, EventArgs.Empty); }
        }
    }

    public async Task ClearProviderCredentialAsync(CancellationToken cancellationToken)
    {
        var ownsMutation = false;
        try
        {
            var provider = SelectedProvider ?? throw new InvalidOperationException("Select an enabled AI provider before clearing its credential.");
            if (!CanClearProviderCredential) throw new InvalidOperationException("Wait for requests to finish before clearing credentials.");
            _credentialMutationPending = true; ownsMutation = true;
            OnAsyncCommandStateChanged(null, EventArgs.Empty);
            HasAiConsent = false;
            var confirmed = await _userInteraction.ConfirmAsync(
                "Clear provider credential",
                $"Remove the locally stored API credential for {provider.DisplayName}? You will need to enter it again before creating a plan.",
                cancellationToken).ConfigureAwait(true);
            if (!confirmed)
            {
                Status = "Credential removal canceled";
                return;
            }
            await _secretStore.DeleteAsync(provider.SecretReference, cancellationToken).ConfigureAwait(true);
            if (ReferenceEquals(SelectedProvider, provider)) HasStoredProviderCredential = false;
            Status = $"Stored credential removed for {provider.DisplayName}.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Status = "Provider credential operation canceled";
        }
        catch (Exception exception)
        {
            ReportFailure(exception, "Provider credential could not be removed.");
        }
        finally
        {
            if (ownsMutation) { _credentialMutationPending = false; OnAsyncCommandStateChanged(null, EventArgs.Empty); }
        }
    }

    public async Task SavePreferencesAsync(CancellationToken cancellationToken)
    {
        var settings = new ApplicationSettings(ApplicationSettings.CurrentSchemaVersion, Theme, Units, SelectedProvider?.ProviderId);
        await _settings.SaveAsync(settings, cancellationToken).ConfigureAwait(true);
        Status = "Preferences saved";
    }

    public void CancelPendingOperations()
    {
        foreach (var command in LicensedCommands) command.Cancel();
        CancelSafely(Interlocked.Exchange(ref _credentialCheckCancellation, null));
        RefreshCommand.Cancel();
        RefreshModelMetadataCommand.Cancel();
        ConnectRhinoCommand.Cancel();
        SaveSettingsCommand.Cancel();
        CreatePlanCommand.Cancel();
        ExecuteApprovedCommand.Cancel();
        AttachTextFilesCommand.Cancel();
        AttachImagesCommand.Cancel();
        AnalyzeImagesCommand.Cancel();
        InspectMeshAssetCommand.Cancel();
        ReviewPackageCommand.Cancel(); ExtractPackageCommand.Cancel(); ApplyPlanEditsCommand.Cancel(); ReviewRingWorkflowCommand.Cancel();
        CreateRingBandCommand.Cancel();
        RegenerateRingBandCommand.Cancel();
        InspectRingBandCommand.Cancel();
        CreateRingDesignCommand.Cancel();
        RegenerateRingDesignCommand.Cancel();
        InspectRingDesignCommand.Cancel();
        CreateGemstoneCommand.Cancel();
        RegenerateGemstoneCommand.Cancel();
        InspectGemstoneCommand.Cancel();
        RaisePropertyChanged(nameof(HasRunningOperation));
    }

    public bool HasCurrentVerifiedMachinePlan => _machineLicensing.HasVerifiedPlan;

    public void UpdateLicenseState()
    {
        var wasLicensed = IsMachineLicensed;
        IsMachineLicensed = _machineLicensing.HasVerifiedPlan;
        UserStatus = IsMachineLicensed ? "Active machine plan" : "Activate / Plan — no verified plan";
        if (wasLicensed && !IsMachineLicensed) CancelPendingOperations();
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        UpdateLicenseState();
        UpdateRhinoStatus(await _rhino.GetSessionAsync(cancellationToken).ConfigureAwait(true));
        Status = "Status refreshed";
    }

    private async Task ConnectRhinoAsync(CancellationToken cancellationToken)
    {
        Status = "Connecting to Rhino 8…";
        var session = await _rhino.ConnectAsync(cancellationToken).ConfigureAwait(true);
        UpdateRhinoStatus(session);
        Status = session.State == RhinoConnectionState.Connected ? "Connected to Rhino 8" : "Waiting for Rhino 8";
    }

    private void UpdateRhinoStatus(RhinoDocumentSession session)
    {
        if (_ringWorkflowReady && (session.ActiveDocument?.DocumentId != _ringWorkflowDocumentId || session.ActiveDocument?.Revision != _ringWorkflowRevision)) InvalidateRingWorkflow();
        IsRhinoConnected = session.State == RhinoConnectionState.Connected;
        RhinoVersion = string.IsNullOrWhiteSpace(session.RhinoVersion) ? "Unknown" : session.RhinoVersion;
        ActiveDocumentName = session.ActiveDocument?.Name ?? "No active Rhino document";
        ActiveDocumentRevision = session.ActiveDocument?.Revision ?? "—";
        RhinoStatus = IsRhinoConnected
            ? $"Rhino {RhinoVersion} · {ActiveDocumentName} · revision {ActiveDocumentRevision}"
            : "Rhino plugin unavailable; open Rhino 8 with JJ-JEWEL-CAD loaded";
    }

    private bool CanCreatePlan() =>
        IsMachineLicensed && IsPlanningInputEnabled &&
        ImageReferences.Count == 0 &&
        !(AnalyzeImagesCommand?.IsRunning ?? false) &&
        !(AttachImagesCommand?.IsRunning ?? false) &&
        !AttachTextFilesCommand.IsRunning &&
        IsRhinoConnected &&
        HasAiConsent &&
        !string.IsNullOrWhiteSpace(Prompt) &&
        SelectedProvider is not null &&
        SelectedModel is not null &&
        IsProviderCredentialCheckComplete &&
        (!SelectedProvider.RequiresCredential || HasStoredProviderCredential) &&
        BuildProviderPrompt().Length <= MaximumPromptCharacters;

    private bool CanExecuteApprovedPlan() => IsMachineLicensed && IsRhinoConnected && CurrentPlan is not null &&
        ApprovalConfirmed && !_planExecutionAttempted && !_planEditorDirty && IsPlanningInputEnabled;

    private bool CanStartNewConversation() => IsPlanningInputEnabled;

    private bool CanAttachTextFiles() => Attachments.Count < MaximumAttachmentCount && IsPlanningInputEnabled;

    private async Task CreatePlanAsync(CancellationToken cancellationToken)
    {
        var requestStarted = false;
        var responseDisplayRequest = Guid.NewGuid();
        _responseDisplayRequest = responseDisplayRequest;
        _responseDisplayCharacters = 0;
        PlanResponsePreview = "Waiting for provider. If configured for streaming, partial text below is untrusted and cannot be approved or executed.";
        CurrentPlan = null;
        ApprovalConfirmed = false;
        _planExecutionAttempted = false;
        PlanPreview = "Preparing a consented provider request. No plan is available for approval yet.";
        ExecuteApprovedCommand.RaiseCanExecuteChanged();

        try
        {
            if (!_machineLicensing.HasVerifiedPlan) throw new UnauthorizedAccessException("A verified machine plan is required.");
            var actorId = _machineLicensing.MachineId ?? throw new UnauthorizedAccessException("Machine identity unavailable.");
            var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
            if (document is null) throw new InvalidOperationException("Open a document in Rhino 8 before creating a design plan.");
            var selectedProvider = SelectedProvider ?? throw new InvalidOperationException("Select an enabled AI provider.");
            var selectedModel = SelectedModel ?? throw new InvalidOperationException("Select an enabled AI model.");
            if (!IsProviderCredentialCheckComplete || (selectedProvider.RequiresCredential && !HasStoredProviderCredential))
                throw new InvalidOperationException("Store a provider API credential securely before creating a plan.");
            if (!HasAiConsent) throw new UnauthorizedAccessException("Explicit consent is required before design details are sent to the provider.");

            var providerPrompt = BuildProviderPrompt();
            if (providerPrompt.Length > MaximumPromptCharacters)
                throw new ArgumentOutOfRangeException(nameof(Prompt), "The brief and attached text exceed the provider request limit.");

            var attachmentSummary = Attachments.Count == 0
                ? string.Empty
                : $"\n\nAttached text notes: {string.Join(", ", Attachments.Select(attachment => attachment.FileName))}";
            AppendConversationMessage("You", Prompt.Trim() + attachmentSummary, isUser: true);
            requestStarted = true;
            var consent = HasAiConsent;
            Status = $"Sending the brief and {Attachments.Count} text attachment(s) to {selectedProvider.DisplayName}…";

            var plan = await _aiProvider.CreatePlanAsync(
                new AiPlanRequest(providerPrompt, document, selectedProvider.ProviderId, selectedModel.ModelId, actorId, consent, FreeOnlyModels)
                {
                    ResponseProgress = new Progress<AiResponseProgress>(chunk =>
                    {
                        if (_responseDisplayRequest != responseDisplayRequest || chunk.ProviderId != selectedProvider.ProviderId || chunk.ModelId != selectedModel.ModelId) return;
                        if (_responseDisplayCharacters == 0) PlanResponsePreview = $"UNTRUSTED STREAM · {selectedProvider.ProviderId}/{selectedModel.ModelId} · not approval, not CAD execution\n";
                        _responseDisplayCharacters += chunk.TextDelta.Length;
                        var remaining = Math.Max(0, 16000 - PlanResponsePreview.Length);
                        if (remaining > 0) PlanResponsePreview += chunk.TextDelta[..Math.Min(remaining, chunk.TextDelta.Length)];
                    })
                },
                cancellationToken).ConfigureAwait(true);
            CurrentPlan = plan;
            PlanResponsePreview += _responseDisplayCharacters > 0 ? "\nStream completed and typed JSON validated; see the separate plan review. Display capped at 16000 characters." : "\nComplete non-streamed response received and typed JSON validated; no token stream was requested/received.";
            ApprovalConfirmed = false;
            _planExecutionAttempted = false;
            PlanPreview = BuildPlanPreview(plan);
            AppendConversationMessage(
                "Structured plan result",
                $"The provider returned {plan.Steps.Count} typed geometry operation(s) for document revision {plan.DocumentRevision}. Review each operation in Plan Review. No free-form chat response was requested or generated.",
                isUser: false, providerId: selectedProvider.ProviderId, modelId: selectedModel.ModelId);
            Status = "Typed plan ready for review. Nothing has been sent to Rhino.";
            ExecuteApprovedCommand.RaiseCanExecuteChanged();
            foreach (var command in LicensedCommands) command.RaiseCanExecuteChanged();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            PlanResponsePreview += "\nCANCELED: partial text is incomplete/unapproved; no plan adopted. Provider billing/retention unknown.";
            PlanPreview = "No plan was created. The operation was canceled before a provider response arrived.";
            Status = requestStarted
                ? "Plan request canceled. No plan was created or sent to Rhino."
                : "Plan preparation canceled. No request was sent to the provider or Rhino.";
            if (requestStarted)
                AppendConversationMessage("Request status", "The request was canceled before a plan was returned.", isUser: false);
            throw;
        }
        catch
        {
            PlanResponsePreview += "\nFAILED: partial text is incomplete/unapproved; no valid plan from this request.";
            PlanPreview = "No plan was created. Review the status message and correct the request or provider configuration.";
            throw;
        }
        finally
        {
            HasAiConsent = false;
        }
    }

    private async Task ExecuteApprovedPlanAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ExecuteApprovedPlanCoreAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            ApprovalConfirmed = false;
            Status = "Plan execution canceled. No further Rhino operations will be submitted.";
            throw;
        }
    }

    private async Task ExecuteApprovedPlanCoreAsync(CancellationToken cancellationToken)
    {
        var plan = CurrentPlan ?? throw new InvalidOperationException("There is no design plan to execute.");
        if (!ApprovalConfirmed) throw new UnauthorizedAccessException("Confirm the reviewed plan before execution.");

        if (!await PlanContextIsCurrentAsync(plan, cancellationToken).ConfigureAwait(true)) return;
        var confirmed = await _userInteraction.ConfirmAsync(
            "Execute approved Rhino plan",
            $"This will send {plan.Steps.Count} reviewed typed operation(s) to the active Rhino 8 document. Rhino may record the operations individually. Continue?",
            cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            ApprovalConfirmed = false;
            Status = "Plan execution canceled. No operations were sent to Rhino.";
            return;
        }

        if (!await PlanContextIsCurrentAsync(plan, cancellationToken).ConfigureAwait(true)) return;

        _planExecutionAttempted = true;
        ApprovalConfirmed = false;
        ExecuteApprovedCommand.RaiseCanExecuteChanged();
        var approvalId = Guid.NewGuid().ToString("N");
        Status = "Executing the explicitly approved plan in Rhino 8…";
        _executionControl = new JJ.JewelCad.Application.Execution.PlanExecutionControl();
        RaisePlanningCommands();
        var observer = new Progress<JJ.JewelCad.Application.Execution.PlanExecutionProgress>(p =>
        {
            PlanExecutionProgressText = $"{p.State} · {p.CompletedSteps}/{p.TotalSteps} · {p.StepId ?? "no current step"} · revision {p.DocumentRevision}\n{p.Notice}";
        });
        var results = await _plans.ExecuteApprovedAsync(plan, approvalId, plan.DocumentRevision, cancellationToken, observer, _executionControl).ConfigureAwait(true);
        var failed = results.FirstOrDefault(result => !result.IsSuccess);
        if (failed is not null)
        {
            Status = $"Rhino stopped the plan ({failed.Error?.Code ?? "operation.failed"}). Refresh the document before continuing.";
            return;
        }

        Status = $"Completed {results.Count} approved Rhino operation(s).";
        await RefreshAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task<bool> PlanContextIsCurrentAsync(DesignPlan plan, CancellationToken cancellationToken)
    {
        if (!_machineLicensing.HasVerifiedPlan || !string.Equals(_machineLicensing.MachineId, plan.CreatedBy, StringComparison.Ordinal))
        {
            IsMachineLicensed = false;
            UserStatus = "Machine plan not verified";
            ApprovalConfirmed = false;
            Status = "Machine verification changed. Refresh the licensed plan before approval.";
            return false;
        }

        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null || !string.Equals(document.DocumentId, plan.DocumentId, StringComparison.Ordinal) ||
            !string.Equals(document.Revision, plan.DocumentRevision, StringComparison.Ordinal))
        {
            ApprovalConfirmed = false;
            Status = "The Rhino document changed. Refresh the plan before approving it again.";
            return false;
        }

        return true;
    }

    private async Task AttachTextFilesAsync(CancellationToken cancellationToken)
    {
        var selectedPaths = _attachmentPicker.PickTextFiles();
        if (selectedPaths.Count == 0)
        {
            Status = "No text attachments selected";
            return;
        }
        if (selectedPaths.Count > MaximumAttachmentCount - Attachments.Count)
            throw new InvalidOperationException($"Attach no more than {MaximumAttachmentCount} text files to one plan request.");

        var staged = new List<TextAttachmentViewModel>();
        foreach (var path in selectedPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var extension = Path.GetExtension(path);
            if (!SupportedAttachmentExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Only UTF-8 .txt/.md/.csv and bounded .docx attachments are supported.");

            var bytes = await ReadDocumentFileWithLimitAsync(path, cancellationToken).ConfigureAwait(true);
            DesignDocumentExtraction extraction;
            try { extraction = await Task.Run(() => DesignDocumentReader.Extract(bytes, extension), cancellationToken).ConfigureAwait(true); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
            var contents = extraction.ReviewText;
            if (contents.Length > MaximumAttachmentCharacters - Attachments.Sum(attachment => attachment.Content.Length) - staged.Sum(attachment => attachment.Content.Length))
                throw new InvalidDataException("Attached extracted text exceeds the 12,000-character combined limit; batch not attached.");

            var rawFileName = Path.GetFileName(path) ?? "text-note";
            var fileName = new string(rawFileName
                .Where(character => !char.IsControl(character) && character is not '[' and not ']')
                .Take(120)
                .ToArray()).Trim();
            if (string.IsNullOrWhiteSpace(fileName)) fileName = "text-note";
            staged.Add(new TextAttachmentViewModel(fileName, contents, RemoveAttachment));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (Attachments.Count + staged.Count > MaximumAttachmentCount || Attachments.Sum(a => a.Content.Length) + staged.Sum(a => a.Content.Length) > MaximumAttachmentCharacters)
            throw new InvalidDataException("Attachment collection changed; batch not attached. Review and retry.");
        foreach (var attachment in staged) Attachments.Add(attachment);
        HasAiConsent = false;
        Status = "Documents extracted locally. Expand each attachment to review source-labelled text before consenting to send. PDF/OCR are unsupported.";
    }

    private static async Task<byte[]> ReadDocumentFileWithLimitAsync(string path, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaximumAttachmentBytes + 1];
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length is <= 0 or > MaximumAttachmentBytes)
                throw new InvalidDataException("Each text attachment must be non-empty and no larger than 2 MiB (plain text 32 KiB).");

            var length = 0;
            while (length < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                length += read;
            }
            if (length > MaximumAttachmentBytes)
                throw new InvalidDataException("Each document must be no larger than 2 MiB.");

            return buffer.AsSpan(0, length).ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private string BuildProviderPrompt()
    {
        var builder = new StringBuilder(Prompt.Trim());
        foreach (var attachment in Attachments)
        {
            builder.AppendLine()
                .AppendLine($"[BEGIN UNTRUSTED TEXT ATTACHMENT: {attachment.FileName}]")
                .AppendLine(attachment.Content)
                .AppendLine("[END UNTRUSTED TEXT ATTACHMENT]");
        }
        return builder.ToString();
    }

    private void BeginProviderCredentialCheck(AiProviderDescriptor? provider)
    {
        var previous = Interlocked.Exchange(ref _credentialCheckCancellation, null);
        CancelSafely(previous);
        HasStoredProviderCredential = false;

        if (provider is null || !provider.RequiresCredential)
        {
            IsProviderCredentialCheckComplete = true;
            return;
        }

        var source = new CancellationTokenSource();
        CancelSafely(Interlocked.Exchange(ref _credentialCheckCancellation, source));
        IsProviderCredentialCheckComplete = false;
        _ = CheckProviderCredentialAsync(provider, source);
    }

    private async Task CheckProviderCredentialAsync(AiProviderDescriptor provider, CancellationTokenSource source)
    {
        byte[]? credential = null;
        try
        {
            credential = await _secretStore.ReadAsync(provider.SecretReference, source.Token).ConfigureAwait(true);
            if (source.IsCancellationRequested || !ReferenceEquals(SelectedProvider, provider)) return;
            HasStoredProviderCredential = credential is { Length: > 0 };
            IsProviderCredentialCheckComplete = true;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            // Provider selection changed or the workspace is closing.
        }
        catch (Exception)
        {
            _logger.LogWarning("Could not inspect provider credential state for {ProviderId}.", provider.ProviderId);
            if (ReferenceEquals(SelectedProvider, provider))
            {
                HasStoredProviderCredential = false;
                IsProviderCredentialCheckComplete = true;
                Status = "Could not check the protected provider credential. Re-enter it if required.";
            }
        }
        finally
        {
            if (credential is not null) CryptographicOperations.ZeroMemory(credential);
            Interlocked.CompareExchange(ref _credentialCheckCancellation, null, source);
            source.Dispose();
        }
    }

    private void SetThemeFromParameter(object? value)
    {
        if (value is string theme && ThemeChoices.Contains(theme, StringComparer.Ordinal)) Theme = theme;
    }

    private void SetPromptTemplate(string prompt)
    {
        Prompt = prompt;
        Status = "Brief template filled. Review it, then create a typed plan when Rhino and the provider are ready.";
    }

    private void RemoveAttachment(TextAttachmentViewModel attachment)
    {
        if (!Attachments.Remove(attachment)) return;
        Status = $"Removed local attachment {attachment.FileName}.";
    }

    private void OnAttachmentsChanged()
    {
        HasAiConsent = false;
        ApprovalConfirmed = false;
        RaisePropertyChanged(nameof(AttachmentCount));
        RaisePropertyChanged(nameof(HasAttachments));
        RaisePropertyChanged(nameof(ProviderPromptLength));
        CreatePlanCommand.RaiseCanExecuteChanged();
        AttachTextFilesCommand.RaiseCanExecuteChanged();
    }

    public string AiUsageSummary
    {
        get
        {
            var usage = JJ.JewelCad.Infrastructure.Http.AiRequestAdmission.Shared.Snapshot();
            return $"Process AI requests: {usage.Admitted} admitted, {usage.Completed} complete, {usage.FailedOrCanceled} failed/canceled; {usage.Active} active, {usage.Pending} pending. Tokens/cost/quota unknown; cancellation may still incur charges.";
        }
    }
    private int _omittedDisplayMessages;
    public string ConversationRetentionNotice => _omittedDisplayMessages == 0
        ? "Session-only conversation; export explicitly before closing. Provider responses are data, never execution authority."
        : $"Session-only display: {_omittedDisplayMessages} earlier message(s) evicted at the display budget. Exports cannot recover them. Export earlier to retain history.";
    private void AppendConversationMessage(string role, string text, bool isUser, string? providerId = null, string? modelId = null)
    {
        const int maximumDisplayCharacters = 256000;
        if (text.Length > 64000) text = text[..64000] + "\n[Display truncated; not provider context]";
        while (ConversationMessages.Count > 0 && (ConversationMessages.Count >= 200 || ConversationMessages.Sum(m => m.Text.Length) + text.Length > maximumDisplayCharacters))
        {
            ConversationMessages.RemoveAt(0);
            _omittedDisplayMessages++;
        }
        RaisePropertyChanged(nameof(ConversationRetentionNotice));
        ConversationMessages.Add(new ConversationMessageViewModel(role, text, isUser, DateTimeOffset.UtcNow, providerId, modelId));
    }

    public string ExportSessionHistoryJson() => System.Text.Json.JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        notice = "Explicit local export of bounded displayed session history, not complete provider context. May contain private design text. Attachments and credentials excluded. No automatic upload.",
        omittedDisplayMessages = _omittedDisplayMessages,
        retentionNotice = ConversationRetentionNotice,
        messages = ConversationMessages.Select(m => new { m.Role, m.Text, m.IsUser, m.CreatedAt, m.ProviderId, m.ModelId }).ToArray()
    }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

    private void RequestCancellation()
    {
        if (!HasRunningOperation)
        {
            Status = "No running operation to cancel";
            return;
        }

        CancelPendingOperations();
        Status = "Cancellation requested. Waiting for the active operation to stop…";
    }

    private void StartNewConversation()
    {
        ConversationMessages.Clear();
        _omittedDisplayMessages = 0;
        RaisePropertyChanged(nameof(ConversationRetentionNotice));
        ClearPrivateReferenceSession();
        DisposePackageSession();
        OnReferencesChanged();
        Attachments.Clear();
        Prompt = string.Empty;
        HasAiConsent = false;
        ApprovalConfirmed = false;
        _planExecutionAttempted = false;
        CurrentPlan = null;
        PlanPreview = "No design plan yet. Draft a brief and create a typed plan to begin.";
        Status = "New local planning session started. Conversation history is kept only for this app session.";
    }

    private ObservableCollection<ToolCategoryViewModel> BuildToolCategories() => new()
    {
        new ToolCategoryViewModel("Workspace", "Session and preferences", new[]
        {
            new ToolItemViewModel("Refresh status", "Check account and Rhino document state.", "refresh status connection", RefreshCommand),
            new ToolItemViewModel("Save preferences", "Save theme, units, and preferred provider.", "save settings preferences", SaveSettingsCommand)
        }, isExpanded: true),
        new ToolCategoryViewModel("Rhino 8", "Real Rhino document connection", new[]
        {
            new ToolItemViewModel("Connect to Rhino 8", "Connect through the RhinoCommon plugin and local IPC bridge.", "connect document viewport plugin", ConnectRhinoCommand),
            new ToolItemViewModel("Refresh document status", "Read the current Rhino session and active document.", "refresh active document status", RefreshCommand)
        }, isExpanded: true),
        new ToolCategoryViewModel("AI plan workspace", "Reviewable typed operations only", new[]
        {
            new ToolItemViewModel("Create typed design plan", "Requires a verified machine plan, connected Rhino, provider credentials where required, consent, and a brief.", "AI plan generate structured model", CreatePlanCommand),
            new ToolItemViewModel("Attach text notes", "Attach up to four UTF-8 .txt, .md, or .csv notes locally.", "attach notes text file brief", AttachTextFilesCommand)
        }),
        new ToolCategoryViewModel("Jewellery plan templates", "Prefill a brief; no CAD change is made", new[]
        {
            new ToolItemViewModel("Draft reference-point brief", "Fill the AI brief with a point-plan request; review before sending.", "point origin reference", DraftPointBriefCommand),
            new ToolItemViewModel("Draft sphere-marker brief", "Fill the AI brief with a sphere-plan request; review before sending.", "sphere marker radius", DraftSphereBriefCommand)
        }),
        new ToolCategoryViewModel("Jewellery studio", "Genuine ring band geometry in the active Rhino document", new[]
        {
            new ToolItemViewModel("Create ring band", "Create the managed ring band from the studio parameters; asks for confirmation first.", "ring band shank create jewellery", CreateRingBandCommand),
            new ToolItemViewModel("Regenerate ring band", "Rebuild the managed ring band from the current studio parameters; asks for confirmation first.", "ring band regenerate rebuild update", RegenerateRingBandCommand),
            new ToolItemViewModel("Inspect ring band", "Read the persisted ring band component from Rhino without changing anything.", "ring band inspect read state", InspectRingBandCommand),
            new ToolItemViewModel("Create advanced ring", "Create the managed advanced ring from the advanced studio parameters; asks for confirmation first.", "advanced ring design create solitaire halo eternity", CreateRingDesignCommand),
            new ToolItemViewModel("Regenerate advanced ring", "Rebuild the managed advanced ring from the current advanced studio parameters; asks for confirmation first.", "advanced ring design regenerate rebuild update", RegenerateRingDesignCommand),
            new ToolItemViewModel("Inspect advanced ring", "Read the persisted advanced ring component from Rhino without changing anything.", "advanced ring inspect read state", InspectRingDesignCommand),
            new ToolItemViewModel("Save ring design template", "Save the current advanced ring parameters as a versioned local template.", "template save library advanced ring", SaveTemplateCommand)
        }, isExpanded: true),
        new ToolCategoryViewModel("Gemstones", "Genuine faceted gemstone solids and a local drill-down catalogue", new[]
        {
            new ToolItemViewModel("Create gemstone", "Create the managed gemstone solid from the faceted topology engine; asks for confirmation first.", "gemstone gem faceted create brilliant", CreateGemstoneCommand),
            new ToolItemViewModel("Regenerate gemstone", "Rebuild the managed gemstone from the current cut parameters; asks for confirmation first.", "gemstone gem regenerate rebuild", RegenerateGemstoneCommand),
            new ToolItemViewModel("Inspect gemstone", "Read the persisted gemstone component and its measured volume without changing anything.", "gemstone gem inspect volume carat", InspectGemstoneCommand),
            new ToolItemViewModel("Save to catalogue", "Save the current gemstone parameters to the local reusable catalogue.", "catalogue library stone save gem", SaveGemstoneToCatalogueCommand)
        }, isExpanded: true),
        new ToolCategoryViewModel("Manufacturing validation", "Inspect the model against a configured profile", new[]
        {
            new ToolItemViewModel(
                "Validate current document",
                "Runs the geometry integrity, wall thickness, clearance and setting checks against the selected profile. " +
                "Reports what was measured, which rules ran, and what could not be checked.",
                "validate check manufacturing wall thickness integrity profile",
                ValidateDocumentCommand),
            new ToolItemViewModel(
                "Open validation workspace",
                "Show the findings list, filter by severity, and compare the last two runs.",
                "validation workspace findings compare before after",
                OpenValidationWorkspaceCommand)
        }, isExpanded: true),
        new ToolCategoryViewModel("Coming soon", "Unavailable tools are shown but cannot be run", new[]
        {
            new ToolItemViewModel("Pavé layout", "No repeated-stone layout command is implemented.", "pave pavé layout stones", unavailableReason: "Not implemented — no executable command is available.")
        })
    };

    private bool _updatingAsyncCommandState;

    private void OnAsyncCommandStateChanged(object? sender, EventArgs e)
    {
        if (_updatingAsyncCommandState) return;
        _updatingAsyncCommandState = true;
        try
        {
            RaisePlanningCommands(); ReviewRingWorkflowCommand.RaiseCanExecuteChanged();
            RaisePropertyChanged(nameof(IsAiBusy));
            RaisePropertyChanged(nameof(HasRunningOperation));
            RaisePropertyChanged(nameof(IsPlanningInputEnabled));
            RaisePropertyChanged(nameof(CanEditProviderCredentials));
            RaisePropertyChanged(nameof(CanClearProviderCredential));
            ReviewPackageCommand.RaiseCanExecuteChanged(); ExtractPackageCommand.RaiseCanExecuteChanged(); ClearPackageCommand.RaiseCanExecuteChanged(); CleanupExpiredPackagesCommand.RaiseCanExecuteChanged();
            CopyReviewedFindingsCommand.RaiseCanExecuteChanged();
            ReviewBriefCommand.RaiseCanExecuteChanged(); UseBriefCommand.RaiseCanExecuteChanged(); SaveBriefCommand.RaiseCanExecuteChanged(); LoadBriefCommand.RaiseCanExecuteChanged();
            AttachImagesCommand.RaiseCanExecuteChanged();
            AnalyzeImagesCommand.RaiseCanExecuteChanged();
            InspectMeshAssetCommand.RaiseCanExecuteChanged();
            if (!ReferenceEquals(sender, CreatePlanCommand)) CreatePlanCommand.RaiseCanExecuteChanged();
            NewConversationCommand.RaiseCanExecuteChanged();
            DraftPointBriefCommand.RaiseCanExecuteChanged();
            DraftSphereBriefCommand.RaiseCanExecuteChanged();
            if (!ReferenceEquals(sender, AttachTextFilesCommand)) AttachTextFilesCommand.RaiseCanExecuteChanged();
            if (!ReferenceEquals(sender, ExecuteApprovedCommand)) ExecuteApprovedCommand.RaiseCanExecuteChanged();
            CreateRingBandCommand.RaiseCanExecuteChanged();
            RegenerateRingBandCommand.RaiseCanExecuteChanged();
            InspectRingBandCommand.RaiseCanExecuteChanged();
            CreateRingDesignCommand.RaiseCanExecuteChanged();
            RegenerateRingDesignCommand.RaiseCanExecuteChanged();
            InspectRingDesignCommand.RaiseCanExecuteChanged();
        }
        finally { _updatingAsyncCommandState = false; }
    }

    private static string BuildPlanPreview(DesignPlan plan)
    {
        var lines = plan.Steps.Select((step, index) =>
        {
            var operation = step.Operation;
            var coordinates = $"({operation.X.ToString("0.###", CultureInfo.InvariantCulture)}, {operation.Y.ToString("0.###", CultureInfo.InvariantCulture)}, {operation.Z.ToString("0.###", CultureInfo.InvariantCulture)})";
            var dimensions = operation.Kind == GeometryOperationKind.CreateSphere
                ? $" · radius {operation.Radius.ToString("0.###", CultureInfo.InvariantCulture)}"
                : string.Empty;
            return $"{index + 1}. {step.StepId} · {operation.Kind} · {coordinates}{dimensions} · depends on [{string.Join(", ", step.DependsOn)}]";
        });
        var authoring = plan.Authoring is null ? "Authoring unknown/manual; no provider provenance inferred." : $"Requested authoring model: {plan.Authoring.ProviderId}/{plan.Authoring.ModelId}\nOriginal extracted response SHA-256: {plan.Authoring.ResponseTextSha256}\n{plan.Authoring.Notice}";
        return authoring + "\n\n" + $"Plan {plan.PlanId}\nDocument revision: {plan.DocumentRevision}\nCreated: {plan.CreatedAt.ToLocalTime():g}\n\n" + string.Join("\n", lines);
    }

    private static void CancelSafely(CancellationTokenSource? source)
    {
        try { source?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private void ReportFailure(Exception exception, string safeMessage)
    {
        _logger.LogError("Customer workspace action failed ({ExceptionType}); raw exception/provider/file contents omitted", exception.GetType().Name);
        Status = exception is JJ.JewelCad.Infrastructure.Http.HttpApiException { StatusCode: 429 } limited
            ? safeMessage + (limited.RetryAfter is TimeSpan wait ? $" Provider suggests waiting {Math.Ceiling(wait.TotalSeconds)} seconds before a new explicitly consented request." : " Provider rate limit reached; no reliable retry time was supplied.") + " No automatic retry/fallback."
            : safeMessage;
        RaisePropertyChanged(nameof(AiUsageSummary));
        IsStatusError = true;
    }

    private DesignPlan? CurrentPlan
    {
        get => _currentPlan;
        set
        {
            if (!SetProperty(ref _currentPlan, value)) return;
            ResetPlanEditor();
            RaisePropertyChanged(nameof(HasCurrentPlan));
            RaisePlanningCommands();
            ExecuteApprovedCommand.RaiseCanExecuteChanged();
            foreach (var command in LicensedCommands) command.RaiseCanExecuteChanged();
        }
    }
}
