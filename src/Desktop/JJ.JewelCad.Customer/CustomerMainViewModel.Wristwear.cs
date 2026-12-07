using System.Collections.ObjectModel;
using System.Globalization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The bangle, kada and bracelet workspaces.
///
/// One shared wristwear engine drives three panels. Every control edits a real parameter, the engine previews
/// genuine geometry locally so a design is visible without Rhino, and only an explicit approve-then-generate flow
/// reaches the live document. The readouts report what the engine computed - built circumference, metal volume,
/// cavity volume, link counts - never a decorative placeholder.
///
/// Two readouts exist only because a wristwear design is easy to get wrong in a way a picture does not reveal:
/// the fit line always prints the wrist measurement, the finished length and the ease between them as THREE
/// numbers, and the hollow line prints the cavity separately from the metal. A bracelet that says "180 mm" but
/// does not say what wrist it was sized for is not a specification.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private IWristwearModellingService _wristwearHost = null!;
    private WristwearDesign _wristwearDesign = null!;
    private WristwearEngine _wristwearEngine = null!;
    private WristwearSizingValidator _wristwearSizing = null!;
    private IAuditLog _wristwearAuditLog = null!;

    private string _wristwearDesignId = Guid.NewGuid().ToString("D");
    private string _wristwearStagingId = Guid.NewGuid().ToString("N");
    private string _wristwearDesignName = "New wristwear design";

    private WristwearCategory _wristwearCategory = WristwearCategory.Bangle;

    // ---- bangle state
    private BangleStyle _bangleStyle = BangleStyle.Round;
    private BandProfile _bangleProfile = BandProfile.Round;
    private string _bangleInnerDiameter = "65";
    private string _bangleWidth = "10";
    private string _bangleThickness = "4";
    private string _bangleOvalRatio = "0.88";
    private string _bangleTaperRatio = "0.6";
    private bool _bangleClosed = true;

    // ---- kada state
    private KadaStyle _kadaStyle = KadaStyle.Solid;
    private BandProfile _kadaProfile = BandProfile.Rectangular;
    private string _kadaInnerDiameter = "60";
    private string _kadaWidth = "26";
    private string _kadaThickness = "6";
    private string _kadaWall = "1.6";
    private bool _kadaClosed = true;
    private int _kadaStoneCount;
    private string _kadaStoneDiameter = "4";
    private DecorationPattern _kadaDecorationPattern = DecorationPattern.Raised;
    private bool _kadaDecorated;

    // ---- bracelet state
    private BraceletStyle _braceletStyle = BraceletStyle.Link;
    private string _braceletLength = "180";
    private string _braceletWidth = "8";
    private string _braceletFitAllowance = "12";
    private string _braceletLinkLength = "5";
    private string _braceletLinkWidth = "3";
    private string _braceletLinkThickness = "1.2";
    private string _braceletLinkPitch = "4.2";
    private string _braceletBeadDiameter = "6";
    private int _braceletRows = 1;
    private int _braceletStoneCount;

    // ---- mechanism state (shared by bangle and bracelet)
    private bool _wristwearHasHinge;
    private HingeMechanism _wristwearHingeMechanism = HingeMechanism.Hidden;
    private string _wristwearKnuckleDiameter = "3.2";
    private string _wristwearPinDiameter = "1.4";
    private int _wristwearKnuckleCount = 3;
    private string _wristwearOpeningAngle = "25";
    private bool _wristwearHasClasp;
    private LockingMechanism _wristwearClaspMechanism = LockingMechanism.Safety;
    private string _wristwearClaspLength = "10";
    private string _wristwearClaspWidth = "5";

    // ---- decoration
    private DecorationPattern _decorationPattern = DecorationPattern.Floral;
    private string _decorationDepth = "0.4";
    private int _decorationRepeatCount;
    private string _decorationSpacingDegrees = "15";
    private bool _decorationSymmetric = true;

    // ---- shared preview/result state
    private WristwearComponent? _wristwearPreviewComponent;
    private WristwearGenerationResult? _wristwearPreview;
    private WristwearSizingReport? _wristwearSizingReport;
    private string _wristwearReadout = "Set the parameters and preview to see real geometry.";
    private string _wristwearFitReadout = string.Empty;
    private string _wristwearValidation = string.Empty;
    private string _wristwearLastResult = "No wristwear has been generated in this session.";
    private string _wristwearHistory = "No wristwear has been created in this session.";
    private string _wristwearStaging = string.Empty;
    private bool _wristwearApprovalConfirmed;

    public ObservableCollection<string> WristwearCategories { get; } =
        new() { "Bangle", "Kada", "Bracelet" };

    public ObservableCollection<string> BangleStyleList { get; } = new(
        Enum.GetNames(typeof(BangleStyle)));

    public ObservableCollection<string> BangleProfileList { get; } = new(
        Enum.GetNames(typeof(BandProfile)));

    public ObservableCollection<string> KadaStyleList { get; } = new(
        Enum.GetNames(typeof(KadaStyle)));

    public ObservableCollection<string> BraceletStyleList { get; } = new(
        Enum.GetNames(typeof(BraceletStyle)));

    public ObservableCollection<string> HingeMechanismList { get; } = new(
        Enum.GetNames(typeof(HingeMechanism)));

    public ObservableCollection<string> ClaspMechanismList { get; } = new(
        Enum.GetNames(typeof(LockingMechanism)));

    public ObservableCollection<string> DecorationPatternList { get; } = new(
        Enum.GetNames(typeof(DecorationPattern)));

    public RelayCommand RefreshWristwearPreviewCommand { get; private set; } = null!;
    public AsyncRelayCommand GenerateWristwearCommand { get; private set; } = null!;
    public RelayCommand NewWristwearDesignCommand { get; private set; } = null!;

    private void InitializeWristwear(IWristwearModellingService host, IAuditLog auditLog)
    {
        _wristwearHost = host ?? throw new ArgumentNullException(nameof(host));
        _wristwearAuditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));
        _wristwearEngine = new WristwearEngine();
        _wristwearSizing = new WristwearSizingValidator();
        _wristwearDesign = WristwearDesign.Create(_wristwearDesignName, WristwearCategory.Bangle);

        RefreshWristwearPreviewCommand = new RelayCommand(RefreshWristwearPreview);
        GenerateWristwearCommand = new AsyncRelayCommand(GenerateWristwearAsync, CanGenerateWristwear);
        NewWristwearDesignCommand = new RelayCommand(NewWristwearDesign);
        RefreshWristwearPreview();
    }

    // ---- category ----------------------------------------------------------------------------------

    public string WristwearCategoryName
    {
        get => _wristwearCategory.ToString();
        set
        {
            if (!Enum.TryParse<WristwearCategory>(value, out var parsed) || parsed == _wristwearCategory) return;
            _wristwearCategory = parsed;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(WristwearIsBangle));
            RaisePropertyChanged(nameof(WristwearIsKada));
            RaisePropertyChanged(nameof(WristwearIsBracelet));
            WristwearApprovalConfirmed = false;
            RefreshWristwearPreview();
        }
    }

    public bool WristwearIsBangle => _wristwearCategory == WristwearCategory.Bangle;
    public bool WristwearIsKada => _wristwearCategory == WristwearCategory.Kada;
    public bool WristwearIsBracelet => _wristwearCategory == WristwearCategory.Bracelet;

    public string WristwearDesignName
    {
        get => _wristwearDesignName;
        set { if (SetProperty(ref _wristwearDesignName, value)) RefreshWristwearPreview(); }
    }

    // ---- bangle ------------------------------------------------------------------------------------

    public BangleStyle BangleStyleValue
    {
        get => _bangleStyle;
        set
        {
            if (!SetProperty(ref _bangleStyle, value)) return;
            // The style chooses the profile and whether the band closes; leaving the old profile behind is how a
            // "round" bangle ends up being built with a square section from a previous edit.
            var profile = value switch
            {
                BangleStyle.Flat => BandProfile.Flat,
                BangleStyle.SquareProfile => BandProfile.Square,
                BangleStyle.RectangularProfile => BandProfile.Rectangular,
                BangleStyle.DShape => BandProfile.DShape,
                BangleStyle.CustomProfile => BandProfile.Custom,
                _ => BandProfile.Round
            };
            if (profile != _bangleProfile)
            {
                _bangleProfile = profile;
                RaisePropertyChanged(nameof(BangleProfileValue));
            }
            if (value == BangleStyle.OpenEnded && _bangleClosed)
            {
                _bangleClosed = false;
                RaisePropertyChanged(nameof(BangleClosed));
            }
            RaisePropertyChanged(nameof(BangleUsesOvalRatio));
            RaisePropertyChanged(nameof(BangleUsesTaperRatio));
            WristwearApprovalConfirmed = false;
            RefreshWristwearPreview();
        }
    }

    public bool BangleUsesOvalRatio => _bangleStyle == BangleStyle.Oval;
    public bool BangleUsesTaperRatio => _bangleStyle == BangleStyle.Tapered;

    public BandProfile BangleProfileValue
    {
        get => _bangleProfile;
        set { if (SetProperty(ref _bangleProfile, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }

    public string BangleInnerDiameter
    {
        get => _bangleInnerDiameter;
        set { if (SetProperty(ref _bangleInnerDiameter, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BangleWidth
    {
        get => _bangleWidth;
        set { if (SetProperty(ref _bangleWidth, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BangleThickness
    {
        get => _bangleThickness;
        set { if (SetProperty(ref _bangleThickness, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BangleOvalRatio
    {
        get => _bangleOvalRatio;
        set { if (SetProperty(ref _bangleOvalRatio, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BangleTaperRatio
    {
        get => _bangleTaperRatio;
        set { if (SetProperty(ref _bangleTaperRatio, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public bool BangleClosed
    {
        get => _bangleClosed;
        set { if (SetProperty(ref _bangleClosed, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }

    // ---- kada --------------------------------------------------------------------------------------

    public KadaStyle KadaStyleValue
    {
        get => _kadaStyle;
        set
        {
            if (!SetProperty(ref _kadaStyle, value)) return;
            RaisePropertyChanged(nameof(KadaIsHollow));
            RaisePropertyChanged(nameof(KadaCarriesStones));
            if (value == KadaStyle.Gemstone && _kadaStoneCount == 0)
            {
                _kadaStoneCount = 12;
                RaisePropertyChanged(nameof(KadaStoneCount));
            }
            WristwearApprovalConfirmed = false;
            RefreshWristwearPreview();
        }
    }

    public bool KadaIsHollow => _kadaStyle == KadaStyle.Hollow;
    public bool KadaCarriesStones => _kadaStyle == KadaStyle.Gemstone || _kadaStoneCount > 0;

    public string KadaInnerDiameter
    {
        get => _kadaInnerDiameter;
        set { if (SetProperty(ref _kadaInnerDiameter, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string KadaWidth
    {
        get => _kadaWidth;
        set { if (SetProperty(ref _kadaWidth, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string KadaThickness
    {
        get => _kadaThickness;
        set { if (SetProperty(ref _kadaThickness, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string KadaWall
    {
        get => _kadaWall;
        set { if (SetProperty(ref _kadaWall, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public bool KadaClosed
    {
        get => _kadaClosed;
        set { if (SetProperty(ref _kadaClosed, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public int KadaStoneCount
    {
        get => _kadaStoneCount;
        set { if (SetProperty(ref _kadaStoneCount, value)) { RaisePropertyChanged(nameof(KadaCarriesStones)); WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string KadaStoneDiameter
    {
        get => _kadaStoneDiameter;
        set { if (SetProperty(ref _kadaStoneDiameter, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public bool KadaDecorated
    {
        get => _kadaDecorated;
        set { if (SetProperty(ref _kadaDecorated, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public DecorationPattern KadaDecorationPatternValue
    {
        get => _kadaDecorationPattern;
        set { if (SetProperty(ref _kadaDecorationPattern, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }

    // ---- bracelet ----------------------------------------------------------------------------------

    public BraceletStyle BraceletStyleValue
    {
        get => _braceletStyle;
        set
        {
            if (!SetProperty(ref _braceletStyle, value)) return;
            RaisePropertyChanged(nameof(BraceletUsesLinks));
            RaisePropertyChanged(nameof(BraceletUsesBeads));
            RaisePropertyChanged(nameof(BraceletUsesRows));
            if (value == BraceletStyle.MultiRow && _braceletRows == 1)
            {
                _braceletRows = 3;
                RaisePropertyChanged(nameof(BraceletRows));
            }
            if (value is BraceletStyle.Tennis or BraceletStyle.Gemstone && _braceletStoneCount == 0)
            {
                _braceletStoneCount = 30;
                RaisePropertyChanged(nameof(BraceletStoneCount));
            }
            WristwearApprovalConfirmed = false;
            RefreshWristwearPreview();
        }
    }

    public bool BraceletUsesLinks => _braceletStyle is not (BraceletStyle.Cuff or BraceletStyle.Bead);
    public bool BraceletUsesBeads => _braceletStyle == BraceletStyle.Bead;
    public bool BraceletUsesRows => _braceletStyle == BraceletStyle.MultiRow;

    public string BraceletLength
    {
        get => _braceletLength;
        set { if (SetProperty(ref _braceletLength, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BraceletWidth
    {
        get => _braceletWidth;
        set { if (SetProperty(ref _braceletWidth, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BraceletFitAllowance
    {
        get => _braceletFitAllowance;
        set { if (SetProperty(ref _braceletFitAllowance, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BraceletLinkLength
    {
        get => _braceletLinkLength;
        set { if (SetProperty(ref _braceletLinkLength, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BraceletLinkWidth
    {
        get => _braceletLinkWidth;
        set { if (SetProperty(ref _braceletLinkWidth, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BraceletLinkThickness
    {
        get => _braceletLinkThickness;
        set { if (SetProperty(ref _braceletLinkThickness, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BraceletLinkPitch
    {
        get => _braceletLinkPitch;
        set { if (SetProperty(ref _braceletLinkPitch, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string BraceletBeadDiameter
    {
        get => _braceletBeadDiameter;
        set { if (SetProperty(ref _braceletBeadDiameter, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public int BraceletRows
    {
        get => _braceletRows;
        set { if (SetProperty(ref _braceletRows, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public int BraceletStoneCount
    {
        get => _braceletStoneCount;
        set { if (SetProperty(ref _braceletStoneCount, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }

    // ---- mechanisms --------------------------------------------------------------------------------

    public bool WristwearHasHinge
    {
        get => _wristwearHasHinge;
        set
        {
            if (!SetProperty(ref _wristwearHasHinge, value)) return;
            // An openable bangle is the whole point of a hinge, so selecting one opens the band.
            if (value && _wristwearCategory == WristwearCategory.Bangle && _bangleClosed)
            {
                _bangleClosed = false;
                RaisePropertyChanged(nameof(BangleClosed));
            }
            WristwearApprovalConfirmed = false;
            RefreshWristwearPreview();
        }
    }

    public HingeMechanism WristwearHingeMechanismValue
    {
        get => _wristwearHingeMechanism;
        set { if (SetProperty(ref _wristwearHingeMechanism, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string WristwearKnuckleDiameter
    {
        get => _wristwearKnuckleDiameter;
        set { if (SetProperty(ref _wristwearKnuckleDiameter, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string WristwearPinDiameter
    {
        get => _wristwearPinDiameter;
        set { if (SetProperty(ref _wristwearPinDiameter, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public int WristwearKnuckleCount
    {
        get => _wristwearKnuckleCount;
        set { if (SetProperty(ref _wristwearKnuckleCount, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string WristwearOpeningAngle
    {
        get => _wristwearOpeningAngle;
        set { if (SetProperty(ref _wristwearOpeningAngle, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public bool WristwearHasClasp
    {
        get => _wristwearHasClasp;
        set { if (SetProperty(ref _wristwearHasClasp, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public LockingMechanism WristwearClaspMechanismValue
    {
        get => _wristwearClaspMechanism;
        set { if (SetProperty(ref _wristwearClaspMechanism, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string WristwearClaspLength
    {
        get => _wristwearClaspLength;
        set { if (SetProperty(ref _wristwearClaspLength, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string WristwearClaspWidth
    {
        get => _wristwearClaspWidth;
        set { if (SetProperty(ref _wristwearClaspWidth, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }

    // ---- decoration --------------------------------------------------------------------------------

    public DecorationPattern DecorationPatternValue
    {
        get => _decorationPattern;
        set { if (SetProperty(ref _decorationPattern, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string DecorationDepth
    {
        get => _decorationDepth;
        set { if (SetProperty(ref _decorationDepth, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public int DecorationRepeatCount
    {
        get => _decorationRepeatCount;
        set { if (SetProperty(ref _decorationRepeatCount, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public string DecorationSpacingDegrees
    {
        get => _decorationSpacingDegrees;
        set { if (SetProperty(ref _decorationSpacingDegrees, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }
    public bool DecorationSymmetric
    {
        get => _decorationSymmetric;
        set { if (SetProperty(ref _decorationSymmetric, value)) { WristwearApprovalConfirmed = false; RefreshWristwearPreview(); } }
    }

    // ---- readouts ----------------------------------------------------------------------------------

    public string WristwearReadout { get => _wristwearReadout; private set => SetProperty(ref _wristwearReadout, value); }
    public string WristwearValidation { get => _wristwearValidation; private set => SetProperty(ref _wristwearValidation, value); }
    public string WristwearLastResult { get => _wristwearLastResult; private set => SetProperty(ref _wristwearLastResult, value); }
    public string WristwearHistory { get => _wristwearHistory; private set => SetProperty(ref _wristwearHistory, value); }
    public string WristwearStaging { get => _wristwearStaging; private set => SetProperty(ref _wristwearStaging, value); }

    /// <summary>
    /// The fit line. It always prints three numbers - the wrist, the finished length and the ease - because any
    /// one of them alone is ambiguous and the difference between them is the whole of bracelet sizing.
    /// </summary>
    public string WristwearFitReadout { get => _wristwearFitReadout; private set => SetProperty(ref _wristwearFitReadout, value); }

    public bool WristwearApprovalConfirmed
    {
        get => _wristwearApprovalConfirmed;
        set
        {
            if (!SetProperty(ref _wristwearApprovalConfirmed, value)) return;
            GenerateWristwearCommand.RaiseCanExecuteChanged();
        }
    }

    public string WristwearPreviewParts =>
        _wristwearPreview is null ? string.Empty : $"{_wristwearPreview.Parts.Count} solid part(s)";

    // ---- preview -----------------------------------------------------------------------------------

    /// <summary>Builds the component from the current controls and previews it with the real engine.</summary>
    private void RefreshWristwearPreview()
    {
        if (_wristwearEngine is null) return;

        if (!TryBuildWristwearComponent(out var component, out var error) || component is null)
        {
            _wristwearPreview = null;
            _wristwearPreviewComponent = null;
            _wristwearSizingReport = null;
            WristwearReadout = "Set valid parameters to preview the wristwear geometry.";
            WristwearValidation = error ?? "The wristwear parameters are invalid.";
            WristwearFitReadout = string.Empty;
            RaisePropertyChanged(nameof(WristwearPreviewParts));
            GenerateWristwearCommand.RaiseCanExecuteChanged();
            return;
        }

        _wristwearPreviewComponent = component;
        _wristwearPreview = _wristwearEngine.GenerateComponent(component);
        _wristwearSizingReport = _wristwearSizing.Validate(component);

        WristwearReadout = BuildWristwearReadout(component, _wristwearPreview);
        WristwearValidation = BuildWristwearValidation(_wristwearPreview, _wristwearSizingReport, error);
        WristwearFitReadout = BuildWristwearFitLine(component);
        WristwearStaging = BuildWristwearStaging(component, _wristwearPreview);
        RaisePropertyChanged(nameof(WristwearPreviewParts));
        GenerateWristwearCommand.RaiseCanExecuteChanged();
    }

    private bool TryBuildWristwearComponent(out WristwearComponent? component, out string? error)
    {
        component = null;
        error = null;
        try
        {
            var configuration = WristwearIsBangle ? (IWristwearConfiguration)BuildBangle()
                : WristwearIsKada ? BuildKada()
                : BuildBracelet();
            var role = configuration is HingeParameters ? WristwearComponentRole.Hinge
                : configuration is LockingParameters ? WristwearComponentRole.Clasp
                : WristwearComponentRole.Band;
            component = new WristwearComponent(_wristwearStagingId, BuildWristwearDisplayName(), role,
                configuration);
            return true;
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private BangleConfiguration BuildBangle()
    {
        if (!ReadWristwearNumber(_bangleInnerDiameter, "inner diameter", out var inner) ||
            !ReadWristwearNumber(_bangleWidth, "width", out var width) ||
            !ReadWristwearNumber(_bangleThickness, "thickness", out var thickness) ||
            !ReadWristwearNumber(_bangleOvalRatio, "oval ratio", out var oval) ||
            !ReadWristwearNumber(_bangleTaperRatio, "taper ratio", out var taper)) throw InvalidParameters();

        var customProfile = _bangleProfile == BandProfile.Custom
            ? OutlineShapes.Hexagonal(thickness * 0.5d, width * 0.5d)
            : null;
        return new BangleConfiguration(_bangleStyle, new BandDimensions(inner, width, thickness, oval, taper),
            _bangleProfile, 64, customProfile, _bangleClosed);
    }

    private KadaConfiguration BuildKada()
    {
        if (!ReadWristwearNumber(_kadaInnerDiameter, "inner diameter", out var inner) ||
            !ReadWristwearNumber(_kadaWidth, "width", out var width) ||
            !ReadWristwearNumber(_kadaThickness, "thickness", out var thickness) ||
            !ReadWristwearNumber(_kadaWall, "wall thickness", out var wall) ||
            !ReadWristwearNumber(_kadaStoneDiameter, "stone diameter", out var stone)) throw InvalidParameters();

        DecorationParameters? decoration = null;
        if (_kadaDecorated || _kadaDecorationPattern == DecorationPattern.Pave)
        {
            if (!ReadWristwearNumber(_decorationDepth, "decoration depth", out var depth) ||
                !ReadWristwearNumber(_decorationSpacingDegrees, "decoration spacing", out var spacing))
                throw InvalidParameters();
            decoration = new DecorationParameters(_kadaDecorationPattern, BandSurface.Outer, depth,
                _decorationRepeatCount, spacing, _decorationSymmetric);
        }
        return new KadaConfiguration(_kadaStyle, new BandDimensions(inner, width, thickness),
            _kadaProfile, wall, _kadaClosed, decoration, _kadaStoneCount, stone,
            _kadaProfile == BandProfile.Custom ? OutlineShapes.Octagonal(thickness * 0.5d, width * 0.5d) : null);
    }

    private BraceletConfiguration BuildBracelet()
    {
        if (!ReadWristwearNumber(_braceletLength, "length", out var length) ||
            !ReadWristwearNumber(_braceletWidth, "band width", out var width) ||
            !ReadWristwearNumber(_braceletFitAllowance, "fit allowance", out var ease) ||
            !ReadWristwearNumber(_braceletLinkLength, "link length", out var linkLength) ||
            !ReadWristwearNumber(_braceletLinkWidth, "link width", out var linkWidth) ||
            !ReadWristwearNumber(_braceletLinkThickness, "link thickness", out var linkThickness) ||
            !ReadWristwearNumber(_braceletLinkPitch, "link pitch", out var pitch) ||
            !ReadWristwearNumber(_braceletBeadDiameter, "bead diameter", out var bead)) throw InvalidParameters();

        HingeParameters? hinge = null;
        if (_wristwearHasHinge)
        {
            if (!ReadWristwearNumber(_wristwearKnuckleDiameter, "knuckle diameter", out var knuckle) ||
                !ReadWristwearNumber(_wristwearPinDiameter, "pin diameter", out var pin) ||
                !ReadWristwearNumber(_wristwearOpeningAngle, "opening angle", out var opening))
                throw InvalidParameters();
            hinge = new HingeParameters(_wristwearHingeMechanism, knuckle, linkLength, pin,
                _wristwearKnuckleCount, opening);
        }

        LockingParameters? clasp = null;
        if (_wristwearHasClasp)
        {
            if (!ReadWristwearNumber(_wristwearClaspLength, "clasp length", out var claspLength) ||
                !ReadWristwearNumber(_wristwearClaspWidth, "clasp width", out var claspWidth))
                throw InvalidParameters();
            clasp = new LockingParameters(_wristwearClaspMechanism, claspLength, claspWidth, 2d);
        }

        // BraceletSizing takes (length, fit allowance, width). The wrist circumference is derived there, so the
        // UI never gets to send a wrist measurement that contradicts the length and the allowance.
        var sizing = new BraceletSizing(length, ease, width);
        return new BraceletConfiguration(_braceletStyle, sizing, linkLength, linkWidth, linkThickness, pitch,
            _braceletRows, _braceletStoneCount, _braceletStoneCount > 0 ? 2.5d : 0d, clasp, hinge, bead);
    }

    private static DomainValidationException InvalidParameters() =>
        new("One of the parameters is not a number.", "parameters");

    /// <summary>Reads a number, or throws so the caller can report which field failed.</summary>
    private bool ReadWristwearNumber(string text, string field, out double value)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
        _wristwearPreview = null;
        WristwearReadout = "Correct the highlighted parameter to preview the wristwear.";
        WristwearValidation = $"The {field} is not a number.";
        RaisePropertyChanged(nameof(WristwearPreviewParts));
        GenerateWristwearCommand.RaiseCanExecuteChanged();
        return false;
    }

    private string BuildWristwearDisplayName()
    {
        var suffix = WristwearIsBangle ? $"{_bangleStyle} bangle"
            : WristwearIsKada ? $"{_kadaStyle} kada"
            : $"{_braceletStyle} bracelet";
        return string.IsNullOrWhiteSpace(_wristwearDesignName) ? suffix : $"{_wristwearDesignName} - {suffix}";
    }

    private string BuildWristwearReadout(WristwearComponent component, WristwearGenerationResult? geometry)
    {
        if (geometry is null)
            return "The engine rejected these parameters; the last valid geometry is preserved.";
        var builder = new System.Text.StringBuilder();
        builder.Append(geometry.Summary).Append(" - ");
        builder.Append($"{geometry.MetalVolumeCubicMillimeters:0.000} mm3 of metal");
        if (geometry.VoidVolumeCubicMillimeters > 0d)
            builder.Append($", {geometry.VoidVolumeCubicMillimeters:0.000} mm3 of cavity removed");
        builder.Append('.');

        switch (component.Configuration)
        {
            case BangleConfiguration bangle:
                builder.Append($" Inner circumference {bangle.InnerCircumferenceMillimeters:0.00} mm.");
                if (bangle.Style == BangleStyle.Oval)
                    builder.Append($" Oval {bangle.Dimensions.InnerDiameterMillimeters:0.0} x " +
                                   $"{bangle.Dimensions.InnerDiameterMillimeters * bangle.Dimensions.OvalRatio:0.0} mm " +
                                   "- it passes over the hand at its narrow axis.");
                break;
            case KadaConfiguration kada:
                if (kada.IsHollow)
                    builder.Append($" Hollow with a {kada.WallThicknessMillimeters:0.00} mm wall; the cavity is " +
                                   "subtracted from the metal, not counted as weight.");
                if (kada.StoneCount > 0)
                    builder.Append($" {kada.StoneCount} stone seat(s) are placed by the setting engine.");
                break;
            case BraceletConfiguration bracelet:
                if (bracelet.IsRepeated)
                {
                    var units = bracelet.ResolvedUnitCount();
                    builder.Append($" {units} unit(s) at a {bracelet.EffectivePitch:0.00} mm pitch");
                    if (bracelet.Style == BraceletStyle.MultiRow)
                        builder.Append($" in {bracelet.RowsResolved} row(s)");
                    builder.Append('.');
                }
                if (bracelet.Style == BraceletStyle.Cuff)
                    builder.Append(" An open cuff, so it has no link count.");
                break;
        }
        return builder.ToString();
    }

    /// <summary>
    /// The fit line: wrist, finished length, ease. Printed as three labelled numbers so they are never confused,
    /// and it names the rule that produced the wrist figure.
    /// </summary>
    private string BuildWristwearFitLine(WristwearComponent component)
    {
        switch (component.Configuration)
        {
            case BraceletConfiguration bracelet:
                var wrist = bracelet.Sizing.WristCircumferenceMillimeters;
                var finished = bracelet.Sizing.LengthMillimeters;
                return $"Wrist {wrist:0.0} mm (derived as finished {finished:0.0} mm minus " +
                       $"{bracelet.Sizing.FitAllowanceMillimeters:0.0} mm allowance); " +
                       $"ease {finished - wrist:+0.0;-0.0;0.0} mm.";
            case BangleConfiguration bangle:
                return $"Inner circumference {bangle.InnerCircumferenceMillimeters:0.0} mm " +
                       $"(inner diameter {bangle.Dimensions.InnerDiameterMillimeters:0.0} mm). A solid bangle is " +
                       "sized to pass over the hand, not around the wrist; those are different measurements.";
            case KadaConfiguration kada:
                return $"Inner circumference {kada.Dimensions.InnerCircumferenceMillimeters:0.0} mm " +
                       $"(inner diameter {kada.Dimensions.InnerDiameterMillimeters:0.0} mm). A kada is sized to " +
                       "pass over the hand.";
            default:
                return string.Empty;
        }
    }

    private string BuildWristwearValidation(WristwearGenerationResult? geometry,
        WristwearSizingReport? sizing, string? parameterError)
    {
        if (!string.IsNullOrWhiteSpace(parameterError)) return parameterError!;
        var parts = new List<string>();
        if (sizing is not null && sizing.Findings.Count > 0)
        {
            var blocking = sizing.Findings.FirstOrDefault(f => f.Severity == GeometryValidationSeverity.Error);
            var warning = sizing.Findings.FirstOrDefault(f => f.Severity == GeometryValidationSeverity.Warning);
            if (blocking is not null) parts.Add($"Blocked: {blocking.Code} - {blocking.Message}");
            else if (warning is not null) parts.Add($"Warning: {warning.Code} - {warning.Message}");
        }
        if (geometry is not null && !geometry.Succeeded)
        {
            var failure = geometry.Issues.FirstOrDefault(i => i.Severity == GeometryValidationSeverity.Error);
            if (failure is not null) parts.Add($"Geometry blocked: {failure.Code} - {failure.Message}");
        }
        if (parts.Count == 0)
            return sizing is { HasWarnings: false } && geometry is { IsValid: true }
                ? "All geometric and sizing checks passed for this configuration. Fit is a measurement against " +
                  "rules, not a comfort guarantee."
                : string.Empty;

        // Fit and geometry say nothing about comfort, durability or safety, and a screen that shows a green tick
        // without that sentence invites the reader to conclude otherwise.
        parts.Add("Fit and geometry checks are measurements against rules; they are not a comfort, durability or " +
                  "safety guarantee.");
        return string.Join(" ", parts);
    }

    /// <summary>Shows the instancing and repeated-unit budget so the cost of a long bracelet is visible.</summary>
    private string BuildWristwearStaging(WristwearComponent component, WristwearGenerationResult? geometry)
    {
        if (geometry is not { IsValid: true }) return string.Empty;
        if (component.Configuration is not BraceletConfiguration bracelet || !bracelet.IsRepeated)
            return string.Empty;
        var instanced = new BraceletGenerator().GenerateInstanced(component);
        if (!instanced.Succeeded) return string.Empty;
        return $"{instanced.Placements.Count} placement(s) of {instanced.SourceParts.Count} source part(s). " +
               $"Instancing removes {instanced.InstancingSavingPercent:0.0}% of the duplicated triangles " +
               $"({instanced.SourceTriangleCount:N0} source vs {instanced.MaterialisedTriangleCount:N0} materialised).";
    }

    private void NewWristwearDesign()
    {
        _wristwearDesignId = Guid.NewGuid().ToString("D");
        _wristwearStagingId = Guid.NewGuid().ToString("N");
        _wristwearDesignName = "New wristwear design";
        _wristwearDesign = WristwearDesign.Create(_wristwearDesignName, _wristwearCategory);
        WristwearApprovalConfirmed = false;
        WristwearLastResult = "Started a new wristwear design.";
        RefreshWristwearPreview();
    }

    // ---- generation --------------------------------------------------------------------------------

    private bool CanGenerateWristwear() =>
        IsRhinoConnected && _wristwearApprovalConfirmed && _wristwearPreview is { IsValid: true } &&
        _wristwearPreviewComponent is not null;

    private async Task GenerateWristwearAsync(CancellationToken cancellationToken)
    {
        if (_wristwearPreviewComponent is null || _wristwearPreview is null || !_wristwearPreview.IsValid)
        {
            WristwearLastResult = "No valid wristwear preview exists; nothing was sent to Rhino.";
            return;
        }
        if (!Guid.TryParse(_wristwearDesignId, out _) || !Guid.TryParse(_wristwearPreviewComponent.ComponentId, out _))
        {
            WristwearLastResult = "Design and component identifiers must be GUIDs before generating in Rhino.";
            return;
        }

        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
        {
            WristwearLastResult = "No active Rhino document is available. Open a document and refresh.";
            return;
        }

        var mechanics = _wristwearPreviewComponent.Configuration is HingeParameters or LockingParameters ||
                        _wristwearHasHinge || _wristwearHasClasp;
        var confirmation =
            $"Generate '{_wristwearPreviewComponent.DisplayName}' in Rhino document '{document.Name}' " +
            $"(revision {document.Revision}).\n\n" +
            $"Design {_wristwearDesignId}\nComponent {_wristwearPreviewComponent.ComponentId}\n" +
            $"{_wristwearPreview.Parts.Count} solid part(s), " +
            $"{_wristwearPreview.MetalVolumeCubicMillimeters:0.000} mm3 metal\n" +
            (_wristwearPreview.VoidVolumeCubicMillimeters > 0d
                ? $"A cavity of {_wristwearPreview.VoidVolumeCubicMillimeters:0.000} mm3 is subtracted from that " +
                  "metal.\n"
                : string.Empty) +
            (mechanics
                ? "Hinge and clasp geometry is a geometric model. It is not a mechanical performance " +
                  "certification and makes no strength, fatigue or safety claim.\n"
                : string.Empty) +
            "Rhino replaces only the managed wristwear geometry after every part passes closure and validity " +
            "validation. Continue?";
        var confirmed = await _userInteraction
            .ConfirmAsync("Generate wristwear in Rhino", confirmation, cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            WristwearLastResult = "Wristwear generation canceled. No Rhino operation was sent.";
            return;
        }

        var approvalId = CreateWristwearApprovalId();
        await WriteWristwearAuditAsync("wristwear.approved", cancellationToken).ConfigureAwait(true);
        WristwearLastResult = "Generating wristwear geometry in Rhino 8...";

        var request = WristwearModellingRequest.For(WristwearModellingOperation.Generate,
            _wristwearPreviewComponent, approvalId, document.DocumentId, _wristwearDesignId, document.Revision);
        WristwearModellingResult outcome;
        try
        {
            outcome = await _wristwearHost.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            WristwearLastResult = "Wristwear generation was canceled. Rhino may hold a partial update; inspect the " +
                                  "document before retrying.";
            throw;
        }

        if (outcome.Succeeded)
        {
            _wristwearDesign = _wristwearDesign.Add(_wristwearPreviewComponent, "wristwear.generated");
            WristwearHistory = BuildWristwearHistory();
            WristwearApprovalConfirmed = false;
            WristwearLastResult = $"Wristwear generated: {outcome.Objects.Count} object(s) in document " +
                                  $"'{document.Name}'.";
            await WriteWristwearAuditAsync("wristwear.completed", cancellationToken).ConfigureAwait(true);
        }
        else if (outcome.IsShowingPreviousGeometry)
        {
            // The old geometry is still in Rhino. Saying "failed" without saying "and nothing changed" invites a
            // user to delete what they can still see.
            WristwearLastResult = $"Regeneration failed ({outcome.FailureCode}). The previous geometry " +
                                  $"({outcome.RecoveredFromVersion}) is still in the document and unchanged: " +
                                  (outcome.Issues.FirstOrDefault()?.Message ?? "inspect the Rhino document.");
            await WriteWristwearAuditAsync("wristwear.failed_recovered", cancellationToken).ConfigureAwait(true);
        }
        else
        {
            WristwearLastResult = $"Wristwear generation failed ({outcome.FailureCode}): " +
                                  (outcome.Issues.FirstOrDefault()?.Message ??
                                   "inspect the Rhino document before retrying.");
            await WriteWristwearAuditAsync("wristwear.failed", cancellationToken).ConfigureAwait(true);
        }
        RefreshWristwearPreview();
    }

    private async Task WriteWristwearAuditAsync(string action, CancellationToken cancellationToken)
    {
        try
        {
            await _wristwearAuditLog.WriteAsync(
                new AuditEvent(Guid.NewGuid().ToString("N"), "local-customer", action, "Wristwear",
                    _wristwearPreviewComponent?.ComponentId ?? _wristwearStagingId, _wristwearDesignId,
                    DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Could not persist the {Action} wristwear audit event.", action);
        }
    }

    private string BuildWristwearHistory()
    {
        var history = _wristwearDesign.History;
        if (history.Count == 0) return "No wristwear has been created in this session.";
        return string.Join(Environment.NewLine, history.Skip(Math.Max(0, history.Count - 10)).Select(entry =>
            $"{entry.Sequence:000} {entry.OccurredAt:HH:mm:ss} {entry.Kind}: {entry.Description}"));
    }

    private static string CreateWristwearApprovalId()
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = System.Text.Encoding.UTF8.GetBytes(
            $"JJ-JEWEL-CAD|wristwear-approval|{Guid.NewGuid():N}|{DateTime.UtcNow.Ticks}");
        var hash = sha.ComputeHash(bytes);
        var builder = new System.Text.StringBuilder(hash.Length * 2);
        foreach (var value in hash) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }
}
