using System.Globalization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// Setting Design workspace. Mirrors the gemstone and ring-design workspaces: every control edits a parameter that is
/// validated locally, the setting is previewed by the host-independent engine (so a design is always visible without
/// Rhino), and only an explicit, approve-then-generate flow reaches the live document. Nothing here is a decorative
/// preview: the readout reports the real part count, volumes and stone clearance the engine computed.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private ISettingModellingService _settingHost = null!;
    private SettingDesignService _settingDesign = null!;
    private IAuditLog _settingAuditLog = null!;

    private string _settingDesignId = Guid.NewGuid().ToString("D");
    private string _settingComponentId = Guid.NewGuid().ToString("D");
    private string _settingName = "Four-prong centre setting";
    private SettingCategory _settingCategory = SettingCategory.Prong;
    private ProngStyle _settingProngStyle = ProngStyle.Round;
    private int _settingProngCount = 4;
    private string _settingProngDiameter = "0.80";
    private string _settingProngBaseDiameter = "1.10";
    private string _settingProngHeight = "2.40";
    private string _settingProngAngle = "12";
    private ProngTipShape _settingProngTip = ProngTipShape.Rounded;
    private BezelStyle _settingBezelStyle = BezelStyle.Full;
    private string _settingBezelWall = "0.85";
    private string _settingBezelHeight = "2.40";
    private string _settingBezelArc = "360";
    private ChannelStyle _settingChannelStyle = ChannelStyle.Straight;
    private string _settingChannelWall = "0.90";
    private string _settingChannelWallHeight = "2.20";
    private string _settingChannelSpacing = "0.30";
    private string _settingChannelStoneCount = string.Empty;
    private PaveStyle _settingPaveStyle = PaveStyle.Standard;
    private int _settingPaveRows = 1;
    private int _settingPavePerRow = 5;
    private string _settingPaveBead = "0.35";
    private AdvancedSettingStyle _settingAdvancedStyle = AdvancedSettingStyle.Flush;
    private string _settingSeatDepth = "0.60";
    private string _settingBearingWidth = "0.30";
    private string _settingClearance = "0.05";
    private string _settingTolerance = "0.02";
    private string _settingWallThickness = "0.90";
    private string _settingHeight = "3.20";
    private string _settingBaseThickness = "1.00";

    private SettingGenerationResult? _settingPreview;
    private SettingDefinition? _settingPreviewDefinition;
    private string _settingReadout = "Choose a stone and a setting family to preview real geometry.";
    private string _settingValidationSummary = string.Empty;
    private string _settingLastResult = "No setting operation has run in this session.";
    private string _settingOperationHistory = "No setting has been created in this session.";
    private string _settingSelectedStoneId = string.Empty;
    private bool _settingApprovalConfirmed;
    private bool _settingHasValidStone;

    public IReadOnlyList<SettingCategory> SettingCategoryOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(SettingCategory)).Cast<SettingCategory>().ToArray());

    public IReadOnlyList<ProngStyle> SettingProngStyleOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(ProngStyle)).Cast<ProngStyle>().ToArray());

    public IReadOnlyList<ProngTipShape> SettingProngTipOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(ProngTipShape)).Cast<ProngTipShape>().ToArray());

    public IReadOnlyList<int> SettingProngCountOptions { get; } = Array.AsReadOnly(new[] { 2, 3, 4, 6, 8 });

    public IReadOnlyList<BezelStyle> SettingBezelStyleOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(BezelStyle)).Cast<BezelStyle>().ToArray());

    public IReadOnlyList<ChannelStyle> SettingChannelStyleOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(ChannelStyle)).Cast<ChannelStyle>().ToArray());

    public IReadOnlyList<PaveStyle> SettingPaveStyleOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(PaveStyle)).Cast<PaveStyle>().ToArray());

    public IReadOnlyList<AdvancedSettingStyle> SettingAdvancedStyleOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(AdvancedSettingStyle)).Cast<AdvancedSettingStyle>().ToArray());

    public IReadOnlyList<SettingPart> SettingPreviewParts
    {
        get
        {
            if (_settingPreview is null) return Array.Empty<SettingPart>();
            return _settingPreview.Parts;
        }
    }

    public bool SettingIsProng => _settingCategory == SettingCategory.Prong;
    public bool SettingIsBezel => _settingCategory == SettingCategory.Bezel;
    public bool SettingIsChannel => _settingCategory == SettingCategory.Channel;
    public bool SettingIsPave => _settingCategory == SettingCategory.Pave;
    public bool SettingIsAdvanced => _settingCategory == SettingCategory.Advanced;
    public bool SettingIsTension => _settingCategory == SettingCategory.Advanced && _settingAdvancedStyle == AdvancedSettingStyle.Tension;

    public string SettingDesignId
    {
        get => _settingDesignId;
        set { if (!SetProperty(ref _settingDesignId, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingComponentId
    {
        get => _settingComponentId;
        set { if (!SetProperty(ref _settingComponentId, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingName
    {
        get => _settingName;
        set { if (!SetProperty(ref _settingName, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public SettingCategory SettingCategory
    {
        get => _settingCategory;
        set
        {
            if (!SetProperty(ref _settingCategory, value)) return;
            RaisePropertyChanged(nameof(SettingIsProng));
            RaisePropertyChanged(nameof(SettingIsBezel));
            RaisePropertyChanged(nameof(SettingIsChannel));
            RaisePropertyChanged(nameof(SettingIsPave));
            RaisePropertyChanged(nameof(SettingIsAdvanced));
            RaisePropertyChanged(nameof(SettingIsTension));
            RefreshSettingPreview();
        }
    }

    public ProngStyle SettingProngStyle
    {
        get => _settingProngStyle;
        set { if (!SetProperty(ref _settingProngStyle, value)) return; RefreshSettingPreview(); }
    }

    public int SettingProngCount
    {
        get => _settingProngCount;
        set { if (!SetProperty(ref _settingProngCount, value)) return; RefreshSettingPreview(); }
    }

    public string SettingProngDiameter
    {
        get => _settingProngDiameter;
        set { if (!SetProperty(ref _settingProngDiameter, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingProngBaseDiameter
    {
        get => _settingProngBaseDiameter;
        set { if (!SetProperty(ref _settingProngBaseDiameter, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingProngHeight
    {
        get => _settingProngHeight;
        set { if (!SetProperty(ref _settingProngHeight, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingProngAngle
    {
        get => _settingProngAngle;
        set { if (!SetProperty(ref _settingProngAngle, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public ProngTipShape SettingProngTip
    {
        get => _settingProngTip;
        set { if (!SetProperty(ref _settingProngTip, value)) return; RefreshSettingPreview(); }
    }

    public BezelStyle SettingBezelStyle
    {
        get => _settingBezelStyle;
        set
        {
            if (!SetProperty(ref _settingBezelStyle, value)) return;
            // Half and partial bezels default to their natural arcs; the user can still override the value.
            SettingBezelArc = BezelSettingGenerator.DefaultArcDegrees(value).ToString("0", CultureInfo.InvariantCulture);
        }
    }

    public string SettingBezelWall
    {
        get => _settingBezelWall;
        set { if (!SetProperty(ref _settingBezelWall, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingBezelHeight
    {
        get => _settingBezelHeight;
        set { if (!SetProperty(ref _settingBezelHeight, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingBezelArc
    {
        get => _settingBezelArc;
        set { if (!SetProperty(ref _settingBezelArc, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public ChannelStyle SettingChannelStyle
    {
        get => _settingChannelStyle;
        set { if (!SetProperty(ref _settingChannelStyle, value)) return; RefreshSettingPreview(); }
    }

    public string SettingChannelWall
    {
        get => _settingChannelWall;
        set { if (!SetProperty(ref _settingChannelWall, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingChannelWallHeight
    {
        get => _settingChannelWallHeight;
        set { if (!SetProperty(ref _settingChannelWallHeight, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingChannelStoneCount
    {
        get => _settingChannelStoneCount;
        set { if (!SetProperty(ref _settingChannelStoneCount, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingChannelSpacing
    {
        get => _settingChannelSpacing;
        set { if (!SetProperty(ref _settingChannelSpacing, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public PaveStyle SettingPaveStyle
    {
        get => _settingPaveStyle;
        set { if (!SetProperty(ref _settingPaveStyle, value)) return; RefreshSettingPreview(); }
    }

    public int SettingPaveRows
    {
        get => _settingPaveRows;
        set { if (!SetProperty(ref _settingPaveRows, value)) return; RefreshSettingPreview(); }
    }

    public int SettingPaveStonesPerRow
    {
        get => _settingPavePerRow;
        set { if (!SetProperty(ref _settingPavePerRow, value)) return; RefreshSettingPreview(); }
    }

    public string SettingPaveBead
    {
        get => _settingPaveBead;
        set { if (!SetProperty(ref _settingPaveBead, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public AdvancedSettingStyle SettingAdvancedStyle
    {
        get => _settingAdvancedStyle;
        set
        {
            if (!SetProperty(ref _settingAdvancedStyle, value)) return;
            RaisePropertyChanged(nameof(SettingIsTension));
            RefreshSettingPreview();
        }
    }

    public string SettingSeatDepth
    {
        get => _settingSeatDepth;
        set { if (!SetProperty(ref _settingSeatDepth, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingBearingWidth
    {
        get => _settingBearingWidth;
        set { if (!SetProperty(ref _settingBearingWidth, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingClearance
    {
        get => _settingClearance;
        set { if (!SetProperty(ref _settingClearance, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingTolerance
    {
        get => _settingTolerance;
        set { if (!SetProperty(ref _settingTolerance, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingWallThickness
    {
        get => _settingWallThickness;
        set { if (!SetProperty(ref _settingWallThickness, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingHeight
    {
        get => _settingHeight;
        set { if (!SetProperty(ref _settingHeight, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingBaseThickness
    {
        get => _settingBaseThickness;
        set { if (!SetProperty(ref _settingBaseThickness, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    /// <summary>The gemstone whose real dimensions and outline drive the setting.</summary>
    public string SettingSelectedStoneId
    {
        get => _settingSelectedStoneId;
        set { if (!SetProperty(ref _settingSelectedStoneId, value ?? string.Empty)) return; RefreshSettingPreview(); }
    }

    public string SettingReadout
    {
        get => _settingReadout;
        private set => SetProperty(ref _settingReadout, value);
    }

    public string SettingValidationSummary
    {
        get => _settingValidationSummary;
        private set => SetProperty(ref _settingValidationSummary, value);
    }

    public string SettingLastResult
    {
        get => _settingLastResult;
        private set
        {
            if (!SetProperty(ref _settingLastResult, value)) return;
            Status = value;
        }
    }

    public string SettingOperationHistory
    {
        get => _settingOperationHistory;
        private set => SetProperty(ref _settingOperationHistory, value);
    }

    public bool SettingApprovalConfirmed
    {
        get => _settingApprovalConfirmed;
        set
        {
            if (!SetProperty(ref _settingApprovalConfirmed, value)) return;
            GenerateSettingCommand?.RaiseCanExecuteChanged();
        }
    }

    public RelayCommand NewSettingIdentityCommand { get; private set; } = null!;
    public RelayCommand RefreshSettingPreviewCommand { get; private set; } = null!;
    public AsyncRelayCommand GenerateSettingCommand { get; private set; } = null!;

    private void InitializeSetting(ISettingModellingService settings, IAuditLog auditLog)
    {
        _settingHost = settings;
        _settingAuditLog = auditLog;
        _settingDesign = new SettingDesignService();
        NewSettingIdentityCommand = new RelayCommand(NewSettingIdentity);
        RefreshSettingPreviewCommand = new RelayCommand(RefreshSettingPreview);
        GenerateSettingCommand = new AsyncRelayCommand(GenerateSettingAsync, CanGenerateSetting);
        GenerateSettingCommand.ExecutionFailed += (_, e) =>
            ReportFailure(e.Exception, "Setting generation failed. Inspect Rhino before retrying.");
        RefreshSettingPreview();
    }

    private void NewSettingIdentity()
    {
        SettingDesignId = Guid.NewGuid().ToString("D");
        SettingComponentId = Guid.NewGuid().ToString("D");
        SettingLastResult = "New design and component identifiers generated.";
    }

    /// <summary>Builds the configuration for the selected family, or reports the first parse error.</summary>
    private bool TryBuildSettingConfiguration(out ISettingConfiguration? configuration, out SettingDimensions? dimensions, out string? error)
    {
        configuration = null;
        dimensions = null;
        error = null;
        if (!TryReadSettingNumber(_settingSeatDepth, "seat depth", 0.05d, 4d, out var seatDepth, out error)) return false;
        if (!TryReadSettingNumber(_settingBearingWidth, "bearing width", 0.05d, 3d, out var bearingWidth, out error)) return false;
        if (!TryReadSettingNumber(_settingClearance, "clearance", 0d, 0.5d, out var clearance, out error)) return false;
        if (!TryReadSettingNumber(_settingTolerance, "tolerance", 0d, 0.3d, out var tolerance, out error)) return false;
        if (!TryReadSettingNumber(_settingWallThickness, "wall thickness", 0.2d, 8d, out var wall, out error)) return false;
        if (!TryReadSettingNumber(_settingHeight, "height", 0.4d, 12d, out var height, out error)) return false;
        if (!TryReadSettingNumber(_settingBaseThickness, "base thickness", 0.2d, 4d, out var baseThickness, out error)) return false;

        dimensions = new SettingDimensions(wall, height, clearance, tolerance, baseThickness);
        _ = seatDepth;
        _ = bearingWidth;

        switch (_settingCategory)
        {
            case SettingCategory.Prong:
                if (!TryReadSettingNumber(_settingProngDiameter, "prong diameter", 0.15d, 4d, out var prongDiameter, out error)) return false;
                if (!TryReadSettingNumber(_settingProngBaseDiameter, "prong base diameter", 0.2d, 6d, out var prongBase, out error)) return false;
                if (!TryReadSettingNumber(_settingProngHeight, "prong height", 0.2d, 12d, out var prongHeight, out error)) return false;
                if (!TryReadSettingNumber(_settingProngAngle, "prong angle", -45d, 60d, out var prongAngle, out error)) return false;
                configuration = new ProngSettingConfiguration(
                    _settingProngStyle, _settingProngCount,
                    new ProngDimensions(prongDiameter, prongBase, prongHeight, prongAngle, 0.45d),
                    _settingProngTip, ProngBaseShape.Straight, 0.25d, AddGalleryRail: true, AddBasket: false);
                break;

            case SettingCategory.Bezel:
                if (!TryReadSettingNumber(_settingBezelWall, "bezel wall", 0.25d, 3d, out var bezelWall, out error)) return false;
                if (!TryReadSettingNumber(_settingBezelHeight, "bezel height", 0.4d, 8d, out var bezelHeight, out error)) return false;
                if (!TryReadSettingNumber(_settingBezelArc, "bezel arc", 1d, 360d, out var bezelArc, out error)) return false;
                configuration = new BezelSettingConfiguration(
                    _settingBezelStyle, bezelWall, bezelHeight, Math.Max(0.1d, bezelWall * 0.5d), seatDepth, clearance,
                    bezelArc, RolledRim: _settingBezelStyle is not BezelStyle.Open, DecorativeMilgrain: _settingBezelStyle == BezelStyle.Decorative);
                break;

            case SettingCategory.Channel:
                if (!int.TryParse(_settingChannelStoneCount, out var channelStoneCount) || channelStoneCount < 1 || channelStoneCount > 24) { error = "Enter explicit channel stone count 1–24; no count inferred."; return false; }
                if (!TryReadSettingNumber(_settingChannelWall, "channel wall", 0.4d, 3d, out var channelWall, out error)) return false;
                if (!TryReadSettingNumber(_settingChannelWallHeight, "channel wall height", 0.6d, 8d, out var channelHeight, out error)) return false;
                if (!TryReadSettingNumber(_settingChannelSpacing, "channel spacing", 0d, 3d, out var channelSpacing, out error)) return false;
                configuration = new ChannelSettingConfiguration(
                    _settingChannelStyle, channelWall, channelHeight, Math.Max(0.3d, baseThickness), Math.Max(0.1d, channelHeight * 0.25d),
                    channelSpacing, _settingChannelStyle == ChannelStyle.Curved ? 60d : 0d, ClosedEnds: true,
                    DecorativeRim: false, StoneCount: channelStoneCount);
                break;

            case SettingCategory.Pave:
                if (!TryReadSettingNumber(_settingPaveBead, "pave bead", 0.1d, 1.5d, out var bead, out error)) return false;
                configuration = new PaveSettingConfiguration(
                    _settingPaveStyle, PaveSettingGenerator.ImpliedRows(_settingPaveStyle, _settingPaveRows), _settingPavePerRow,
                    0.15d, 1.2d, bead, 0d, 0d, UseBeads: _settingPaveStyle != PaveStyle.Scattered, DrillDepthMillimeters: 0.3d);
                break;

            default:
                configuration = new AdvancedSettingConfiguration(
                    _settingAdvancedStyle, wall, height, seatDepth, clearance,
                    BandWidthMillimeters: _settingAdvancedStyle == AdvancedSettingStyle.Tension ? 4.2d : 2.5d,
                    BandThicknessMillimeters: _settingAdvancedStyle == AdvancedSettingStyle.Tension ? 2.4d : 1.6d,
                    BarAngleDegrees: 0d,
                    ClusterStoneCount: _settingAdvancedStyle == AdvancedSettingStyle.Cluster ? 6 : 0,
                    OpenGallery: _settingAdvancedStyle == AdvancedSettingStyle.Gallery,
                    ReportStructuralLimits: _settingAdvancedStyle == AdvancedSettingStyle.Tension);
                break;
        }

        var issues = configuration.Validate();
        if (issues.Count > 0)
        {
            error = issues[0].Message;
            configuration = null;
            return false;
        }
        return true;
    }

    private bool TryReadSettingNumber(string text, string label, double minimum, double maximum, out double value, out string? error)
    {
        error = null;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            double.IsNaN(value) || double.IsInfinity(value) || value < minimum || value > maximum)
        {
            error = $"The {label} must be a number within [{minimum:0.###}, {maximum:0.###}].";
            return false;
        }
        return true;
    }

    /// <summary>Regenerates the real preview geometry (host-independent) and updates every readout.</summary>
    private void RefreshSettingPreview()
    {
        _settingHasValidStone = TryResolveSettingStone(out var stone, out var stoneError);
        if (!_settingHasValidStone || stone is null)
        {
            _settingPreview = null;
            _settingPreviewDefinition = null;
            SettingReadout = "Select a gemstone from the catalogue above; the setting is built from its real outline and depth.";
            SettingValidationSummary = stoneError ?? string.Empty;
            SettingApprovalConfirmed = false;
            RaisePropertyChanged(nameof(SettingPreviewParts));
            RaiseSettingCommandStates();
            return;
        }

        if (!TryBuildSettingConfiguration(out var configuration, out var dimensions, out var configurationError) || configuration is null)
        {
            _settingPreview = null;
            _settingPreviewDefinition = null;
            SettingReadout = "Correct the highlighted parameter to preview the setting.";
            SettingValidationSummary = configurationError ?? "The setting parameters are invalid.";
            RaisePropertyChanged(nameof(SettingPreviewParts));
            RaiseSettingCommandStates();
            return;
        }

        SettingDefinition definition;
        try
        {
            definition = SettingDefinition.Create(
                string.IsNullOrWhiteSpace(_settingName) ? "Setting" : _settingName,
                stone, configuration, dimensions: dimensions,
                parentComponentId: _settingComponentId, componentRole: SettingComponentRole.CentreStone);
        }
        catch (DomainValidationException exception)
        {
            _settingPreview = null;
            SettingValidationSummary = exception.Message;
            RaisePropertyChanged(nameof(SettingPreviewParts));
            RaiseSettingCommandStates();
            return;
        }

        var outcome = _settingDesign.Preview(definition);
        _settingPreviewDefinition = definition;
        _settingPreview = outcome.Geometry;
        SettingReadout = outcome.Geometry is null
            ? "The engine rejected these parameters; the last valid geometry is preserved."
            : BuildSettingReadout(outcome.Geometry);
        SettingValidationSummary = BuildSettingValidationSummary(outcome.Geometry, outcome.Issues);
        RaisePropertyChanged(nameof(SettingPreviewParts));
        RaiseSettingCommandStates();
    }

    private string BuildSettingReadout(SettingGenerationResult result)
    {
        var builder = new System.Text.StringBuilder();
        builder.Append(result.Summary).Append(" — ");
        builder.Append(result.Parts.Count).Append(" part(s) generated from the stone's real outline.");
        if (result.MetalVolumeCubicMillimeters > 0d)
            builder.Append(' ').Append("Metal volume ").Append(result.MetalVolumeCubicMillimeters.ToString("0.000", CultureInfo.InvariantCulture)).Append(" mm³.");
        builder.Append(" Clearance ").Append(result.StoneClearanceMillimeters.ToString("0.000", CultureInfo.InvariantCulture)).Append(" mm.");
        if (result.IsTensionModel) builder.Append(" Tension: modelled geometry only, no structural claim.");
        return builder.ToString();
    }

    private static string BuildSettingValidationSummary(SettingGenerationResult? result, IReadOnlyList<GeometryValidationIssue> issues)
    {
        if (result is null && issues.Count == 0) return string.Empty;
        var errors = issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error);
        var warnings = issues.Count(issue => issue.Severity == GeometryValidationSeverity.Warning);
        if (errors == 0 && warnings == 0) return "All geometric checks passed for this configuration.";
        var first = issues.FirstOrDefault(issue => issue.Severity == GeometryValidationSeverity.Error) ?? issues[0];
        return errors > 0
            ? $"{errors} error(s), {warnings} warning(s): {first.Message}"
            : $"{warnings} warning(s): {first.Message}";
    }

    private async Task GenerateSettingAsync(CancellationToken cancellationToken)
    {
        if (_settingPreviewDefinition is null || _settingPreview is null || !_settingPreview.IsValid)
        {
            SettingLastResult = "No valid setting preview exists; nothing was sent to Rhino.";
            return;
        }
        if (!Guid.TryParse(_settingDesignId, out _) || !Guid.TryParse(_settingComponentId, out _))
        {
            SettingLastResult = "Design and component identifiers must be GUIDs before generating in Rhino.";
            return;
        }

        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
        {
            SettingLastResult = "No active Rhino document is available. Open a document and refresh.";
            return;
        }

        var confirmation =
            $"Generate setting '{_settingPreviewDefinition.Name}' ({_settingCategory}) in Rhino document '{document.Name}' " +
            $"(revision {document.Revision}).\n\n" +
            $"Design {_settingDesignId}\nComponent {_settingComponentId}\nSetting {_settingPreviewDefinition.Id}\n" +
            $"Stone {_settingPreviewDefinition.Stone.DisplayName} ({_settingPreviewDefinition.Stone.LengthMillimeters:0.##} × " +
            $"{_settingPreviewDefinition.Stone.WidthMillimeters:0.##} × {_settingPreviewDefinition.Stone.HeightMillimeters:0.##} mm)\n" +
            $"{_settingPreview.Parts.Count} solid part(s), {_settingPreview.MetalVolumeCubicMillimeters:0.000} mm³ metal, " +
            $"stone clearance {_settingPreview.StoneClearanceMillimeters:0.000} mm\n\n" +
            "Rhino replaces only the managed setting geometry after every part passes closure, volume and clearance validation. " +
            "Continue?";
        var confirmed = await _userInteraction.ConfirmAsync("Generate setting in Rhino", confirmation, cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            SettingLastResult = "Setting generation canceled. No Rhino operation was sent.";
            return;
        }

        var approvalId = CreateSettingApprovalId();
        await WriteSettingAuditAsync("setting.approved", cancellationToken).ConfigureAwait(true);
        SettingLastResult = "Generating setting geometry in Rhino 8…";

        var outcome = await _settingDesign.GenerateInRhinoAsync(
            _settingPreviewDefinition, _settingHost, approvalId,
            document.DocumentId, _settingDesignId, _settingComponentId, document.Revision,
            cancellationToken).ConfigureAwait(true);

        SettingLastResult = outcome.Succeeded
            ? $"Setting generated: {outcome.HostResult!.Objects.Count} part(s) in Rhino, revision {outcome.Geometry?.Revision}."
            : $"Setting generation was rejected: {outcome.Issues.FirstOrDefault()?.Message ?? "inspect Rhino"}";

        await WriteSettingAuditAsync(outcome.Succeeded ? "setting.completed" : "setting.failed", cancellationToken).ConfigureAwait(true);
        if (outcome.Succeeded)
        {
            SettingOperationHistory = BuildSettingHistory();
            SettingApprovalConfirmed = false;
        }
        RefreshSettingPreview();
    }

    private async Task WriteSettingAuditAsync(string action, CancellationToken cancellationToken)
    {
        try
        {
            await _settingAuditLog.WriteAsync(
                new AuditEvent(
                    Guid.NewGuid().ToString("N"),
                    "local-customer",
                    action,
                    "Setting",
                    _settingComponentId,
                    _settingDesignId,
                    DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Could not persist the {Action} setting audit event.", action);
        }
    }

    private string BuildSettingHistory()
    {
        var history = _settingDesign.Components.History;
        if (history.Count == 0) return "No setting has been created in this session.";
        return string.Join(Environment.NewLine, history.TakeLast(10).Select(entry =>
            $"{entry.Sequence:000} {entry.OccurredAt:HH:mm:ss} {entry.Kind}: {entry.Description}"));
    }

    private string CreateSettingApprovalId()
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = System.Text.Encoding.UTF8.GetBytes(
            $"JJ-JEWEL-CAD|setting-approval|{Guid.NewGuid():N}|{DateTime.UtcNow.Ticks}");
        var hash = sha.ComputeHash(bytes);
        var builder = new System.Text.StringBuilder(hash.Length * 2);
        foreach (var value in hash) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    private bool CanGenerateSetting() =>
        IsRhinoConnected && _settingApprovalConfirmed && _settingPreview is { IsValid: true } && _settingPreviewDefinition is not null;

    private void RaiseSettingCommandStates()
    {
        GenerateSettingCommand?.RaiseCanExecuteChanged();
    }

    /// <summary>Resolves the selected catalogue entry to a real stone snapshot (never a guessed diameter).</summary>
    private bool TryResolveSettingStone(out SettingStoneReference? stone, out string? error)
    {
        stone = null;
        error = null;
        GemstoneCatalogueEntry? entry = null;
        if (!string.IsNullOrWhiteSpace(_settingSelectedStoneId))
            entry = GemstoneCatalogueEntries.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, _settingSelectedStoneId, StringComparison.OrdinalIgnoreCase));
        entry ??= SelectedGemstoneCatalogueEntry;
        if (entry is null)
        {
            error = "Select a gemstone from the catalogue to build a setting.";
            return false;
        }
        try
        {
            stone = SettingStoneReference.FromGemstone(entry.Definition);
            return true;
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return false;
        }
    }
}
