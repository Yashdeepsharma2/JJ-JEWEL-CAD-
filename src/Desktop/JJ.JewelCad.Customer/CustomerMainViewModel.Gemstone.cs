using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Geometry;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// Gemstone workspace: a local, reusable drill-down catalogue plus explicitly approved typed gemstone
/// operations against the live Rhino 8 document. Carat figures are always labelled as estimates derived
/// from a published density; this panel never claims to certify a stone.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private const int MaximumGemstoneNameCharacters = 120;
    private const int MaximumGemstoneDimensionCharacters = 24;
    private const int MaximumCatalogueNotesCharacters = 400;

    private IGemstoneModellingService _gemstone = null!;
    private GemstoneCatalogue _gemstoneCatalogue = null!;
    private IAuditLog _gemstoneAuditLog = null!;

    private string _gemstoneDesignId = Guid.NewGuid().ToString("D");
    private string _gemstoneComponentId = Guid.NewGuid().ToString("D");
    private string _gemstoneName = "Round brilliant centre stone";
    private string _gemstoneLengthMm = "6.50";
    private string _gemstoneWidthMm = "6.50";
    private string _gemstoneHeightMm = "3.95";
    private string _gemstoneTablePercentage = "57";
    private string _gemstoneCrownHeightPercentage = "15";
    private string _gemstoneCrownAngleDegrees = "34.5";
    private string _gemstonePavilionDepthPercentage = "43";
    private string _gemstonePavilionAngleDegrees = "40.8";
    private string _gemstoneGirdlePercentage = "3";
    private string _gemstoneCuletPercentage = "0";
    private string _gemstoneCatalogueSearch = string.Empty;
    private string _gemstoneReadout = string.Empty;
    private string _gemstonePreflightMessage = string.Empty;
    private string _gemstoneLastResult = "No gemstone operation has run in this session.";
    private string _gemstoneCatalogueStatus = "The gemstone catalogue is ready.";
    private GemstoneShape _selectedGemstoneShape = GemstoneShape.Round;
    private GemstoneCut _selectedGemstoneCut = GemstoneCut.RoundBrilliant;
    private GemstoneCategory _selectedGemstoneCategory = GemstoneCategory.Diamond;
    private GemstoneMaterialPreset? _selectedGemstoneMaterial;
    private GemstoneCatalogueEntry? _selectedCatalogueEntry;
    private bool _gemstoneParametersValid;
    private bool _gemstoneIdsValid;

    public IReadOnlyList<GemstoneShape> GemstoneShapeOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(GemstoneShape)).Cast<GemstoneShape>().ToArray());

    public IReadOnlyList<GemstoneCut> GemstoneCutOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(GemstoneCut)).Cast<GemstoneCut>().ToArray());

    public IReadOnlyList<GemstoneCategory> GemstoneCategoryOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(GemstoneCategory)).Cast<GemstoneCategory>().ToArray());

    public IReadOnlyList<GemstoneMaterialPreset> GemstoneMaterialOptions => GemstoneMaterialPresets.All;

    public ObservableCollection<GemstoneCatalogueEntry> GemstoneCatalogueEntries { get; } = new();

    public string GemstoneDesignId
    {
        get => _gemstoneDesignId;
        set { if (!SetProperty(ref _gemstoneDesignId, value ?? string.Empty)) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneComponentId
    {
        get => _gemstoneComponentId;
        set { if (!SetProperty(ref _gemstoneComponentId, value ?? string.Empty)) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneName
    {
        get => _gemstoneName;
        set { if (!SetProperty(ref _gemstoneName, Truncate(value, MaximumGemstoneNameCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneLengthMm
    {
        get => _gemstoneLengthMm;
        set { if (!SetProperty(ref _gemstoneLengthMm, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneWidthMm
    {
        get => _gemstoneWidthMm;
        set { if (!SetProperty(ref _gemstoneWidthMm, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneHeightMm
    {
        get => _gemstoneHeightMm;
        set { if (!SetProperty(ref _gemstoneHeightMm, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneTablePercentage
    {
        get => _gemstoneTablePercentage;
        set { if (!SetProperty(ref _gemstoneTablePercentage, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneCrownHeightPercentage
    {
        get => _gemstoneCrownHeightPercentage;
        set { if (!SetProperty(ref _gemstoneCrownHeightPercentage, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneCrownAngleDegrees
    {
        get => _gemstoneCrownAngleDegrees;
        set { if (!SetProperty(ref _gemstoneCrownAngleDegrees, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstonePavilionDepthPercentage
    {
        get => _gemstonePavilionDepthPercentage;
        set { if (!SetProperty(ref _gemstonePavilionDepthPercentage, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstonePavilionAngleDegrees
    {
        get => _gemstonePavilionAngleDegrees;
        set { if (!SetProperty(ref _gemstonePavilionAngleDegrees, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneGirdlePercentage
    {
        get => _gemstoneGirdlePercentage;
        set { if (!SetProperty(ref _gemstoneGirdlePercentage, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneCuletPercentage
    {
        get => _gemstoneCuletPercentage;
        set { if (!SetProperty(ref _gemstoneCuletPercentage, Truncate(value, MaximumGemstoneDimensionCharacters))) return; RefreshGemstoneComputation(); }
    }

    public string GemstoneCatalogueSearch
    {
        get => _gemstoneCatalogueSearch;
        set { if (!SetProperty(ref _gemstoneCatalogueSearch, Truncate(value, 80))) return; RefreshGemstoneCatalogue(); }
    }

    public GemstoneShape SelectedGemstoneShape
    {
        get => _selectedGemstoneShape;
        set { if (!SetProperty(ref _selectedGemstoneShape, value)) return; RefreshGemstoneComputation(); }
    }

    public GemstoneCut SelectedGemstoneCut
    {
        get => _selectedGemstoneCut;
        set { if (!SetProperty(ref _selectedGemstoneCut, value)) return; ApplyGemstoneCutDefaults(); }
    }

    public GemstoneCategory SelectedGemstoneCategory
    {
        get => _selectedGemstoneCategory;
        set
        {
            if (!SetProperty(ref _selectedGemstoneCategory, value)) return;
            SelectedGemstoneMaterial = GemstoneMaterialPresets.ForCategory(value);
            RefreshGemstoneComputation();
        }
    }

    public GemstoneMaterialPreset? SelectedGemstoneMaterial
    {
        get => _selectedGemstoneMaterial;
        set { if (!SetProperty(ref _selectedGemstoneMaterial, value)) return; RefreshGemstoneComputation(); }
    }

    public GemstoneCatalogueEntry? SelectedGemstoneCatalogueEntry
    {
        get => _selectedCatalogueEntry;
        set
        {
            if (!SetProperty(ref _selectedCatalogueEntry, value)) return;
            LoadGemstoneFromCatalogueEntryCommand?.RaiseCanExecuteChanged();
            DeleteGemstoneCatalogueEntryCommand?.RaiseCanExecuteChanged();
        }
    }

    public string GemstoneReadout
    {
        get => _gemstoneReadout;
        private set => SetProperty(ref _gemstoneReadout, value);
    }

    public string GemstonePreflightMessage
    {
        get => _gemstonePreflightMessage;
        private set { if (!SetProperty(ref _gemstonePreflightMessage, value)) return; RaisePropertyChanged(nameof(HasGemstonePreflightMessage)); }
    }

    public bool HasGemstonePreflightMessage => !string.IsNullOrWhiteSpace(GemstonePreflightMessage);

    public string GemstoneLastResult
    {
        get => _gemstoneLastResult;
        private set => SetProperty(ref _gemstoneLastResult, value);
    }

    public string GemstoneCatalogueStatus
    {
        get => _gemstoneCatalogueStatus;
        private set => SetProperty(ref _gemstoneCatalogueStatus, value);
    }

    public RelayCommand NewGemstoneIdentityCommand { get; private set; } = null!;
    public AsyncRelayCommand CreateGemstoneCommand { get; private set; } = null!;
    public AsyncRelayCommand RegenerateGemstoneCommand { get; private set; } = null!;
    public AsyncRelayCommand InspectGemstoneCommand { get; private set; } = null!;
    public RelayCommand SaveGemstoneToCatalogueCommand { get; private set; } = null!;
    public RelayCommand LoadGemstoneFromCatalogueEntryCommand { get; private set; } = null!;
    public RelayCommand DeleteGemstoneCatalogueEntryCommand { get; private set; } = null!;
    public RelayCommand RefreshGemstoneCatalogueCommand { get; private set; } = null!;

    private bool CanRunGemstoneMutation() => IsRhinoConnected && _gemstoneParametersValid && _gemstoneIdsValid;
    private bool CanRunGemstoneInspection() => IsRhinoConnected && _gemstoneIdsValid;
    private bool CanSaveGemstoneToCatalogue() => _gemstoneParametersValid;
    private bool CanLoadGemstoneFromCatalogue() => SelectedGemstoneCatalogueEntry is not null;
    private bool CanDeleteGemstoneFromCatalogue() => SelectedGemstoneCatalogueEntry is not null;

    private void InitializeGemstone(IGemstoneModellingService gemstone, GemstoneCatalogue catalogue, IAuditLog auditLog)
    {
        _gemstone = gemstone;
        _gemstoneCatalogue = catalogue;
        _gemstoneAuditLog = auditLog;
        SelectedGemstoneMaterial = GemstoneMaterialPresets.ForCategory(_selectedGemstoneCategory);
        NewGemstoneIdentityCommand = new RelayCommand(NewGemstoneIdentity);
        CreateGemstoneCommand = new AsyncRelayCommand(
            cancellationToken => ExecuteGemstoneMutationAsync(GemstoneModellingOperationKind.CreateGemstone, cancellationToken),
            CanRunGemstoneMutation);
        RegenerateGemstoneCommand = new AsyncRelayCommand(
            cancellationToken => ExecuteGemstoneMutationAsync(GemstoneModellingOperationKind.RegenerateGemstone, cancellationToken),
            CanRunGemstoneMutation);
        InspectGemstoneCommand = new AsyncRelayCommand(InspectGemstoneAsync, CanRunGemstoneInspection);
        SaveGemstoneToCatalogueCommand = new RelayCommand(SaveGemstoneToCatalogue, CanSaveGemstoneToCatalogue);
        LoadGemstoneFromCatalogueEntryCommand = new RelayCommand(LoadGemstoneFromCatalogueEntry, CanLoadGemstoneFromCatalogue);
        DeleteGemstoneCatalogueEntryCommand = new RelayCommand(DeleteGemstoneCatalogueEntry, CanDeleteGemstoneFromCatalogue);
        RefreshGemstoneCatalogueCommand = new RelayCommand(RefreshGemstoneCatalogue);
        CreateGemstoneCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Gemstone creation failed. Inspect Rhino before retrying.");
        RegenerateGemstoneCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Gemstone regeneration failed. Inspect Rhino before retrying.");
        InspectGemstoneCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Gemstone inspection failed. Check the Rhino connection before retrying.");
        RefreshGemstoneCatalogue();
        RefreshGemstoneComputation();
    }

    /// <summary>Applies the cut family's published defaults when the cut changes (the user may then edit them).</summary>
    private void ApplyGemstoneCutDefaults()
    {
        var defaults = GemstoneCutProfiles.For(_selectedGemstoneCut).CreateDefaults();
        GemstoneTablePercentage = defaults.TablePercentage.ToString("0.#", CultureInfo.InvariantCulture);
        GemstoneCrownHeightPercentage = defaults.CrownHeightPercentage.ToString("0.#", CultureInfo.InvariantCulture);
        GemstoneCrownAngleDegrees = defaults.CrownAngleDegrees.ToString("0.#", CultureInfo.InvariantCulture);
        GemstonePavilionDepthPercentage = defaults.PavilionDepthPercentage.ToString("0.#", CultureInfo.InvariantCulture);
        GemstonePavilionAngleDegrees = defaults.PavilionAngleDegrees.ToString("0.#", CultureInfo.InvariantCulture);
        GemstoneGirdlePercentage = defaults.GirdleThicknessPercentage.ToString("0.#", CultureInfo.InvariantCulture);
        GemstoneCuletPercentage = defaults.CuletPercentage.ToString("0.#", CultureInfo.InvariantCulture);
        RefreshGemstoneComputation();
    }

    private void NewGemstoneIdentity()
    {
        GemstoneDesignId = Guid.NewGuid().ToString("D");
        GemstoneComponentId = Guid.NewGuid().ToString("D");
        GemstoneLastResult = "New design and component identifiers generated. The next create will produce a new managed Rhino stone.";
        Status = GemstoneLastResult;
    }

    private void RefreshGemstoneComputation()
    {
        _gemstoneIdsValid = TryParseGemstoneIds(out _, out var idError);
        var parametersValid = TryBuildGemstoneDefinition(out var definition, out var parameterError);
        _gemstoneParametersValid = parametersValid;

        GemstoneReadout = parametersValid && definition is not null
            ? BuildGemstoneReadout(definition)
            : "Enter finite positive dimensions in millimetres to preview the gemstone.";
        GemstonePreflightMessage = !_gemstoneIdsValid
            ? idError ?? "Design and component identifiers must be GUIDs."
            : parametersValid
                ? string.Empty
                : parameterError ?? "Gemstone parameters are invalid.";
        CreateGemstoneCommand?.RaiseCanExecuteChanged();
        RegenerateGemstoneCommand?.RaiseCanExecuteChanged();
        InspectGemstoneCommand?.RaiseCanExecuteChanged();
        SaveGemstoneToCatalogueCommand?.RaiseCanExecuteChanged();
    }

    private bool TryParseGemstoneIds(out (string DesignId, string ComponentId) ids, out string? error)
    {
        ids = default;
        if (!Guid.TryParse(GemstoneDesignId.Trim(), out var design))
        {
            error = "Design identifier must be a GUID (for example, the value shown in the gemstone panel).";
            return false;
        }
        if (!Guid.TryParse(GemstoneComponentId.Trim(), out var component))
        {
            error = "Component identifier must be a GUID (for example, the value shown in the gemstone panel).";
            return false;
        }
        ids = (design.ToString("D"), component.ToString("D"));
        error = null;
        return true;
    }

    /// <summary>
    /// Builds a validated definition from the editor. The height field is advisory: geometry derives the
    /// depth from the cut envelope, so a divergent height is reported as a warning by domain validation
    /// rather than silently rewritten here.
    /// </summary>
    private bool TryBuildGemstoneDefinition(out GemstoneDefinition? definition, out string? error)
    {
        definition = null;
        error = null;
        if (GemstoneName.Trim().Length is < 1 or > MaximumGemstoneNameCharacters)
        {
            error = $"Gemstone name must contain 1 to {MaximumGemstoneNameCharacters} characters.";
            return false;
        }
        if (!TryParseGemstoneNumber(GemstoneLengthMm, "length", out var length, out error)) return false;
        if (!TryParseGemstoneNumber(GemstoneWidthMm, "width", out var width, out error)) return false;
        if (!TryParseGemstoneNumber(GemstoneHeightMm, "height", out var height, out error)) return false;
        if (!TryParseGemstoneNumber(GemstoneTablePercentage, "table percentage", allowZero: true, out var table, out error)) return false;
        if (!TryParseGemstoneNumber(GemstoneCrownHeightPercentage, "crown height percentage", allowZero: true, out var crownHeight, out error)) return false;
        if (!TryParseGemstoneNumber(GemstoneCrownAngleDegrees, "crown angle", allowZero: true, out var crownAngle, out error)) return false;
        if (!TryParseGemstoneNumber(GemstonePavilionDepthPercentage, "pavilion depth percentage", allowZero: true, out var pavilionDepth, out error)) return false;
        if (!TryParseGemstoneNumber(GemstonePavilionAngleDegrees, "pavilion angle", allowZero: true, out var pavilionAngle, out error)) return false;
        if (!TryParseGemstoneNumber(GemstoneGirdlePercentage, "girdle percentage", out var girdle, out error)) return false;
        if (!TryParseGemstoneNumber(GemstoneCuletPercentage, "culet percentage", allowZero: true, out var culet, out error)) return false;
        // The species drives the carat density; a mismatched appearance preset would silently apply the
        // wrong density narrative to the readout, so it is refused before any request is built.
        if (SelectedGemstoneMaterial is { } material &&
            material.Category != GemstoneCategory.Other &&
            material.Category != _selectedGemstoneCategory)
        {
            error = $"The '{material.Name}' preset belongs to {material.Category}; choose a {_selectedGemstoneCategory} preset or 'Other / user-entered'.";
            return false;
        }

        try
        {
            var dimensions = GemstoneDimensions.FromMillimeters(length, width, height);
            var profile = GemstoneCutProfiles.For(_selectedGemstoneCut);
            var defaults = profile.CreateDefaults();
            var cut = new GemstoneCutParameters(
                table,
                crownHeight,
                crownAngle,
                pavilionDepth,
                pavilionAngle,
                girdle,
                culet,
                defaults.Facets);
            definition = GemstoneDefinition.Create(
                GemstoneName.Trim(),
                _selectedGemstoneCategory,
                _selectedGemstoneShape,
                _selectedGemstoneCut,
                dimensions,
                cut,
                _selectedGemstoneMaterial?.Id);
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return false;
        }

        var validation = definition.Validate();
        if (!validation.IsValid)
        {
            error = validation.Errors.FirstOrDefault()?.Message ?? "The gemstone definition does not pass domain validation.";
            definition = null;
            return false;
        }
        return true;
    }

    private static string BuildGemstoneReadout(GemstoneDefinition definition)
    {
        var estimate = GemstoneCaratCalculator.FromDimensions(definition);
        var area = definition.CustomOutline is { } outline
            ? GemstoneOutline.ComputeAreaSquareMillimeters(outline)
            : (double?)null;
        var builder = new StringBuilder()
            .Append(definition.Name).Append(" · ")
            .Append(definition.Category).Append(' ').Append(definition.Shape).Append(' ').Append(definition.Cut)
            .Append(" · ").Append(definition.Dimensions.LengthMillimeters.ToString("0.##", CultureInfo.InvariantCulture))
            .Append(" × ").Append(definition.Dimensions.WidthMillimeters.ToString("0.##", CultureInfo.InvariantCulture))
            .Append(" × ").Append(definition.DerivedHeightMillimeters.ToString("0.##", CultureInfo.InvariantCulture))
            .Append(" mm (derived depth) · table ").Append(definition.CutParameters.TablePercentage.ToString("0.#", CultureInfo.InvariantCulture))
            .Append("% · estimated ~").Append(estimate.WeightCarats.ToString("0.000", CultureInfo.InvariantCulture))
            .Append(" ct (dimension formula, advisory) · density ").Append(estimate.DensityGramsPerCubicCentimeter.ToString("0.###", CultureInfo.InvariantCulture))
            .Append(" g/cm³");
        if (area is { } squareMillimeters)
            builder.Append(" · outline ").Append(squareMillimeters.ToString("0.##", CultureInfo.InvariantCulture)).Append(" mm²");
        return builder.ToString();
    }

    private async Task ExecuteGemstoneMutationAsync(GemstoneModellingOperationKind operation, CancellationToken cancellationToken)
    {
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
            throw new InvalidOperationException("Open a document in Rhino 8 before running a gemstone operation.");
        if (!TryParseGemstoneIds(out var ids, out var idError))
        {
            Status = idError ?? "Design and component identifiers must be GUIDs.";
            GemstoneLastResult = Status;
            return;
        }
        if (!TryBuildGemstoneDefinition(out var definition, out var parameterError) || definition is null)
        {
            Status = parameterError ?? "Gemstone parameters are invalid.";
            GemstoneLastResult = Status;
            return;
        }

        var verb = operation == GemstoneModellingOperationKind.CreateGemstone ? "Create" : "Regenerate";
        var estimate = GemstoneCaratCalculator.FromDimensions(definition);
        var confirmation =
            $"{verb} gemstone '{definition.Name}' in Rhino document '{document.Name}' (revision {document.Revision}).\n\n" +
            $"Design {ids.DesignId}\nComponent {ids.ComponentId}\n" +
            $"{definition.Category} {definition.Shape} {definition.Cut} · " +
            $"{definition.Dimensions.LengthMillimeters:0.##} × {definition.Dimensions.WidthMillimeters:0.##} × {definition.DerivedHeightMillimeters:0.##} mm\n" +
            $"Advisory carat estimate ~{estimate.WeightCarats:0.000} ct from the {estimate.MethodDescription}\n\n" +
            "Rhino replaces only the managed gemstone geometry after the new faceted solid passes validation and volume measurement. " +
            "The carat figure is an estimate, not a certificate. Continue?";
        var confirmed = await _userInteraction.ConfirmAsync($"{verb} gemstone in Rhino", confirmation, cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            Status = $"{verb} canceled. No Rhino operation was sent.";
            GemstoneLastResult = Status;
            return;
        }

        var approvalId = CreateGemstoneApprovalId();
        var request = new GemstoneModellingRequest(
            operation,
            document.DocumentId,
            document.Revision,
            ids.DesignId,
            ids.ComponentId,
            approvalId,
            definition);
        await WriteGemstoneAuditAsync("gemstone.approved", ids, cancellationToken).ConfigureAwait(true);

        Status = $"{verb}ing gemstone in Rhino 8…";
        var result = await _gemstone.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
        await WriteGemstoneAuditAsync(result.Succeeded ? "gemstone.completed" : "gemstone.failed", ids, cancellationToken).ConfigureAwait(true);
        ReportGemstoneResult(verb, result);
        if (result.Succeeded)
            UpdateRhinoStatus(await _rhino.GetSessionAsync(cancellationToken).ConfigureAwait(true));
    }

    private async Task InspectGemstoneAsync(CancellationToken cancellationToken)
    {
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
            throw new InvalidOperationException("Open a document in Rhino 8 before inspecting a gemstone.");
        if (!TryParseGemstoneIds(out var ids, out var idError))
        {
            Status = idError ?? "Design and component identifiers must be GUIDs.";
            GemstoneLastResult = Status;
            return;
        }

        Status = "Inspecting gemstone in Rhino 8…";
        var request = new GemstoneModellingRequest(
            GemstoneModellingOperationKind.InspectGemstone,
            document.DocumentId,
            document.Revision,
            ids.DesignId,
            ids.ComponentId);
        var result = await _gemstone.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
        ReportGemstoneResult("Inspect", result);
    }

    private void ReportGemstoneResult(string verb, GemstoneModellingResult result)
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
            if (result.MeasuredVolumeCubicMillimeters is { } volume)
            {
                builder.Append(" Measured solid volume ")
                    .Append(volume.ToString("0.###", CultureInfo.InvariantCulture))
                    .Append(" mm³");
                if (result.PersistedDefinition is { } persisted)
                {
                    var estimate = GemstoneCaratCalculator.FromGeometryVolume(
                        volume, persisted.Category, persisted.Dimensions);
                    builder.Append(" · estimated ~").Append(estimate.WeightCarats.ToString("0.000", CultureInfo.InvariantCulture))
                        .Append(" ct (estimate; ").Append(estimate.DensitySource).Append(')');
                }
                builder.Append('.');
            }
            if (warnings.Length > 0) builder.Append(" Warnings: ").Append(warnings);
            GemstoneLastResult = builder.ToString();
            Status = GemstoneLastResult;
            IsStatusError = false;
            return;
        }

        if (!result.OutcomeKnown)
        {
            GemstoneLastResult = $"{verb} outcome is unknown ({result.ErrorCode}). {result.Message} Inspect the Rhino document before retrying.";
            Status = GemstoneLastResult;
            IsStatusError = true;
            return;
        }

        GemstoneLastResult = $"{verb} failed ({result.ErrorCode}). {result.Message}" + (warnings.Length > 0 ? $" Warnings: {warnings}" : string.Empty);
        Status = GemstoneLastResult;
        IsStatusError = true;
    }

    private async Task WriteGemstoneAuditAsync(string action, (string DesignId, string ComponentId) ids, CancellationToken cancellationToken)
    {
        try
        {
            await _gemstoneAuditLog.WriteAsync(
                new AuditEvent(
                    Guid.NewGuid().ToString("N"),
                    "local-customer",
                    action,
                    "Gemstone",
                    ids.ComponentId,
                    ids.DesignId,
                    DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Could not persist the {Action} gemstone audit event.", action);
        }
    }

    private static string CreateGemstoneApprovalId()
    {
        var material = Encoding.UTF8.GetBytes($"JJ-JEWEL-CAD|gemstone-approval|{Guid.NewGuid():N}|{DateTimeOffset.UtcNow.UtcTicks.ToString(CultureInfo.InvariantCulture)}");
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

    // ---------- local catalogue ----------

    private void RefreshGemstoneCatalogue()
    {
        GemstoneCatalogueEntries.Clear();
        try
        {
            var (entries, diagnostics) = _gemstoneCatalogue.LoadWithDiagnostics();
            var filtered = _gemstoneCatalogue.List(GemstoneCatalogueSearch);
            foreach (var entry in filtered) GemstoneCatalogueEntries.Add(entry);
            GemstoneCatalogueStatus = filtered.Count == 0
                ? (diagnostics.Count > 0 ? string.Join(" ", diagnostics) : "The gemstone catalogue is empty. Save the current stone to start your library.")
                : $"{filtered.Count} stored gemstone{(filtered.Count == 1 ? string.Empty : "s")} of {entries.Count} loaded" +
                  (diagnostics.Count > 0 ? $" · {string.Join(" ", diagnostics)}" : ".");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or DomainValidationException)
        {
            _logger.LogWarning(exception, "The gemstone catalogue could not be loaded.");
            GemstoneCatalogueStatus = "The gemstone catalogue could not be read. Saved entries were left on disk.";
        }
        SaveGemstoneToCatalogueCommand?.RaiseCanExecuteChanged();
    }

    private void SaveGemstoneToCatalogue()
    {
        if (!TryBuildGemstoneDefinition(out var definition, out var error) || definition is null)
        {
            GemstoneCatalogueStatus = error ?? "Gemstone parameters are invalid and were not saved.";
            return;
        }
        try
        {
            var reference = GemstoneReferenceData.For(definition.Category);
            var estimate = GemstoneCaratCalculator.FromDimensions(definition);
            var entry = GemstoneCatalogueEntry.FromDefinition(
                definition,
                knownCaratWeight: null,
                colour: SelectedGemstoneMaterial?.Notes,
                transparency: $"Published density mid-point {reference.DensityGramsPerCubicCentimeter:0.###} g/cm³; estimated ~{estimate.WeightCarats:0.000} ct.",
                refractiveIndex: SelectedGemstoneMaterial?.RefractiveIndex,
                refractiveIndexSource: SelectedGemstoneMaterial?.RefractiveIndexSource,
                densityGramsPerCubicCentimeter: null,
                densitySource: null,
                isVerifiedReferenceData: false,
                catalogueNotes: $"{definition.Shape} {definition.Cut} · {definition.Dimensions.LengthMillimeters:0.##}×{definition.Dimensions.WidthMillimeters:0.##}×{definition.DerivedHeightMillimeters:0.##} mm · carat values are estimates, not certification.");
            var result = _gemstoneCatalogue.Save(entry);
            GemstoneCatalogueStatus = result.Succeeded
                ? $"Saved '{entry.Definition.Name}' to the local gemstone catalogue. Carat figures remain estimates."
                : result.Message ?? "The gemstone could not be saved.";
            RefreshGemstoneCatalogue();
        }
        catch (Exception exception) when (exception is DomainValidationException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "The gemstone catalogue save failed.");
            GemstoneCatalogueStatus = $"The gemstone could not be saved: {exception.Message}";
        }
    }

    private void LoadGemstoneFromCatalogueEntry()
    {
        if (SelectedGemstoneCatalogueEntry is not { } entry) return;
        var definition = entry.Definition;
        _selectedGemstoneCategory = definition.Category;
        RaisePropertyChanged(nameof(SelectedGemstoneCategory));
        _selectedGemstoneShape = definition.Shape;
        RaisePropertyChanged(nameof(SelectedGemstoneShape));
        _selectedGemstoneCut = definition.Cut;
        RaisePropertyChanged(nameof(SelectedGemstoneCut));
        SelectedGemstoneMaterial = definition.MaterialPresetId is null
            ? GemstoneMaterialPresets.ForCategory(definition.Category)
            : GemstoneMaterialPresets.For(definition.MaterialPresetId);
        GemstoneName = definition.Name;
        GemstoneLengthMm = definition.Dimensions.LengthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneWidthMm = definition.Dimensions.WidthMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneHeightMm = definition.DerivedHeightMillimeters.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneTablePercentage = definition.CutParameters.TablePercentage.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneCrownHeightPercentage = definition.CutParameters.CrownHeightPercentage.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneCrownAngleDegrees = definition.CutParameters.CrownAngleDegrees.ToString("0.###", CultureInfo.InvariantCulture);
        GemstonePavilionDepthPercentage = definition.CutParameters.PavilionDepthPercentage.ToString("0.###", CultureInfo.InvariantCulture);
        GemstonePavilionAngleDegrees = definition.CutParameters.PavilionAngleDegrees.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneGirdlePercentage = definition.CutParameters.GirdleThicknessPercentage.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneCuletPercentage = definition.CutParameters.CuletPercentage.ToString("0.###", CultureInfo.InvariantCulture);
        GemstoneCatalogueStatus = $"Loaded '{definition.Name}' into the editor. Nothing was sent to Rhino.";
        RefreshGemstoneComputation();
    }

    private void DeleteGemstoneCatalogueEntry()
    {
        if (SelectedGemstoneCatalogueEntry is not { } entry) return;
        try
        {
            var removed = _gemstoneCatalogue.Remove(entry.Id);
            GemstoneCatalogueStatus = removed
                ? $"Removed '{entry.Definition.Name}' from the local gemstone catalogue."
                : "The selected gemstone was no longer present in the catalogue.";
            SelectedGemstoneCatalogueEntry = null;
            RefreshGemstoneCatalogue();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException or DomainValidationException)
        {
            _logger.LogWarning(exception, "The gemstone catalogue delete failed.");
            GemstoneCatalogueStatus = $"The gemstone could not be removed: {exception.Message}";
        }
    }

    private static bool TryParseGemstoneNumber(string text, string field, out double value, out string? error) =>
        TryParseGemstoneNumber(text, field, false, out value, out error);

    private static bool TryParseGemstoneNumber(string text, string field, bool allowZero, out double value, out string? error)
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
}
