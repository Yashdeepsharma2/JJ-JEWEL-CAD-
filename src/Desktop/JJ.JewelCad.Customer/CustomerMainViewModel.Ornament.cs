using System.Collections.ObjectModel;
using System.Globalization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// Earring, pendant and necklace workspaces. One shared ornament engine drives three panels: every control edits a real
/// parameter, the engine previews genuine geometry locally (so a design is visible without Rhino), and only an explicit
/// approve-then-generate flow reaches the live document. The readouts report what the engine actually computed — part
/// counts, metal volume and instance counts — never a decorative placeholder.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private IOrnamentModellingService _ornamentHost = null!;
    private OrnamentDesignService _ornamentDesign = null!;
    private OrnamentTemplateLibrary _ornamentTemplates = null!;
    private IAuditLog _ornamentAuditLog = null!;

    private string _ornamentDesignId = Guid.NewGuid().ToString("D");
    private string _ornamentCategoryName = "Earring";
    private string _ornamentDesignName = "New ornament design";

    // ---- earring state
    private EarringStyle _earringStyle = EarringStyle.Stud;
    private EarringBackStyle _earringBack = EarringBackStyle.PushBack;
    private string _earringWidth = "12";
    private string _earringHeight = "18";
    private string _earringThickness = "1.2";
    private string _earringWall = "0.8";
    private string _earringProfileRadius = "0.4";
    private int _earringStoneCount = 1;
    private string _earringStoneDiameter = "4.5";
    private string _earringPostLength = "10.5";
    private string _earringHoopDiameter = "22";
    private bool _earringPair = true;

    // ---- pendant state
    private PendantStyle _pendantStyle = PendantStyle.Solitaire;
    private string _pendantWidth = "16";
    private string _pendantHeight = "22";
    private string _pendantThickness = "1.4";
    private string _pendantWall = "0.9";
    private string _pendantProfileRadius = "0.5";
    private int _pendantStoneCount = 1;
    private string _pendantStoneDiameter = "5";
    private bool _pendantHollow;
    private string _pendantCavityDepth = "1.2";
    private string _pendantBailInner = "4";
    private string _pendantBailWire = "0.9";
    private bool _pendantRaisedBezel = true;
    private string _pendantText = "A";

    // ---- necklace state
    private NecklaceStyle _necklaceStyle = NecklaceStyle.Cable;
    private string _necklaceLength = "450";
    private string _necklaceLinkLength = "4";
    private string _necklaceLinkWidth = "2.6";
    private string _necklaceLinkThickness = "0.8";
    private string _necklaceLinkPitch = "3";
    private int _necklaceFigaroRepeat = 4;
    private bool _necklaceAddClasp = true;
    private ClaspStyle _necklaceClasp = ClaspStyle.SpringRing;
    private int _necklaceBeadCount = 72;
    private string _necklaceBeadDiameter = "6";

    // ---- shared preview/result state
    private OrnamentComponent? _ornamentPreviewComponent;
    private OrnamentGenerationResult? _ornamentPreview;
    private string _ornamentReadout = "Set the parameters and preview to see real geometry.";
    private string _ornamentValidation = string.Empty;
    private string _ornamentLastResult = "No ornament has been generated in this session.";
    private string _ornamentHistory = "No ornament has been created in this session.";
    private bool _ornamentApprovalConfirmed;
    private OrnamentTemplateSummary? _selectedOrnamentTemplate;
    private string _ornamentStaging = string.Empty;

    public ObservableCollection<OrnamentTemplateSummary> OrnamentTemplates { get; } = new();
    public ObservableCollection<EarringStyle> EarringStyles { get; } = new();
    public ObservableCollection<EarringBackStyle> EarringBacks { get; } = new();
    public ObservableCollection<PendantStyle> PendantStyles { get; } = new();
    public ObservableCollection<NecklaceStyle> NecklaceStyles { get; } = new();
    public ObservableCollection<ClaspStyle> NecklaceClasps { get; } = new();
    public ObservableCollection<string> OrnamentWorkspaces { get; } = new() { "Earring", "Pendant", "Necklace" };

    public RelayCommand RefreshOrnamentPreviewCommand { get; private set; } = null!;
    public RelayCommand LoadOrnamentTemplateCommand { get; private set; } = null!;
    public RelayCommand SaveOrnamentTemplateCommand { get; private set; } = null!;
    public RelayCommand NewOrnamentDesignCommand { get; private set; } = null!;
    public AsyncRelayCommand GenerateOrnamentCommand { get; private set; } = null!;

    private void InitializeOrnament(IOrnamentModellingService host, OrnamentDesignService design,
        OrnamentTemplateLibrary templates, IAuditLog auditLog)
    {
        _ornamentHost = host ?? throw new ArgumentNullException(nameof(host));
        _ornamentDesign = design ?? throw new ArgumentNullException(nameof(design));
        _ornamentTemplates = templates ?? throw new ArgumentNullException(nameof(templates));
        _ornamentAuditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));

        foreach (var style in Enum.GetValues<EarringStyle>()) EarringStyles.Add(style);
        foreach (var back in Enum.GetValues<EarringBackStyle>()) EarringBacks.Add(back);
        foreach (var style in Enum.GetValues<PendantStyle>()) PendantStyles.Add(style);
        foreach (var style in Enum.GetValues<NecklaceStyle>()) NecklaceStyles.Add(style);
        foreach (var clasp in Enum.GetValues<ClaspStyle>()) NecklaceClasps.Add(clasp);

        RefreshOrnamentTemplateList();
        RefreshOrnamentPreviewCommand = new RelayCommand(RefreshOrnamentPreview);
        LoadOrnamentTemplateCommand = new RelayCommand(LoadOrnamentTemplate);
        SaveOrnamentTemplateCommand = new RelayCommand(SaveOrnamentTemplate);
        NewOrnamentDesignCommand = new RelayCommand(NewOrnamentDesign);
        GenerateOrnamentCommand = new AsyncRelayCommand(GenerateOrnamentAsync, CanGenerateOrnament);
        RefreshOrnamentPreview();
    }

    // ---- category and template selection -----------------------------------------------------------

    public string OrnamentCategoryName
    {
        get => _ornamentCategoryName;
        set
        {
            if (!SetProperty(ref _ornamentCategoryName, value)) return;
            RaisePropertyChanged(nameof(OrnamentIsEarring));
            RaisePropertyChanged(nameof(OrnamentIsPendant));
            RaisePropertyChanged(nameof(OrnamentIsNecklace));
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentTemplateList();
            RefreshOrnamentPreview();
        }
    }

    public bool OrnamentIsEarring => string.Equals(_ornamentCategoryName, "Earring", StringComparison.Ordinal);
    public bool OrnamentIsPendant => string.Equals(_ornamentCategoryName, "Pendant", StringComparison.Ordinal);
    public bool OrnamentIsNecklace => string.Equals(_ornamentCategoryName, "Necklace", StringComparison.Ordinal);

    public string OrnamentDesignName
    {
        get => _ornamentDesignName;
        set => SetProperty(ref _ornamentDesignName, value);
    }

    public OrnamentTemplateSummary? SelectedOrnamentTemplate
    {
        get => _selectedOrnamentTemplate;
        set
        {
            if (!SetProperty(ref _selectedOrnamentTemplate, value)) return;
            LoadOrnamentTemplateCommand.RaiseCanExecuteChanged();
        }
    }

    // ---- earring parameters ------------------------------------------------------------------------

    public EarringStyle EarringStyleValue
    {
        get => _earringStyle;
        set
        {
            if (!SetProperty(ref _earringStyle, value)) return;
            RaisePropertyChanged(nameof(EarringUsesHoopDiameter));
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }

    public bool EarringUsesHoopDiameter => _earringStyle is EarringStyle.Hoop or EarringStyle.Huggie or EarringStyle.EarCuff;

    public EarringBackStyle EarringBack
    {
        get => _earringBack;
        set { if (SetProperty(ref _earringBack, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    public string EarringWidth
    {
        get => _earringWidth;
        set
        {
            if (!SetProperty(ref _earringWidth, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string EarringHeight
    {
        get => _earringHeight;
        set
        {
            if (!SetProperty(ref _earringHeight, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string EarringThickness
    {
        get => _earringThickness;
        set
        {
            if (!SetProperty(ref _earringThickness, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string EarringWall
    {
        get => _earringWall;
        set
        {
            if (!SetProperty(ref _earringWall, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string EarringProfileRadius
    {
        get => _earringProfileRadius;
        set
        {
            if (!SetProperty(ref _earringProfileRadius, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string EarringStoneDiameter
    {
        get => _earringStoneDiameter;
        set
        {
            if (!SetProperty(ref _earringStoneDiameter, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string EarringPostLength
    {
        get => _earringPostLength;
        set
        {
            if (!SetProperty(ref _earringPostLength, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string EarringHoopDiameter
    {
        get => _earringHoopDiameter;
        set
        {
            if (!SetProperty(ref _earringHoopDiameter, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }

    public int EarringStoneCount
    {
        get => _earringStoneCount;
        set { if (SetProperty(ref _earringStoneCount, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    /// <summary>When true the preview builds both halves of the pair and verifies they mirror exactly.</summary>
    public bool EarringPair
    {
        get => _earringPair;
        set { if (SetProperty(ref _earringPair, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    // ---- pendant parameters ------------------------------------------------------------------------

    public PendantStyle PendantStyleValue
    {
        get => _pendantStyle;
        set
        {
            if (!SetProperty(ref _pendantStyle, value)) return;
            var isLocket = value is PendantStyle.PhotoLocket or PendantStyle.HeartLocket;
            if (isLocket && !_pendantHollow)
            {
                _pendantHollow = true;
                RaisePropertyChanged(nameof(PendantHollow));
            }
            RaisePropertyChanged(nameof(PendantIsLocket));
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }

    public bool PendantIsLocket => _pendantStyle is PendantStyle.PhotoLocket or PendantStyle.HeartLocket;

    /// <summary>
    /// The locket flag is the recessed face. A locket is by definition hollow, so a locket always reports both; this
    /// keeps the preview honest instead of letting the two flags disagree.
    /// </summary>
    public bool PendantRecessedCentre => PendantIsLocket;

    public string PendantWidth
    {
        get => _pendantWidth;
        set
        {
            if (!SetProperty(ref _pendantWidth, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantHeight
    {
        get => _pendantHeight;
        set
        {
            if (!SetProperty(ref _pendantHeight, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantThickness
    {
        get => _pendantThickness;
        set
        {
            if (!SetProperty(ref _pendantThickness, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantWall
    {
        get => _pendantWall;
        set
        {
            if (!SetProperty(ref _pendantWall, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantProfileRadius
    {
        get => _pendantProfileRadius;
        set
        {
            if (!SetProperty(ref _pendantProfileRadius, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantStoneDiameter
    {
        get => _pendantStoneDiameter;
        set
        {
            if (!SetProperty(ref _pendantStoneDiameter, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantCavityDepth
    {
        get => _pendantCavityDepth;
        set
        {
            if (!SetProperty(ref _pendantCavityDepth, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantBailInner
    {
        get => _pendantBailInner;
        set
        {
            if (!SetProperty(ref _pendantBailInner, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string PendantBailWire
    {
        get => _pendantBailWire;
        set
        {
            if (!SetProperty(ref _pendantBailWire, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }

    public int PendantStoneCount
    {
        get => _pendantStoneCount;
        set { if (SetProperty(ref _pendantStoneCount, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    public bool PendantHollow
    {
        get => _pendantHollow;
        set { if (SetProperty(ref _pendantHollow, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    public bool PendantRaisedBezel
    {
        get => _pendantRaisedBezel;
        set { if (SetProperty(ref _pendantRaisedBezel, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    public string PendantText
    {
        get => _pendantText;
        set { if (SetProperty(ref _pendantText, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    // ---- necklace parameters -----------------------------------------------------------------------

    public NecklaceStyle NecklaceStyleValue
    {
        get => _necklaceStyle;
        set
        {
            if (!SetProperty(ref _necklaceStyle, value)) return;
            RaisePropertyChanged(nameof(NecklaceUsesBeads));
            RaisePropertyChanged(nameof(NecklaceUsesFigaroRepeat));
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }

    public bool NecklaceUsesBeads => _necklaceStyle == NecklaceStyle.BeadNecklace;
    public bool NecklaceUsesFigaroRepeat => _necklaceStyle == NecklaceStyle.Figaro;

    public string NecklaceLength
    {
        get => _necklaceLength;
        set
        {
            if (!SetProperty(ref _necklaceLength, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string NecklaceLinkLength
    {
        get => _necklaceLinkLength;
        set
        {
            if (!SetProperty(ref _necklaceLinkLength, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string NecklaceLinkWidth
    {
        get => _necklaceLinkWidth;
        set
        {
            if (!SetProperty(ref _necklaceLinkWidth, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string NecklaceLinkThickness
    {
        get => _necklaceLinkThickness;
        set
        {
            if (!SetProperty(ref _necklaceLinkThickness, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string NecklaceLinkPitch
    {
        get => _necklaceLinkPitch;
        set
        {
            if (!SetProperty(ref _necklaceLinkPitch, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }
    public string NecklaceBeadDiameter
    {
        get => _necklaceBeadDiameter;
        set
        {
            if (!SetProperty(ref _necklaceBeadDiameter, value)) return;
            OrnamentApprovalConfirmed = false;
            RefreshOrnamentPreview();
        }
    }

    public int NecklaceBeadCount
    {
        get => _necklaceBeadCount;
        set { if (SetProperty(ref _necklaceBeadCount, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    public int NecklaceFigaroRepeat
    {
        get => _necklaceFigaroRepeat;
        set { if (SetProperty(ref _necklaceFigaroRepeat, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    public bool NecklaceAddClasp
    {
        get => _necklaceAddClasp;
        set { if (SetProperty(ref _necklaceAddClasp, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    public ClaspStyle NecklaceClasp
    {
        get => _necklaceClasp;
        set { if (SetProperty(ref _necklaceClasp, value)) { OrnamentApprovalConfirmed = false; RefreshOrnamentPreview(); } }
    }

    // ---- shared readouts ---------------------------------------------------------------------------

    public string OrnamentReadout { get => _ornamentReadout; private set => SetProperty(ref _ornamentReadout, value); }
    public string OrnamentValidation { get => _ornamentValidation; private set => SetProperty(ref _ornamentValidation, value); }
    public string OrnamentLastResult { get => _ornamentLastResult; private set => SetProperty(ref _ornamentLastResult, value); }
    public string OrnamentHistory { get => _ornamentHistory; private set => SetProperty(ref _ornamentHistory, value); }
    public string OrnamentStaging { get => _ornamentStaging; private set => SetProperty(ref _ornamentStaging, value); }

    public bool OrnamentApprovalConfirmed
    {
        get => _ornamentApprovalConfirmed;
        set
        {
            if (!SetProperty(ref _ornamentApprovalConfirmed, value)) return;
            GenerateOrnamentCommand.RaiseCanExecuteChanged();
        }
    }

    public string OrnamentPreviewParts =>
        _ornamentPreview is null ? string.Empty : $"{_ornamentPreview.Parts.Count} solid part(s)";

    // ---- preview -----------------------------------------------------------------------------------

    /// <summary>Builds the component from the current controls and previews it with the real engine.</summary>
    private void RefreshOrnamentPreview()
    {
        if (_ornamentDesign is null) return;

        if (!TryBuildOrnamentComponent(out var component, out var error) || component is null)
        {
            _ornamentPreview = null;
            _ornamentPreviewComponent = null;
            OrnamentReadout = "Set valid parameters to preview the ornament geometry.";
            OrnamentValidation = error ?? "The ornament parameters are invalid.";
            RaisePropertyChanged(nameof(OrnamentPreviewParts));
            GenerateOrnamentCommand.RaiseCanExecuteChanged();
            return;
        }

        var outcome = _ornamentDesign.Preview(component);
        _ornamentPreviewComponent = component;
        _ornamentPreview = outcome.Geometry;
        OrnamentReadout = BuildOrnamentReadout(component, outcome.Geometry);
        OrnamentValidation = BuildOrnamentValidation(outcome.Geometry, outcome.Issues, error);
        if (component.Configuration is NecklaceConfiguration && outcome.Geometry is { IsValid: true })
            OrnamentStaging = BuildNecklaceStaging(component, outcome.Geometry);
        else
            OrnamentStaging = string.Empty;
        RaisePropertyChanged(nameof(OrnamentPreviewParts));
        GenerateOrnamentCommand.RaiseCanExecuteChanged();
    }

    private bool TryBuildOrnamentComponent(out OrnamentComponent? component, out string? error)
    {
        component = null;
        error = null;
        try
        {
            if (!TryDimensions(out var dimensions, out error)) return false;
            IOrnamentConfiguration configuration;
            OrnamentComponentRole role;
            OrnamentSide side = OrnamentSide.Left;

            if (OrnamentIsEarring)
            {
                if (!ReadNumber(_earringStoneDiameter, "stone diameter", out var stone) ||
                    !ReadNumber(_earringPostLength, "post length", out var post) ||
                    !ReadNumber(_earringHoopDiameter, "hoop diameter", out var hoop)) return false;
                configuration = new EarringConfiguration(_earringStyle, dimensions, _earringBack,
                    EarringPair ? OrnamentSide.Left : OrnamentSide.Centre, _earringStoneCount, stone,
                    _earringStyle is EarringStyle.Drop or EarringStyle.Dangle or EarringStyle.Chandelier,
                    _earringStyle is EarringStyle.Dangle or EarringStyle.Jhumka or EarringStyle.Chandelier, post, hoop);
                role = OrnamentComponentRole.Body;
            }
            else if (OrnamentIsPendant)
            {
                if (!ReadNumber(_pendantStoneDiameter, "stone diameter", out var stone) ||
                    !ReadNumber(_pendantCavityDepth, "cavity depth", out var cavity) ||
                    !ReadNumber(_pendantBailInner, "bail bore", out var bailInner) ||
                    !ReadNumber(_pendantBailWire, "bail wire", out var bailWire)) return false;
                configuration = new PendantConfiguration(_pendantStyle, dimensions, _pendantStoneCount, stone,
                    _pendantHollow, cavity, bailInner, bailWire, _pendantRaisedBezel, PendantRecessedCentre, _pendantText);
                role = OrnamentComponentRole.Body;
                side = OrnamentSide.Centre;
            }
            else
            {
                if (!ReadNumber(_necklaceLength, "length", out var length) ||
                    !ReadNumber(_necklaceLinkLength, "link length", out var linkLength) ||
                    !ReadNumber(_necklaceLinkWidth, "link width", out var linkWidth) ||
                    !ReadNumber(_necklaceLinkThickness, "link thickness", out var linkThickness) ||
                    !ReadNumber(_necklaceLinkPitch, "link pitch", out var linkPitch) ||
                    !ReadNumber(_necklaceBeadDiameter, "bead diameter", out var beadDiameter)) return false;
                configuration = new NecklaceConfiguration(_necklaceStyle, length, linkLength, linkWidth, linkThickness,
                    linkPitch, _necklaceFigaroRepeat, _necklaceAddClasp, _necklaceClasp, false, _necklaceBeadCount,
                    beadDiameter);
                role = OrnamentComponentRole.Link;
                side = OrnamentSide.Centre;
            }

            component = new OrnamentComponent(_ornamentStagingId, BuildOrnamentDisplayName(), role, side, configuration);
            return true;
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private bool TryDimensions(out OrnamentDimensions dimensions, out string? error)
    {
        dimensions = OrnamentDimensions.Default(OrnamentIsPendant ? OrnamentCategory.Pendant
            : OrnamentIsNecklace ? OrnamentCategory.Necklace : OrnamentCategory.Earring);
        error = null;
        string width, height, thickness, wall, profile;
        if (OrnamentIsEarring)
        {
            width = _earringWidth; height = _earringHeight; thickness = _earringThickness;
            wall = _earringWall; profile = _earringProfileRadius;
        }
        else if (OrnamentIsPendant)
        {
            width = _pendantWidth; height = _pendantHeight; thickness = _pendantThickness;
            wall = _pendantWall; profile = _pendantProfileRadius;
        }
        else
        {
            width = _necklaceLinkLength; height = _necklaceLinkWidth; thickness = _necklaceLinkThickness;
            wall = _necklaceLinkThickness; profile = "0";
        }
        if (!ReadNumber(width, "width", out var w) || !ReadNumber(height, "height", out var h) ||
            !ReadNumber(thickness, "thickness", out var t) || !ReadNumber(wall, "wall", out var wl) ||
            !ReadNumber(profile, "profile radius", out var pr)) return false;
        dimensions = new OrnamentDimensions(w, h, t, wl, pr);
        return true;
    }

    private bool ReadNumber(string text, string field, out double value)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            _ornamentPreview = null;
            OrnamentReadout = "Correct the highlighted parameter to preview the ornament.";
            OrnamentValidation = $"The {field} is not a number.";
            RaisePropertyChanged(nameof(OrnamentPreviewParts));
            GenerateOrnamentCommand.RaiseCanExecuteChanged();
            return false;
        }
        return true;
    }

    /// <summary>A stable component id derived from the design so repeated previews do not churn identity.</summary>
    private string _ornamentStagingId = Guid.NewGuid().ToString("N");

    private string BuildOrnamentDisplayName()
    {
        var suffix = OrnamentIsEarring ? $"{_earringStyle} earring"
            : OrnamentIsPendant ? $"{_pendantStyle} pendant"
            : $"{_necklaceStyle} necklace";
        return string.IsNullOrWhiteSpace(_ornamentDesignName) ? suffix : $"{_ornamentDesignName} — {suffix}";
    }

    private string BuildOrnamentReadout(OrnamentComponent component, OrnamentGenerationResult? geometry)
    {
        if (geometry is null)
            return "The engine rejected these parameters; the last valid geometry is preserved.";
        var builder = new System.Text.StringBuilder();
        builder.Append(geometry.Summary).Append(" — ");
        if (component.Configuration is NecklaceConfiguration necklace && geometry.IsValid)
        {
            var links = necklace.ResolvedLinkCount();
            builder.Append($"{links} link(s) at {necklace.LinkPitchMillimeters:0.00} mm pitch, ");
        }
        builder.Append($"metal volume {geometry.MetalVolumeCubicMillimeters:0.000} mm³.");
        if (component.Configuration is EarringConfiguration earring && earring.Style == EarringStyle.EarCuff)
            builder.Append(" Open cuff: no back fitting is modelled.");
        if (component.Configuration is PendantConfiguration { HollowConstruction: true })
            builder.Append(" Hollow construction: the cavity is real, not a dent.");
        return builder.ToString();
    }

    private static string BuildOrnamentValidation(OrnamentGenerationResult? geometry,
        IReadOnlyList<GeometryValidationIssue> issues, string? parameterError)
    {
        if (!string.IsNullOrWhiteSpace(parameterError)) return parameterError!;
        if (issues.Count == 0)
            return geometry is { IsValid: true } ? "All geometric checks passed for this configuration." : string.Empty;

        var errors = issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error);
        var warnings = issues.Count(issue => issue.Severity == GeometryValidationSeverity.Warning);
        // Informational-only diagnostics have neither an error nor a warning to dereference.
        if (errors == 0 && warnings == 0)
            return "No geometric errors or warnings reported. Informational diagnostics remain available; this is not manufacturing certification.";
        var firstError = issues.FirstOrDefault(issue => issue.Severity == GeometryValidationSeverity.Error);
        var firstWarning = issues.FirstOrDefault(issue => issue.Severity == GeometryValidationSeverity.Warning);
        var text = errors > 0 && firstError is not null
            ? $"Blocked: {firstError.Code} — {firstError.Message}"
            : $"Warning: {firstWarning!.Code} — {firstWarning.Message}";
        // Geometric connection checks are not a strength certification; say so wherever a join is being described.
        if (firstError?.Code.StartsWith("ornament.connection", StringComparison.Ordinal) == true ||
            firstWarning?.Code.StartsWith("ornament.connection", StringComparison.Ordinal) == true)
            text += " These are geometric tests only and are not a mechanical strength certification.";
        return text;
    }

    /// <summary>Explains the instancing saving so the chain budget is visible rather than implied.</summary>
    private string BuildNecklaceStaging(OrnamentComponent component, OrnamentGenerationResult geometry)
    {
        var generator = _ornamentDesign.Components.Engine.Generators.OfType<NecklaceGenerator>().FirstOrDefault();
        if (generator is null) return string.Empty;
        var instanced = generator.GenerateInstanced(component);
        if (!instanced.Succeeded) return string.Empty;
        var sourceTriangles = instanced.SourceTriangleCount;
        var materialised = instanced.MaterialisedTriangleCount;
        var ratio = materialised == 0 ? 0d : (1d - (double)sourceTriangles / materialised) * 100d;
        return $"{instanced.Placements.Count} instance(s) of {instanced.SourceParts.Count} source part(s). " +
               $"Instancing removes {ratio:0.0}% of the duplicated vertices ({sourceTriangles:N0} source triangles vs " +
               $"{materialised:N0} materialised).";
    }

    private void RefreshOrnamentTemplateList()
    {
        OrnamentTemplates.Clear();
        var category = OrnamentIsPendant ? OrnamentCategory.Pendant
            : OrnamentIsNecklace ? OrnamentCategory.Necklace
            : OrnamentCategory.Earring;
        foreach (var template in _ornamentTemplates.List(category: category))
            OrnamentTemplates.Add(template);
    }

    private void LoadOrnamentTemplate()
    {
        if (_selectedOrnamentTemplate is null) return;
        try
        {
            var template = _ornamentTemplates.Get(_selectedOrnamentTemplate.TemplateId);
            if (template.Components.Count == 0)
            {
                OrnamentLastResult = $"Template '{template.Name}' has no components to load.";
                return;
            }

            // Only a single-component template can be applied by a workspace that edits one component at a time.
            // Previously this loaded Components[0] and then reported "{Count} component(s)", which told the user a
            // three-part necklace had been loaded when two of its parts had been silently dropped.
            if (template.Components.Count > 1)
            {
                OrnamentLastResult =
                    $"Template '{template.Name}' holds {template.Components.Count} components. This workspace edits one " +
                    $"component at a time, so only the first ({template.Components[0].DisplayName}) can be applied. " +
                    "Nothing was loaded.";
                return;
            }

            OrnamentCategoryName = template.OrnamentCategory.ToString();
            ApplyOrnamentBlueprint(template.Components[0]);
            OrnamentLastResult = $"Loaded template '{template.Name}'.";
        }
        catch (DomainValidationException exception)
        {
            OrnamentLastResult = $"The template could not be loaded: {exception.Message}";
        }
        RefreshOrnamentPreview();
    }

    private void ApplyOrnamentBlueprint(OrnamentComponentBlueprint blueprint)
    {
        var configuration = blueprint.BuildConfiguration();
        var dimensions = configuration.Dimensions;
        switch (configuration)
        {
            case EarringConfiguration earring:
                _earringStyle = earring.Style;
                _earringBack = earring.BackStyle;
                _earringStoneCount = earring.StoneCount;
                _earringStoneDiameter = earring.StoneDiameterMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _earringPostLength = earring.PostLengthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _earringHoopDiameter = earring.HoopDiameterMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _earringWidth = dimensions.WidthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _earringHeight = dimensions.HeightMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _earringThickness = dimensions.ThicknessMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _earringWall = dimensions.WallThicknessMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _earringProfileRadius = dimensions.ProfileRadiusMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                break;
            case PendantConfiguration pendant:
                _pendantStyle = pendant.Style;
                _pendantStoneCount = pendant.StoneCount;
                _pendantStoneDiameter = pendant.StoneDiameterMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantHollow = pendant.HollowConstruction;
                _pendantCavityDepth = pendant.CavityDepthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantBailInner = pendant.BailInnerDiameterMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantBailWire = pendant.BailWireMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantRaisedBezel = pendant.RaisedBezel;
                _pendantText = pendant.InitialText ?? "A";
                _pendantWidth = dimensions.WidthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantHeight = dimensions.HeightMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantThickness = dimensions.ThicknessMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantWall = dimensions.WallThicknessMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _pendantProfileRadius = dimensions.ProfileRadiusMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                break;
            case NecklaceConfiguration necklace:
                _necklaceStyle = necklace.Style;
                _necklaceLength = necklace.LengthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _necklaceLinkLength = necklace.LinkLengthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _necklaceLinkWidth = necklace.LinkWidthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _necklaceLinkThickness = necklace.LinkThicknessMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _necklaceLinkPitch = necklace.LinkPitchMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                _necklaceFigaroRepeat = necklace.FigureEightRepeat;
                _necklaceAddClasp = necklace.AddClasp;
                _necklaceClasp = necklace.Clasp;
                _necklaceBeadCount = necklace.BeadCount;
                _necklaceBeadDiameter = necklace.BeadDiameterMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
                break;
        }
        RaisePropertyChanged(nameof(EarringStyleValue));
        RaisePropertyChanged(nameof(EarringBack));
        RaisePropertyChanged(nameof(EarringStoneCount));
        RaisePropertyChanged(nameof(PendantStyleValue));
        RaisePropertyChanged(nameof(PendantHollow));
        RaisePropertyChanged(nameof(NecklaceStyleValue));
        RaisePropertyChanged(nameof(NecklaceAddClasp));
        RaisePropertyChanged(nameof(NecklaceUsesBeads));
        OrnamentApprovalConfirmed = false;
    }

    private void SaveOrnamentTemplate()
    {
        if (_ornamentPreviewComponent is null || _ornamentPreview is not { IsValid: true })
        {
            OrnamentLastResult = "A valid ornament preview is required before it can be saved as a template.";
            return;
        }
        try
        {
            var category = OrnamentIsPendant ? OrnamentCategory.Pendant
                : OrnamentIsNecklace ? OrnamentCategory.Necklace
                : OrnamentCategory.Earring;
            var design = OrnamentDesign.Create(OrnamentDesignName, category).Add(_ornamentPreviewComponent);
            var template = OrnamentTemplate.FromDesign(design, OrnamentDesignName, $"{category}s",
                "Saved from the workspace");
            _ornamentTemplates.SaveNew(template);
            RefreshOrnamentTemplateList();
            OrnamentLastResult = $"Saved template '{template.Name}'.";
        }
        catch (DomainValidationException exception)
        {
            OrnamentLastResult = $"The template could not be saved: {exception.Message}";
        }
    }

    private void NewOrnamentDesign()
    {
        _ornamentDesignId = Guid.NewGuid().ToString("D");
        _ornamentStagingId = Guid.NewGuid().ToString("N");
        OrnamentDesignName = "New ornament design";
        OrnamentApprovalConfirmed = false;
        OrnamentLastResult = "Started a new ornament design.";
        RefreshOrnamentPreview();
    }

    // ---- generation --------------------------------------------------------------------------------

    private bool CanGenerateOrnament() =>
        IsRhinoConnected && _ornamentApprovalConfirmed && _ornamentPreview is { IsValid: true } && _ornamentPreviewComponent is not null;

    private async Task GenerateOrnamentAsync(CancellationToken cancellationToken)
    {
        if (_ornamentPreviewComponent is null || _ornamentPreview is null || !_ornamentPreview.IsValid)
        {
            OrnamentLastResult = "No valid ornament preview exists; nothing was sent to Rhino.";
            return;
        }
        if (!Guid.TryParse(_ornamentDesignId, out _) || !Guid.TryParse(_ornamentPreviewComponent.ComponentId, out _))
        {
            OrnamentLastResult = "Design and component identifiers must be GUIDs before generating in Rhino.";
            return;
        }

        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
        {
            OrnamentLastResult = "No active Rhino document is available. Open a document and refresh.";
            return;
        }

        var confirmation =
            $"Generate '{_ornamentPreviewComponent.DisplayName}' in Rhino document '{document.Name}' " +
            $"(revision {document.Revision}).\n\n" +
            $"Design {_ornamentDesignId}\nComponent {_ornamentPreviewComponent.ComponentId}\n" +
            $"{_ornamentPreview.Parts.Count} solid part(s), {_ornamentPreview.MetalVolumeCubicMillimeters:0.000} mm³ metal\n" +
            (EarringPair && OrnamentIsEarring ? "Both left and right earrings of the pair will be generated.\n" : string.Empty) +
            "Rhino replaces only the managed ornament geometry after every part passes closure and validity validation. Continue?";
        var confirmed = await _userInteraction.ConfirmAsync("Generate ornament in Rhino", confirmation, cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            OrnamentLastResult = "Ornament generation canceled. No Rhino operation was sent.";
            return;
        }

        var approvalId = CreateOrnamentApprovalId();
        await WriteOrnamentAuditAsync("ornament.approved", cancellationToken).ConfigureAwait(true);
        OrnamentLastResult = "Generating ornament geometry in Rhino 8…";

        var outcome = await _ornamentDesign.GenerateInRhinoAsync(
            _ornamentPreviewComponent, _ornamentHost, approvalId,
            document.DocumentId, _ornamentDesignId, document.Revision, null, cancellationToken).ConfigureAwait(true);

        if (outcome.Succeeded)
        {
            OrnamentHistory = BuildOrnamentHistory();
            OrnamentApprovalConfirmed = false;
            OrnamentLastResult = $"Ornament generated: {outcome.Geometry?.Parts.Count ?? 0} part(s) in document '{document.Name}'.";
            await WriteOrnamentAuditAsync("ornament.completed", cancellationToken).ConfigureAwait(true);
        }
        else
        {
            var code = outcome.HostResult?.FailureCode ?? outcome.Issues.FirstOrDefault()?.Code ?? "ornament.failed";
            OrnamentLastResult = $"Ornament generation failed ({code}): " +
                                 (outcome.Issues.FirstOrDefault()?.Message ?? "inspect the Rhino document before retrying.");
            await WriteOrnamentAuditAsync("ornament.failed", cancellationToken).ConfigureAwait(true);
        }
        RefreshOrnamentPreview();
    }

    private async Task WriteOrnamentAuditAsync(string action, CancellationToken cancellationToken)
    {
        try
        {
            await _ornamentAuditLog.WriteAsync(
                new AuditEvent(Guid.NewGuid().ToString("N"), "local-customer", action, "Ornament",
                    _ornamentPreviewComponent?.ComponentId ?? _ornamentStagingId, _ornamentDesignId, DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Could not persist the {Action} ornament audit event.", action);
        }
    }

    private string BuildOrnamentHistory()
    {
        var history = _ornamentDesign.Components.History;
        if (history.Count == 0) return "No ornament has been created in this session.";
        return string.Join(Environment.NewLine, history.Skip(Math.Max(0, history.Count - 10)).Select(entry =>
            $"{entry.Sequence:000} {entry.OccurredAt:HH:mm:ss} {entry.Kind}: {entry.Description}"));
    }

    private static string CreateOrnamentApprovalId()
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = System.Text.Encoding.UTF8.GetBytes(
            $"JJ-JEWEL-CAD|ornament-approval|{Guid.NewGuid():N}|{DateTime.UtcNow.Ticks}");
        var hash = sha.ComputeHash(bytes);
        var builder = new System.Text.StringBuilder(hash.Length * 2);
        foreach (var value in hash) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }
}
