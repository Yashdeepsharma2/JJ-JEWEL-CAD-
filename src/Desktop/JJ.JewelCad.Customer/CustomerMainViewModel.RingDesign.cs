using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// Advanced ring design studio: typed, explicitly approved advanced-ring operations against the live
/// Rhino 8 document. Nothing here draws geometry; results are reported from genuine Rhino operations only.
/// The template library persists parameterized designs locally; it never stores artwork or imagery.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private const int MaximumRingDesignDisplayNameCharacters = 160;
    private const int MaximumRingDimensionCharacters = 32;
    private const int MaximumTemplateNameCharacters = 120;
    private const int MaximumTemplateCategoryCharacters = 80;

    private IRingDesignModellingService _ringDesign = null!;
    private RingDesignTemplateLibrary _templateLibrary = null!;
    private IAuditLog _ringDesignAuditLog = null!;
    private string _ringDesignDesignId = Guid.NewGuid().ToString("D");
    private string _ringDesignComponentId = Guid.NewGuid().ToString("D");
    private string _ringDesignDisplayName = "Advanced ring";
    private string _ringDesignInnerDiameterMm = "17.0";
    private string _ringDesignMaterial = "18K yellow gold";
    private string _shankWidthMm = "3.6";
    private string _shankThicknessMm = "1.8";
    private string _shankTaperRatio = "0.25";
    private string _shankSplitDistanceMm = "0.9";
    private string _shankTwistDegrees = "15";
    private string _shankCurvatureRatio = "0.35";
    private string _shoulderWidthMm = "6.0";
    private string _shoulderHeightMm = "1.6";
    private string _shoulderThicknessMm = "1.4";
    private string _shoulderHeadHeightMm = "2.0";
    private string _shoulderHeadPosition = "0";
    private string _headHeightAboveShankMm = "1.2";
    private string _bezelWallThicknessMm = "0.25";
    private string _centerStoneDiameterMm = "6.5";
    private string _centerStoneHeightMm = "3.9";
    private string _sideStoneDiameterMm = "2.5";
    private string _sideStoneHeightMm = "1.5";
    private string _haloStoneDiameterMm = "1.8";
    private string _haloStoneHeightMm = "1.1";
    private string _haloCountText = "12";
    private string _stoneSpacingMm = "0.6";
    private string _stoneArcDegrees = "120";
    private string _stoneRowCount = "3";
    private string _templateName = string.Empty;
    private string _templateCategory = string.Empty;
    private string _templateSearch = string.Empty;
    private RingStyleKind _selectedStyle = RingStyleKind.Solitaire;
    private RingShankKind _selectedShankKind = RingShankKind.Straight;
    private RingShoulderKind _selectedShoulderKind = RingShoulderKind.Plain;
    private RingHeadKind _selectedHeadKind = RingHeadKind.Raised;
    private RingSide _selectedSide = RingSide.Both;
    private StoneArrangementKind _selectedArrangement = StoneArrangementKind.SingleCenter;
    private StoneCutKind _selectedCenterCut = StoneCutKind.Round;
    private StoneCutKind _selectedSideCut = StoneCutKind.Round;
    private StoneCutKind _selectedHaloCut = StoneCutKind.Round;
    private int _selectedProngCount = 4;
    private RingDesignTemplate? _selectedTemplate;
    private string _ringDesignReadout = string.Empty;
    private string _ringDesignPreflightMessage = string.Empty;
    private string _ringDesignLastResult = "No advanced ring operation has run in this session.";
    private string _templateLibraryStatus = "The local ring design template library is ready.";
    private bool _ringDesignParametersValid;
    private bool _ringDesignIdsValid;
    private bool _suppressArrangementSync;

    public IReadOnlyList<RingStyleKind> RingStyleOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(RingStyleKind)).Cast<RingStyleKind>().ToArray());

    public IReadOnlyList<RingShankKind> RingShankOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(RingShankKind)).Cast<RingShankKind>()
            .Where(kind => kind != RingShankKind.CustomProfile).ToArray());

    public IReadOnlyList<RingShoulderKind> RingShoulderOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(RingShoulderKind)).Cast<RingShoulderKind>().ToArray());

    public IReadOnlyList<RingHeadKind> RingHeadOptions { get; } = Array.AsReadOnly(new[]
    {
        RingHeadKind.None,
        RingHeadKind.Raised,
        RingHeadKind.Cathedral,
        RingHeadKind.Bezel,
        RingHeadKind.ProngBasket
    });

    public IReadOnlyList<RingSide> RingSideOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(RingSide)).Cast<RingSide>().ToArray());

    public IReadOnlyList<StoneArrangementKind> StoneArrangementOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(StoneArrangementKind)).Cast<StoneArrangementKind>().ToArray());

    public IReadOnlyList<StoneCutKind> StoneCutOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(StoneCutKind)).Cast<StoneCutKind>().ToArray());

    public IReadOnlyList<int> ProngCountOptions { get; } = Array.AsReadOnly(new[] { 4, 6, 8 });

    public ObservableCollection<RingDesignTemplate> Templates { get; } = new();

    public string RingDesignDesignId
    {
        get => _ringDesignDesignId;
        set { if (!SetProperty(ref _ringDesignDesignId, value ?? string.Empty)) return; RefreshRingDesignComputation(); }
    }

    public string RingDesignComponentId
    {
        get => _ringDesignComponentId;
        set { if (!SetProperty(ref _ringDesignComponentId, value ?? string.Empty)) return; RefreshRingDesignComputation(); }
    }

    public string RingDesignDisplayName
    {
        get => _ringDesignDisplayName;
        set { if (!SetProperty(ref _ringDesignDisplayName, value ?? string.Empty)) return; RefreshRingDesignComputation(); }
    }

    public string RingDesignMaterial
    {
        get => _ringDesignMaterial;
        set { if (!SetProperty(ref _ringDesignMaterial, Truncate(value, MaximumRingDesignDisplayNameCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string RingDesignInnerDiameterMm
    {
        get => _ringDesignInnerDiameterMm;
        set { if (!SetProperty(ref _ringDesignInnerDiameterMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShankWidthMm
    {
        get => _shankWidthMm;
        set { if (!SetProperty(ref _shankWidthMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShankThicknessMm
    {
        get => _shankThicknessMm;
        set { if (!SetProperty(ref _shankThicknessMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShankTaperRatio
    {
        get => _shankTaperRatio;
        set { if (!SetProperty(ref _shankTaperRatio, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShankSplitDistanceMm
    {
        get => _shankSplitDistanceMm;
        set { if (!SetProperty(ref _shankSplitDistanceMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShankTwistDegrees
    {
        get => _shankTwistDegrees;
        set { if (!SetProperty(ref _shankTwistDegrees, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShankCurvatureRatio
    {
        get => _shankCurvatureRatio;
        set { if (!SetProperty(ref _shankCurvatureRatio, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShoulderWidthMm
    {
        get => _shoulderWidthMm;
        set { if (!SetProperty(ref _shoulderWidthMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShoulderHeightMm
    {
        get => _shoulderHeightMm;
        set { if (!SetProperty(ref _shoulderHeightMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShoulderThicknessMm
    {
        get => _shoulderThicknessMm;
        set { if (!SetProperty(ref _shoulderThicknessMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShoulderHeadHeightMm
    {
        get => _shoulderHeadHeightMm;
        set { if (!SetProperty(ref _shoulderHeadHeightMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string ShoulderHeadPosition
    {
        get => _shoulderHeadPosition;
        set { if (!SetProperty(ref _shoulderHeadPosition, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string HeadHeightAboveShankMm
    {
        get => _headHeightAboveShankMm;
        set { if (!SetProperty(ref _headHeightAboveShankMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string BezelWallThicknessMm
    {
        get => _bezelWallThicknessMm;
        set { if (!SetProperty(ref _bezelWallThicknessMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string CenterStoneDiameterMm
    {
        get => _centerStoneDiameterMm;
        set { if (!SetProperty(ref _centerStoneDiameterMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string CenterStoneHeightMm
    {
        get => _centerStoneHeightMm;
        set { if (!SetProperty(ref _centerStoneHeightMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string SideStoneDiameterMm
    {
        get => _sideStoneDiameterMm;
        set { if (!SetProperty(ref _sideStoneDiameterMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string SideStoneHeightMm
    {
        get => _sideStoneHeightMm;
        set { if (!SetProperty(ref _sideStoneHeightMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string HaloStoneDiameterMm
    {
        get => _haloStoneDiameterMm;
        set { if (!SetProperty(ref _haloStoneDiameterMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string HaloStoneHeightMm
    {
        get => _haloStoneHeightMm;
        set { if (!SetProperty(ref _haloStoneHeightMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string HaloCountText
    {
        get => _haloCountText;
        set { if (!SetProperty(ref _haloCountText, Truncate(value, 8))) return; RefreshRingDesignComputation(); }
    }

    public string StoneSpacingMm
    {
        get => _stoneSpacingMm;
        set { if (!SetProperty(ref _stoneSpacingMm, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string StoneArcDegrees
    {
        get => _stoneArcDegrees;
        set { if (!SetProperty(ref _stoneArcDegrees, Truncate(value, MaximumRingDimensionCharacters))) return; RefreshRingDesignComputation(); }
    }

    public string StoneRowCount
    {
        get => _stoneRowCount;
        set { if (!SetProperty(ref _stoneRowCount, Truncate(value, 8))) return; RefreshRingDesignComputation(); }
    }

    public RingStyleKind SelectedRingStyle
    {
        get => _selectedStyle;
        set
        {
            if (!SetProperty(ref _selectedStyle, value)) return;
            if (!_suppressArrangementSync)
            {
                var required = RingDesignParameters.RequiredArrangementFor(value);
                if (_selectedArrangement != required)
                {
                    _suppressArrangementSync = true;
                    try { SelectedStoneArrangement = required; }
                    finally { _suppressArrangementSync = false; }
                }
            }
            SyncHeadWithArrangement();
            RefreshRingDesignComputation();
        }
    }

    public RingShankKind SelectedShankKind
    {
        get => _selectedShankKind;
        set { if (!SetProperty(ref _selectedShankKind, value)) return; RefreshRingDesignComputation(); }
    }

    public RingShoulderKind SelectedShoulderKind
    {
        get => _selectedShoulderKind;
        set { if (!SetProperty(ref _selectedShoulderKind, value)) return; RefreshRingDesignComputation(); }
    }

    public RingSide SelectedRingSide
    {
        get => _selectedSide;
        set { if (!SetProperty(ref _selectedSide, value)) return; RefreshRingDesignComputation(); }
    }

    public RingHeadKind SelectedHeadKind
    {
        get => _selectedHeadKind;
        set { if (!SetProperty(ref _selectedHeadKind, value)) return; RefreshRingDesignComputation(); }
    }

    private void SyncHeadWithArrangement()
    {
        var needsCentre = SelectedStoneArrangement is StoneArrangementKind.SingleCenter or StoneArrangementKind.ThreeStone
            or StoneArrangementKind.FiveStone or StoneArrangementKind.SevenStone
            or StoneArrangementKind.CircularHalo or StoneArrangementKind.DoubleHalo;
        if (!needsCentre && _selectedHeadKind != RingHeadKind.None)
        {
            _suppressArrangementSync = true;
            try { SetProperty(ref _selectedHeadKind, RingHeadKind.None, nameof(SelectedHeadKind)); }
            finally { _suppressArrangementSync = false; }
        }
        else if (needsCentre && _selectedHeadKind == RingHeadKind.None)
        {
            _suppressArrangementSync = true;
            try { SetProperty(ref _selectedHeadKind, RingHeadKind.Raised, nameof(SelectedHeadKind)); }
            finally { _suppressArrangementSync = false; }
        }
    }

    public int SelectedProngCount
    {
        get => _selectedProngCount;
        set { if (!SetProperty(ref _selectedProngCount, value)) return; RefreshRingDesignComputation(); }
    }

    public StoneArrangementKind SelectedStoneArrangement
    {
        get => _selectedArrangement;
        set
        {
            if (!SetProperty(ref _selectedArrangement, value)) return;
            if (!_suppressArrangementSync) SyncHeadWithArrangement();
            RefreshRingDesignComputation();
        }
    }

    public StoneCutKind SelectedCenterCut
    {
        get => _selectedCenterCut;
        set { if (!SetProperty(ref _selectedCenterCut, value)) return; RefreshRingDesignComputation(); }
    }

    public StoneCutKind SelectedSideCut
    {
        get => _selectedSideCut;
        set { if (!SetProperty(ref _selectedSideCut, value)) return; RefreshRingDesignComputation(); }
    }

    public StoneCutKind SelectedHaloCut
    {
        get => _selectedHaloCut;
        set { if (!SetProperty(ref _selectedHaloCut, value)) return; RefreshRingDesignComputation(); }
    }

    public bool IsTaperedShank => SelectedShankKind is RingShankKind.Tapered or RingShankKind.ReverseTapered;
    public bool IsSplitShank => SelectedShankKind is RingShankKind.Split or RingShankKind.Double;
    public bool IsTwistedShank => SelectedShankKind is RingShankKind.Twisted;
    public bool IsCurvedShank => SelectedShankKind is RingShankKind.Cathedral or RingShankKind.Bypass;
    public bool RequiresCentreStone => SelectedStoneArrangement is StoneArrangementKind.SingleCenter or StoneArrangementKind.ThreeStone
        or StoneArrangementKind.FiveStone or StoneArrangementKind.SevenStone or StoneArrangementKind.CircularHalo or StoneArrangementKind.DoubleHalo;
    public bool RequiresSideStones => SelectedStoneArrangement is StoneArrangementKind.ThreeStone or StoneArrangementKind.FiveStone
        or StoneArrangementKind.SevenStone or StoneArrangementKind.StraightRow or StoneArrangementKind.CurvedRow
        or StoneArrangementKind.HalfEternity or StoneArrangementKind.FullEternity;
    public bool RequiresHaloStones => SelectedStoneArrangement is StoneArrangementKind.CircularHalo or StoneArrangementKind.DoubleHalo;
    public bool RequiresRowCount => SelectedStoneArrangement is StoneArrangementKind.StraightRow or StoneArrangementKind.CurvedRow;
    public bool RequiresArcDegrees => RequiresRowCount || SelectedStoneArrangement == StoneArrangementKind.HalfEternity;
    public bool HeadUsesProngs => SelectedHeadKind is RingHeadKind.Raised or RingHeadKind.Cathedral or RingHeadKind.ProngBasket;
    public bool HeadUsesBezelWall => SelectedHeadKind == RingHeadKind.Bezel;
    public bool HasCentreStoneButtons => RequiresCentreStone;

    public string RingDesignReadout
    {
        get => _ringDesignReadout;
        private set => SetProperty(ref _ringDesignReadout, value);
    }

    public string RingDesignPreflightMessage
    {
        get => _ringDesignPreflightMessage;
        private set => SetProperty(ref _ringDesignPreflightMessage, value);
    }

    public bool HasRingDesignPreflightMessage => !string.IsNullOrWhiteSpace(RingDesignPreflightMessage);

    public string RingDesignLastResult
    {
        get => _ringDesignLastResult;
        private set => SetProperty(ref _ringDesignLastResult, value);
    }

    public string TemplateLibraryStatus
    {
        get => _templateLibraryStatus;
        private set => SetProperty(ref _templateLibraryStatus, value);
    }

    public string TemplateName
    {
        get => _templateName;
        set { if (!SetProperty(ref _templateName, Truncate(value, MaximumTemplateNameCharacters))) return; RaiseTemplateCommandStateChanged(); }
    }

    public string TemplateCategory
    {
        get => _templateCategory;
        set { if (!SetProperty(ref _templateCategory, Truncate(value, MaximumTemplateCategoryCharacters))) return; RaiseTemplateCommandStateChanged(); }
    }

    public string TemplateSearch
    {
        get => _templateSearch;
        set { if (!SetProperty(ref _templateSearch, value ?? string.Empty)) return; ReloadTemplates(); }
    }

    public RingDesignTemplate? SelectedTemplate
    {
        get => _selectedTemplate;
        set { if (!SetProperty(ref _selectedTemplate, value)) return; RaiseTemplateCommandStateChanged(); }
    }

    public RelayCommand NewRingDesignIdentityCommand { get; private set; } = null!;
    public AsyncRelayCommand CreateRingDesignCommand { get; private set; } = null!;
    public AsyncRelayCommand RegenerateRingDesignCommand { get; private set; } = null!;
    public AsyncRelayCommand InspectRingDesignCommand { get; private set; } = null!;
    public RelayCommand SaveTemplateCommand { get; private set; } = null!;
    public RelayCommand ApplyTemplateCommand { get; private set; } = null!;
    public RelayCommand DuplicateTemplateCommand { get; private set; } = null!;
    public RelayCommand DeleteTemplateCommand { get; private set; } = null!;
    public RelayCommand RefreshTemplatesCommand { get; private set; } = null!;

    private bool CanRunRingDesignMutation() => IsRhinoConnected && _ringDesignParametersValid && _ringDesignIdsValid;
    private bool CanRunRingDesignInspection() => IsRhinoConnected && _ringDesignIdsValid;
    private bool CanSaveTemplate() => _ringDesignParametersValid
        && TemplateName.Trim().Length is >= 1 and <= MaximumTemplateNameCharacters
        && TemplateCategory.Trim().Length is >= 1 and <= MaximumTemplateCategoryCharacters;
    private bool CanApplyTemplate() => SelectedTemplate is not null;
    private bool CanDuplicateTemplate() => SelectedTemplate is not null && TemplateName.Trim().Length is >= 1;
    private bool CanDeleteTemplate() => SelectedTemplate is not null;

    private void InitializeRingDesign(IRingDesignModellingService ringDesign, RingDesignTemplateLibrary templateLibrary, IAuditLog auditLog)
    {
        _ringDesign = ringDesign;
        _templateLibrary = templateLibrary;
        _ringDesignAuditLog = auditLog;
        NewRingDesignIdentityCommand = new RelayCommand(NewRingDesignIdentity);
        CreateRingDesignCommand = new AsyncRelayCommand(
            cancellationToken => ExecuteRingDesignMutationAsync(JewelleryModellingOperationKind.CreateRingDesign, cancellationToken),
            CanRunRingDesignMutation);
        RegenerateRingDesignCommand = new AsyncRelayCommand(
            cancellationToken => ExecuteRingDesignMutationAsync(JewelleryModellingOperationKind.RegenerateRingDesign, cancellationToken),
            CanRunRingDesignMutation);
        InspectRingDesignCommand = new AsyncRelayCommand(InspectRingDesignAsync, CanRunRingDesignInspection);
        SaveTemplateCommand = new RelayCommand(SaveCurrentAsTemplate, CanSaveTemplate);
        ApplyTemplateCommand = new RelayCommand(ApplySelectedTemplate, CanApplyTemplate);
        DuplicateTemplateCommand = new RelayCommand(DuplicateSelectedTemplate, CanDuplicateTemplate);
        DeleteTemplateCommand = new RelayCommand(DeleteSelectedTemplate, CanDeleteTemplate);
        RefreshTemplatesCommand = new RelayCommand(RefreshTemplates);
        CreateRingDesignCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Advanced ring creation failed. Inspect Rhino before retrying.");
        RegenerateRingDesignCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Advanced ring regeneration failed. Inspect Rhino before retrying.");
        InspectRingDesignCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Advanced ring inspection failed. Check the Rhino connection before retrying.");
        foreach (var command in new[] { CreateRingDesignCommand, RegenerateRingDesignCommand, InspectRingDesignCommand })
            command.CanExecuteChanged += OnRingDesignCommandStateChanged;
        LoadTemplateLibrary();
        RefreshRingDesignComputation();
    }

    private void OnRingDesignCommandStateChanged(object? sender, EventArgs e) => RaisePropertyChanged(nameof(HasRunningOperation));

    private void RaiseTemplateCommandStateChanged()
    {
        SaveTemplateCommand?.RaiseCanExecuteChanged();
        ApplyTemplateCommand?.RaiseCanExecuteChanged();
        DuplicateTemplateCommand?.RaiseCanExecuteChanged();
        DeleteTemplateCommand?.RaiseCanExecuteChanged();
    }

    private void NewRingDesignIdentity()
    {
        RingDesignDesignId = Guid.NewGuid().ToString("D");
        RingDesignComponentId = Guid.NewGuid().ToString("D");
        RingDesignLastResult = "New design and component identifiers generated. The next create will produce a new managed Rhino component.";
        Status = RingDesignLastResult;
    }

    private static string Truncate(string? value, int maximum) =>
        value is null ? string.Empty : (value.Length > maximum ? value.Substring(0, maximum) : value);

    private void RefreshRingDesignComputation()
    {
        var idsValid = TryParseRingDesignIds(out _, out var idError);
        _ringDesignIdsValid = idsValid;
        var parametersValid = TryBuildRingDesignParameters(out var parameters, out var parameterError);
        _ringDesignParametersValid = parametersValid;

        RingDesignReadout = parametersValid && parameters is not null
            ? BuildRingDesignReadout(parameters)
            : "Enter finite positive dimensions in millimetres to preview the advanced ring.";
        RingDesignPreflightMessage = !idsValid
            ? idError ?? "Design and component identifiers must be GUIDs."
            : parametersValid
                ? string.Empty
                : parameterError ?? "Ring design parameters are invalid.";
        RaisePropertyChanged(nameof(HasRingDesignPreflightMessage));
        RaisePropertyChanged(nameof(IsTaperedShank));
        RaisePropertyChanged(nameof(IsSplitShank));
        RaisePropertyChanged(nameof(IsTwistedShank));
        RaisePropertyChanged(nameof(IsCurvedShank));
        RaisePropertyChanged(nameof(RequiresCentreStone));
        RaisePropertyChanged(nameof(RequiresSideStones));
        RaisePropertyChanged(nameof(RequiresHaloStones));
        RaisePropertyChanged(nameof(RequiresRowCount));
        RaisePropertyChanged(nameof(RequiresArcDegrees));
        RaisePropertyChanged(nameof(HeadUsesProngs));
        RaisePropertyChanged(nameof(HeadUsesBezelWall));
        CreateRingDesignCommand?.RaiseCanExecuteChanged();
        RegenerateRingDesignCommand?.RaiseCanExecuteChanged();
        InspectRingDesignCommand?.RaiseCanExecuteChanged();
        RaiseTemplateCommandStateChanged();
    }

    private bool TryParseRingDesignIds(out (string DesignId, string ComponentId) ids, out string? error)
    {
        ids = default;
        if (!Guid.TryParse(RingDesignDesignId.Trim(), out var design))
        {
            error = "Design identifier must be a GUID (for example, the value shown in the studio panel).";
            return false;
        }
        if (!Guid.TryParse(RingDesignComponentId.Trim(), out var component))
        {
            error = "Component identifier must be a GUID (for example, the value shown in the studio panel).";
            return false;
        }
        ids = (design.ToString("D"), component.ToString("D"));
        error = null;
        return true;
    }

    private bool TryBuildRingDesignParameters(out RingDesignParameters? parameters, out string? error)
    {
        parameters = null;
        error = null;
        if (RingDesignDisplayName.Trim().Length is < 1 or > MaximumRingDesignDisplayNameCharacters)
        {
            error = "Display name must contain 1 to 160 characters.";
            return false;
        }
        if (RingDesignMaterial.Trim().Length is < 1 or > 80)
        {
            error = "Material must contain 1 to 80 characters.";
            return false;
        }
        if (!TryParseRingDesignNumber(RingDesignInnerDiameterMm, "inner diameter", out var innerDiameter, out error)) return false;
        if (!TryParseRingDesignNumber(ShankWidthMm, "shank width", out var shankWidth, out error)) return false;
        if (!TryParseRingDesignNumber(ShankThicknessMm, "shank thickness", out var shankThickness, out error)) return false;
        if (!TryParseRingDesignNumber(ShankTaperRatio, "taper ratio", allowZero: true, out var taperRatio, out error)) return false;
        if (!TryParseRingDesignNumber(ShankSplitDistanceMm, "split distance", allowZero: true, out var splitDistance, out error)) return false;
        if (!TryParseRingDesignNumber(ShankTwistDegrees, "twist degrees", allowZero: true, out var twistDegrees, out error)) return false;
        if (!TryParseRingDesignNumber(ShankCurvatureRatio, "curvature ratio", allowZero: true, out var curvatureRatio, out error)) return false;
        if (!TryParseRingDesignNumber(ShoulderWidthMm, "shoulder width", out var shoulderWidth, out error)) return false;
        if (!TryParseRingDesignNumber(ShoulderHeightMm, "shoulder height", out var shoulderHeight, out error)) return false;
        if (!TryParseRingDesignNumber(ShoulderThicknessMm, "shoulder thickness", out var shoulderThickness, out error)) return false;
        if (!TryParseRingDesignNumber(ShoulderHeadHeightMm, "shoulder head height", allowZero: true, out var shoulderHeadHeight, out error)) return false;
        if (!TryParseRingDesignNumber(ShoulderHeadPosition, "shoulder head position", allowZero: true, out var headPosition, out error)) return false;
        if (!TryParseRingDesignNumber(HeadHeightAboveShankMm, "head height above shank", allowZero: true, out var headHeight, out error)) return false;
        if (!TryParseRingDesignNumber(BezelWallThicknessMm, "bezel wall thickness", out var bezelWall, out error)) return false;
        if (!TryParseRingDesignNumber(StoneSpacingMm, "stone spacing", allowZero: true, out var spacing, out error)) return false;
        if (!TryParseRingDesignNumber(StoneArcDegrees, "arc in degrees", out var arcDegrees, out error)) return false;

        if (!int.TryParse(StoneRowCount.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var rowCount) || rowCount is < 2 or > 15)
        {
            error = "Row count must be a whole number between 2 and 15.";
            return false;
        }
        if (!int.TryParse(HaloCountText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var haloCount) || haloCount is < 0 or > 60)
        {
            error = "Halo count must be a whole number between 0 and 60.";
            return false;
        }

        GemstoneParameters? centerStone = null;
        GemstoneParameters? sideStone = null;
        GemstoneParameters? haloStone = null;
        if (RequiresCentreStone)
        {
            if (!TryParseGemStone(SelectedCenterCut, CenterStoneDiameterMm, CenterStoneHeightMm, "centre stone", out centerStone, out error)) return false;
        }
        if (RequiresSideStones)
        {
            if (!TryParseGemStone(SelectedSideCut, SideStoneDiameterMm, SideStoneHeightMm, "side stone", out sideStone, out error)) return false;
        }
        if (RequiresHaloStones)
        {
            if (!TryParseGemStone(SelectedHaloCut, HaloStoneDiameterMm, HaloStoneHeightMm, "halo stone", out haloStone, out error)) return false;
        }

        try
        {
            var shank = new RingShankParameters(
                SelectedShankKind,
                Length.From(shankWidth, LengthUnit.Millimeters),
                Length.From(shankThickness, LengthUnit.Millimeters),
                taperRatio,
                SelectedShankKind is RingShankKind.Split or RingShankKind.Double ? Length.From(splitDistance, LengthUnit.Millimeters) : null,
                twistDegrees,
                curvatureRatio);
            var shoulders = new RingShoulderParameters(
                SelectedShoulderKind,
                Length.From(shoulderWidth, LengthUnit.Millimeters),
                Length.From(shoulderHeight, LengthUnit.Millimeters),
                Length.From(shoulderThickness, LengthUnit.Millimeters),
                Length.From(shoulderHeadHeight, LengthUnit.Millimeters),
                headPosition,
                SelectedRingSide);
            var head = new RingHeadParameters(
                SelectedHeadKind,
                Length.From(headHeight, LengthUnit.Millimeters),
                SelectedProngCount,
                Length.From(bezelWall, LengthUnit.Millimeters));
            var stones = new StoneArrangementParameters(
                SelectedStoneArrangement,
                centerStone,
                sideStone,
                haloStone,
                RequiresHaloStones ? haloCount : 0,
                Length.From(spacing, LengthUnit.Millimeters),
                null,
                null,
                arcDegrees,
                rowCount);
            parameters = new RingDesignParameters(
                SelectedRingStyle,
                Length.From(innerDiameter, LengthUnit.Millimeters),
                shank,
                shoulders,
                head,
                stones,
                RingDesignMaterial.Trim(),
                RingDesignDisplayName.Trim(),
                parameterVersion: 1);
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return false;
        }

        var validation = parameters.Validate(ModellingPrecision.DefaultFor(LengthUnit.Millimeters));
        if (!validation.IsValid)
        {
            error = validation.Errors.FirstOrDefault()?.Message ?? "Ring design parameters do not pass domain validation.";
            parameters = null;
            return false;
        }
        return true;
    }

    private static bool TryParseGemStone(StoneCutKind cut, string diameterText, string heightText, string field, out GemstoneParameters? stone, out string? error)
    {
        stone = null;
        error = null;
        if (!TryParseRingDesignNumber(diameterText, $"{field} diameter", out var diameter, out error)) return false;
        if (!TryParseRingDesignNumber(heightText, $"{field} height", out var height, out error)) return false;
        var width = cut == StoneCutKind.Round ? diameter : diameter * 0.72d;
        try
        {
            stone = new GemstoneParameters(
                cut,
                Length.From(diameter, LengthUnit.Millimeters),
                Length.From(width, LengthUnit.Millimeters),
                Length.From(height, LengthUnit.Millimeters));
            return true;
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private static bool TryParseRingDesignNumber(string text, string field, out double value, out string? error) =>
        TryParseRingDesignNumber(text, field, false, out value, out error);

    private static bool TryParseRingDesignNumber(string text, string field, bool allowZero, out double value, out string? error)
    {
        error = null;
        value = 0d;
        if (!double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            double.IsNaN(value) || double.IsInfinity(value))
        {
            error = $"The {field} must be a finite number (use a dot as the decimal separator).";
            return false;
        }
        if (allowZero ? value < 0d : value <= 0d)
        {
            error = allowZero ? $"The {field} must be zero or greater." : $"The {field} must be greater than zero.";
            return false;
        }
        return true;
    }

    private static string BuildRingDesignReadout(RingDesignParameters parameters)
    {
        var inner = parameters.InnerDiameter;
        var outerEstimate = Length.From(parameters.InnerDiameter.Millimeters + 2d * parameters.Shank.Thickness.Millimeters, LengthUnit.Millimeters);
        var expectedStones = parameters.Stones.ExpectedStoneCount >= 0
            ? parameters.Stones.ExpectedStoneCount.ToString(CultureInfo.InvariantCulture)
            : "geometry-derived";
        string isoText;
        string usText;
        try { isoText = RingSize.FromInnerDiameter(inner, RingSizeScale.IsoCircumferenceMillimeters).Value.ToString("0.#", CultureInfo.InvariantCulture) + " mm"; }
        catch (DomainValidationException) { isoText = "n/a"; }
        try { usText = RingSize.FromInnerDiameter(inner, RingSizeScale.UsCanada).Value.ToString("0.#", CultureInfo.InvariantCulture); }
        catch (DomainValidationException) { usText = "n/a"; }
        return string.Create(CultureInfo.InvariantCulture,
            $"Inner Ø {inner.Millimeters:0.###} mm · outer Ø {outerEstimate.Millimeters:0.###} mm · ISO {isoText} · US {usText} · {parameters.Style} / {parameters.Stones.Kind} · expected stones {expectedStones}");
    }

    private static string CreateRingDesignApprovalId()
    {
        var material = Encoding.UTF8.GetBytes($"JJ-JEWEL-CAD|advanced-ring-approval|{Guid.NewGuid():N}|{DateTimeOffset.UtcNow.UtcTicks.ToString(CultureInfo.InvariantCulture)}");
        try
        {
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(material)).ToLowerInvariant();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(material);
        }
    }

    private async Task ExecuteRingDesignMutationAsync(JewelleryModellingOperationKind operation, CancellationToken cancellationToken)
    {
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
            throw new InvalidOperationException("Open a document in Rhino 8 before running an advanced ring operation.");
        if (!TryParseRingDesignIds(out var ids, out var idError))
        {
            Status = idError ?? "Design and component identifiers must be GUIDs.";
            RingDesignLastResult = Status;
            return;
        }
        if (!TryBuildRingDesignParameters(out var parameters, out var parameterError))
        {
            Status = parameterError ?? "Ring design parameters are invalid.";
            RingDesignLastResult = Status;
            return;
        }

        var verb = operation == JewelleryModellingOperationKind.CreateRingDesign ? "Create" : "Regenerate";
        var confirmation =
            $"{verb} advanced ring '{parameters.DisplayName}' in Rhino document '{document.Name}' (revision {document.Revision}).\n\n" +
            $"Design {ids.DesignId}\nComponent {ids.ComponentId}\n" +
            $"Inner Ø {parameters.InnerDiameter.Millimeters:0.###} mm · style {parameters.Style} · arrangement {parameters.Stones.Kind}\n" +
            $"Shank {parameters.Shank.Kind} · shoulders {parameters.Shoulders.Kind} · head {parameters.Head.Kind}\n\n" +
            "Rhino replaces only the managed component geometry after the new ring solid passes validation. Continue?";
        var confirmed = await _userInteraction.ConfirmAsync($"{verb} advanced ring in Rhino", confirmation, cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            Status = $"{verb} canceled. No Rhino operation was sent.";
            RingDesignLastResult = Status;
            return;
        }

        var approvalId = CreateRingDesignApprovalId();
        var request = new JewelleryModellingRequest(
            operation,
            document.DocumentId,
            document.Revision,
            ids.DesignId,
            ids.ComponentId,
            approvalId,
            null,
            parameters);
        await WriteRingDesignAuditAsync("ring.design.approved", ids, cancellationToken).ConfigureAwait(true);

        Status = $"{verb}ing advanced ring in Rhino 8…";
        var result = await _ringDesign.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
        await WriteRingDesignAuditAsync(result.Succeeded ? "ring.design.completed" : "ring.design.failed", ids, cancellationToken).ConfigureAwait(true);
        ReportRingDesignResult(verb, result);
        if (result.Succeeded)
            UpdateRhinoStatus(await _rhino.GetSessionAsync(cancellationToken).ConfigureAwait(true));
    }

    private async Task InspectRingDesignAsync(CancellationToken cancellationToken)
    {
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
            throw new InvalidOperationException("Open a document in Rhino 8 before inspecting an advanced ring.");
        if (!TryParseRingDesignIds(out var ids, out var idError))
        {
            Status = idError ?? "Design and component identifiers must be GUIDs.";
            RingDesignLastResult = Status;
            return;
        }

        Status = "Inspecting advanced ring in Rhino 8…";
        var request = new JewelleryModellingRequest(
            JewelleryModellingOperationKind.InspectRingDesign,
            document.DocumentId,
            document.Revision,
            ids.DesignId,
            ids.ComponentId);
        var result = await _ringDesign.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
        ReportRingDesignResult("Inspect", result);
    }

    private void ReportRingDesignResult(string verb, JewelleryModellingResult result)
    {
        var references = result.GeometryReferences.Select(reference => reference.RhinoObjectId).ToArray();
        var warnings = string.Join(" ", result.Validation.Issues
            .Where(issue => issue.Severity == GeometryValidationSeverity.Warning)
            .Select(issue => issue.Message));

        if (result.Succeeded)
        {
            var builder = new StringBuilder()
                .Append(verb).Append(" succeeded at ")
                .Append(DateTimeOffset.Now.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
                .Append(". Document revision ").Append(result.DocumentRevision ?? "unknown").Append('.');
            if (references.Length > 0)
                builder.Append(" Rhino object ").Append(string.Join(", ", references)).Append('.');
            if (result.PersistedRingDesignParameters is { } persisted)
            {
                builder.Append(" Persisted parameters v").Append(persisted.ParameterVersion.ToString(CultureInfo.InvariantCulture))
                    .Append(": inner Ø ").Append(persisted.InnerDiameter.Millimeters.ToString("0.###", CultureInfo.InvariantCulture)).Append(" mm, style ")
                    .Append(persisted.Style).Append(", arrangement ").Append(persisted.Stones.Kind).Append('.');
            }
            if (warnings.Length > 0) builder.Append(" Warnings: ").Append(warnings);
            RingDesignLastResult = builder.ToString();
            Status = RingDesignLastResult;
            IsStatusError = false;
            return;
        }

        if (!result.OutcomeKnown)
        {
            RingDesignLastResult = $"{verb} outcome is unknown ({result.ErrorCode}). {result.Message} Inspect the Rhino document before retrying.";
            Status = RingDesignLastResult;
            IsStatusError = true;
            return;
        }

        RingDesignLastResult = $"{verb} failed ({result.ErrorCode}). {result.Message}" + (warnings.Length > 0 ? $" Warnings: {warnings}" : string.Empty);
        Status = RingDesignLastResult;
        IsStatusError = true;
    }

    private async Task WriteRingDesignAuditAsync(string action, (string DesignId, string ComponentId) ids, CancellationToken cancellationToken)
    {
        try
        {
            await _ringDesignAuditLog.WriteAsync(
                new AuditEvent(
                    Guid.NewGuid().ToString("N"),
                    "local-customer",
                    action,
                    "AdvancedRingDesign",
                    ids.ComponentId,
                    ids.DesignId,
                    DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Could not persist the {Action} advanced ring audit event.", action);
        }
    }

    // ---------- local template library ----------

    private void LoadTemplateLibrary()
    {
        Templates.Clear();
        try
        {
            var (templates, diagnostics) = _templateLibrary.LoadWithDiagnostics();
            foreach (var template in templates) Templates.Add(template);
            TemplateLibraryStatus = diagnostics.Count == 0
                ? $"Template library loaded ({Templates.Count} saved design{(Templates.Count == 1 ? string.Empty : "s")})."
                : $"Template library loaded with {diagnostics.Count} diagnostic(s): {diagnostics[0]}";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            TemplateLibraryStatus = $"The template library could not be read ({exception.GetType().Name}). No templates were loaded.";
        }
        RaiseTemplateCommandStateChanged();
    }

    private void ReloadTemplates()
    {
        var query = TemplateSearch.Trim();
        var selectedId = SelectedTemplate?.TemplateId;
        Templates.Clear();
        try
        {
            var matches = _templateLibrary.List(query.Length == 0 ? null : query, null);
            foreach (var template in matches) Templates.Add(template);
            TemplateLibraryStatus = $"{Templates.Count} template{(Templates.Count == 1 ? string.Empty : "s")} shown.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            TemplateLibraryStatus = $"The template library could not be read ({exception.GetType().Name}).";
        }
        SelectedTemplate = selectedId is null ? null : Templates.FirstOrDefault(t => string.Equals(t.TemplateId, selectedId, StringComparison.OrdinalIgnoreCase));
        RaiseTemplateCommandStateChanged();
    }

    private void RefreshTemplates() => ReloadTemplates();

    private void SaveCurrentAsTemplate()
    {
        if (!TryBuildRingDesignParameters(out var parameters, out var error) || parameters is null)
        {
            Status = error ?? "Ring design parameters are invalid.";
            return;
        }
        try
        {
            var template = _templateLibrary.SaveNew(parameters, TemplateName.Trim(), TemplateCategory.Trim());
            _templateLibraryStatus = $"Saved template '{template.Name}' ({template.TemplateId[..8]}…).";
            ReloadTemplates();
            SelectedTemplate = Templates.FirstOrDefault(t => t.TemplateId == template.TemplateId);
            Status = TemplateLibraryStatus = _templateLibraryStatus;
        }
        catch (Exception exception) when (exception is DomainValidationException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            TemplateLibraryStatus = $"The template could not be saved ({exception.Message}).";
            Status = TemplateLibraryStatus;
            IsStatusError = true;
        }
    }

    private void ApplySelectedTemplate()
    {
        var template = SelectedTemplate;
        if (template is null) return;
        LoadParametersFromTemplate(template.Parameters);
        TemplateLibraryStatus = $"Applied template '{template.Name}' to the editor. Rhino is not modified until you create or regenerate.";
        Status = TemplateLibraryStatus;
    }

    private void DuplicateSelectedTemplate()
    {
        var template = SelectedTemplate;
        if (template is null) return;
        var name = TemplateName.Trim();
        try
        {
            var copy = _templateLibrary.Duplicate(template.TemplateId, name);
            TemplateLibraryStatus = $"Duplicated as '{copy.Name}' ({copy.TemplateId[..8]}…).";
            ReloadTemplates();
            SelectedTemplate = Templates.FirstOrDefault(t => t.TemplateId == copy.TemplateId);
            Status = TemplateLibraryStatus;
        }
        catch (Exception exception) when (exception is DomainValidationException or IOException or InvalidOperationException or RingDesignTemplateNotFoundException or UnauthorizedAccessException)
        {
            TemplateLibraryStatus = $"The template could not be duplicated ({exception.Message}).";
            Status = TemplateLibraryStatus;
            IsStatusError = true;
        }
    }

    private void DeleteSelectedTemplate()
    {
        var template = SelectedTemplate;
        if (template is null) return;
        try
        {
            _templateLibrary.Remove(template.TemplateId);
            TemplateLibraryStatus = $"Deleted template '{template.Name}'.";
            ReloadTemplates();
            Status = TemplateLibraryStatus;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            TemplateLibraryStatus = $"The template could not be deleted ({exception.GetType().Name}).";
            Status = TemplateLibraryStatus;
            IsStatusError = true;
        }
    }

    private void LoadParametersFromTemplate(RingDesignParameters parameters)
    {
        _suppressArrangementSync = true;
        try
        {
            SelectedRingStyle = parameters.Style;
            SelectedStoneArrangement = parameters.Stones.Kind;
            SelectedShankKind = parameters.Shank.Kind;
            SelectedShoulderKind = parameters.Shoulders.Kind;
            SelectedRingSide = parameters.Shoulders.Side;
            SelectedHeadKind = parameters.Head.Kind;
            SelectedProngCount = parameters.Head.ProngCount == 0 ? 4 : parameters.Head.ProngCount;
            RingDesignDisplayName = parameters.DisplayName;
            RingDesignMaterial = parameters.Material;
            RingDesignInnerDiameterMm = parameters.InnerDiameter.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShankWidthMm = parameters.Shank.Width.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShankThicknessMm = parameters.Shank.Thickness.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShankTaperRatio = parameters.Shank.TaperRatio.ToString("0.###", CultureInfo.InvariantCulture);
            ShankSplitDistanceMm = parameters.Shank.SplitDistance.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShankTwistDegrees = parameters.Shank.TwistDegrees.ToString("0.###", CultureInfo.InvariantCulture);
            ShankCurvatureRatio = parameters.Shank.CurvatureRatio.ToString("0.###", CultureInfo.InvariantCulture);
            ShoulderWidthMm = parameters.Shoulders.Width.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShoulderHeightMm = parameters.Shoulders.Height.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShoulderThicknessMm = parameters.Shoulders.Thickness.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShoulderHeadHeightMm = parameters.Shoulders.HeadHeight.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            ShoulderHeadPosition = parameters.Shoulders.HeadPosition.ToString("0.###", CultureInfo.InvariantCulture);
            HeadHeightAboveShankMm = parameters.Head.HeightAboveShank.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            BezelWallThicknessMm = parameters.Head.BezelWallThickness.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            if (parameters.Stones.CenterStone is { } center)
            {
                SelectedCenterCut = center.Cut;
                CenterStoneDiameterMm = center.Diameter.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
                CenterStoneHeightMm = center.Height.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            }
            if (parameters.Stones.SideStone is { } side)
            {
                SelectedSideCut = side.Cut;
                SideStoneDiameterMm = side.Diameter.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
                SideStoneHeightMm = side.Height.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            }
            if (parameters.Stones.HaloStone is { } halo)
            {
                SelectedHaloCut = halo.Cut;
                HaloStoneDiameterMm = halo.Diameter.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
                HaloStoneHeightMm = halo.Height.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            }
            HaloCountText = parameters.Stones.HaloCount.ToString(CultureInfo.InvariantCulture);
            StoneSpacingMm = parameters.Stones.Spacing.Millimeters.ToString("0.###", CultureInfo.InvariantCulture);
            StoneArcDegrees = parameters.Stones.ArcDegrees.ToString("0.###", CultureInfo.InvariantCulture);
            StoneRowCount = parameters.Stones.RowCount.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _suppressArrangementSync = false;
        }
    }
}
