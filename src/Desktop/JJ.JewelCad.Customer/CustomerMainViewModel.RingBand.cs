using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// Ring band studio: typed, explicitly approved ring operations against the live Rhino document.
/// Nothing here draws geometry; results are reported from genuine Rhino operations only.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private const int MaximumRingBandDisplayNameCharacters = 160;
    private const int MaximumRingDimensionCharacters = 32;

    private IRingBandModellingService _ringBand = null!;
    private IAuditLog _ringAuditLog = null!;
    private string _ringDesignId = Guid.NewGuid().ToString("D");
    private string _ringComponentId = Guid.NewGuid().ToString("D");
    private string _ringDisplayName = "Ring band";
    private string _ringInnerDiameterMm = string.Empty;
    private string _ringBandWidthMm = string.Empty;
    private string _ringRadialThicknessMm = string.Empty;
    private string _ringTaperRatio = string.Empty;
    private RingProfileOption? _selectedRingProfile;
    private string _ringReadout = string.Empty;
    private string _ringPreflightMessage = string.Empty;
    private string _ringLastResult = "No ring band operation has run in this session.";
    private bool _ringParametersValid;
    private bool _ringIdsValid;

    public IReadOnlyList<RingProfileOption> RingProfiles { get; } = Array.AsReadOnly(new[]
    {
        new RingProfileOption(JewelleryProfileKind.Flat, "Flat"),
        new RingProfileOption(JewelleryProfileKind.Rounded, "Rounded"),
        new RingProfileOption(JewelleryProfileKind.Round, "Round (circular cross-section)"),
        new RingProfileOption(JewelleryProfileKind.HalfRound, "Half round"),
        new RingProfileOption(JewelleryProfileKind.Square, "Square"),
        new RingProfileOption(JewelleryProfileKind.Rectangular, "Rectangular"),
        new RingProfileOption(JewelleryProfileKind.Oval, "Oval"),
        new RingProfileOption(JewelleryProfileKind.Tapered, "Tapered")
    });

    public string RingDesignId
    {
        get => _ringDesignId;
        set
        {
            if (!SetProperty(ref _ringDesignId, value ?? string.Empty)) return;
            RefreshRingComputation();
        }
    }

    public string RingComponentId
    {
        get => _ringComponentId;
        set
        {
            if (!SetProperty(ref _ringComponentId, value ?? string.Empty)) return;
            RefreshRingComputation();
        }
    }

    public string RingDisplayName
    {
        get => _ringDisplayName;
        set
        {
            if (!SetProperty(ref _ringDisplayName, value ?? string.Empty)) return;
            RefreshRingComputation();
        }
    }

    public string RingInnerDiameterMm
    {
        get => _ringInnerDiameterMm;
        set
        {
            if (!SetProperty(ref _ringInnerDiameterMm, TruncateRingDimension(value))) return;
            RefreshRingComputation();
        }
    }

    public string RingBandWidthMm
    {
        get => _ringBandWidthMm;
        set
        {
            if (!SetProperty(ref _ringBandWidthMm, TruncateRingDimension(value))) return;
            RefreshRingComputation();
        }
    }

    public string RingRadialThicknessMm
    {
        get => _ringRadialThicknessMm;
        set
        {
            if (!SetProperty(ref _ringRadialThicknessMm, TruncateRingDimension(value))) return;
            RefreshRingComputation();
        }
    }

    public string RingTaperRatio
    {
        get => _ringTaperRatio;
        set
        {
            if (!SetProperty(ref _ringTaperRatio, TruncateRingDimension(value))) return;
            RefreshRingComputation();
        }
    }

    public RingProfileOption? SelectedRingProfile
    {
        get => _selectedRingProfile;
        set
        {
            if (!SetProperty(ref _selectedRingProfile, value)) return;
            RefreshRingComputation();
        }
    }

    public bool IsRingTaperRatioEnabled =>
        SelectedRingProfile?.Kind == JewelleryProfileKind.Tapered;

    public string RingReadout
    {
        get => _ringReadout;
        private set => SetProperty(ref _ringReadout, value);
    }

    public string RingPreflightMessage
    {
        get => _ringPreflightMessage;
        private set => SetProperty(ref _ringPreflightMessage, value);
    }

    public bool HasRingPreflightMessage => !string.IsNullOrWhiteSpace(RingPreflightMessage);

    public string RingLastResult
    {
        get => _ringLastResult;
        private set => SetProperty(ref _ringLastResult, value);
    }

    public RelayCommand NewRingIdentityCommand { get; private set; } = null!;
    public AsyncRelayCommand CreateRingBandCommand { get; private set; } = null!;
    public AsyncRelayCommand RegenerateRingBandCommand { get; private set; } = null!;
    public AsyncRelayCommand InspectRingBandCommand { get; private set; } = null!;

    private bool CanRunRingBandMutation() => IsRhinoConnected && _ringParametersValid && _ringIdsValid && RingWorkflowReviewed &&
        !(CreateRingBandCommand?.IsRunning ?? false) && !(RegenerateRingBandCommand?.IsRunning ?? false) && !(InspectRingBandCommand?.IsRunning ?? false) && !(ReviewRingWorkflowCommand?.IsRunning ?? false);
    private bool CanRunRingBandInspection() => IsRhinoConnected && _ringIdsValid;

    private void InitializeRingBand(IRingBandModellingService ringBand, IAuditLog auditLog)
    {
        ReviewRingWorkflowCommand = new AsyncRelayCommand(ReviewRingWorkflowAsync, () => IsRhinoConnected && _ringParametersValid && _ringIdsValid && !CreateRingBandCommand.IsRunning && !RegenerateRingBandCommand.IsRunning);
        ReviewRingWorkflowCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Ring workflow review refused. Enter exact sourced dimensions and use a document with explicit units/tolerance. No geometry was created.");
        _ringBand = ringBand;
        _ringAuditLog = auditLog;
        _selectedRingProfile = RingProfiles.First(option => option.Kind == JewelleryProfileKind.Rounded);
        NewRingIdentityCommand = new RelayCommand(NewRingIdentity);
        CreateRingBandCommand = new AsyncRelayCommand(
            cancellationToken => ExecuteRingBandMutationAsync(JewelleryModellingOperationKind.CreateRingBand, cancellationToken),
            CanRunRingBandMutation);
        RegenerateRingBandCommand = new AsyncRelayCommand(
            cancellationToken => ExecuteRingBandMutationAsync(JewelleryModellingOperationKind.RegenerateRingBand, cancellationToken),
            CanRunRingBandMutation);
        InspectRingBandCommand = new AsyncRelayCommand(InspectRingBandAsync, CanRunRingBandInspection);
        CreateRingBandCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Ring band creation failed. Inspect Rhino before retrying.");
        RegenerateRingBandCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Ring band regeneration failed. Inspect Rhino before retrying.");
        InspectRingBandCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Ring band inspection failed. Check the Rhino connection before retrying.");
        foreach (var command in new[] { CreateRingBandCommand, RegenerateRingBandCommand, InspectRingBandCommand })
            command.CanExecuteChanged += OnRingCommandStateChanged;
        RefreshRingComputation();
    }

    private void OnRingCommandStateChanged(object? sender, EventArgs e) => RaisePropertyChanged(nameof(HasRunningOperation));

    private void NewRingIdentity()
    {
        RingDesignId = Guid.NewGuid().ToString("D");
        RingComponentId = Guid.NewGuid().ToString("D");
        RingLastResult = "New design and component identifiers generated. The next create will produce a new managed Rhino component.";
        Status = RingLastResult;
    }

    private static string TruncateRingDimension(string? value) =>
        value is null ? string.Empty : (value.Length > MaximumRingDimensionCharacters ? value.Substring(0, MaximumRingDimensionCharacters) : value);

    private void RefreshRingComputation()
    {
        InvalidateRingWorkflow();
        var idsValid = TryParseRingBandIds(out _, out var idError);
        _ringIdsValid = idsValid;
        var parametersValid = TryBuildRingParameters(out var parameters, out var parameterError);
        _ringParametersValid = parametersValid;

        RingReadout = parametersValid && parameters is not null
            ? BuildRingReadout(parameters)
            : "Enter finite positive dimensions in millimetres to preview the ring size.";
        RingPreflightMessage = !idsValid
            ? idError ?? "Design and component identifiers must be GUIDs."
            : parametersValid
                ? string.Empty
                : parameterError ?? "Ring parameters are invalid.";
        RaisePropertyChanged(nameof(HasRingPreflightMessage));
        RaisePropertyChanged(nameof(IsRingTaperRatioEnabled));
        CreateRingBandCommand?.RaiseCanExecuteChanged();
        RegenerateRingBandCommand?.RaiseCanExecuteChanged();
        InspectRingBandCommand?.RaiseCanExecuteChanged();
    }

    private bool TryParseRingBandIds(out (string DesignId, string ComponentId) ids, out string? error)
    {
        ids = default;
        if (!Guid.TryParse(RingDesignId.Trim(), out var design))
        {
            error = "Design identifier must be a GUID (for example, the value shown in the studio panel).";
            return false;
        }
        if (!Guid.TryParse(RingComponentId.Trim(), out var component))
        {
            error = "Component identifier must be a GUID (for example, the value shown in the studio panel).";
            return false;
        }
        ids = (design.ToString("D"), component.ToString("D"));
        error = null;
        return true;
    }

    private bool TryBuildRingParameters(out RingBandParameters? parameters, out string? error)
    {
        parameters = null;
        error = null;
        if (RingDisplayName.Trim().Length is < 1 or > MaximumRingBandDisplayNameCharacters)
        {
            error = "Display name must contain 1 to 160 characters.";
            return false;
        }
        if (!TryParseRingBandNumber(RingInnerDiameterMm, "inner diameter", out var innerDiameter, out error)) return false;
        if (!TryParseRingBandNumber(RingBandWidthMm, "band width", out var bandWidth, out error)) return false;
        if (!TryParseRingBandNumber(RingRadialThicknessMm, "radial thickness", out var radialThickness, out error)) return false;

        var profile = SelectedRingProfile ?? RingProfiles[0];
        var taperRatio = 0d;
        if (profile.Kind == JewelleryProfileKind.Tapered)
        {
            if (!TryParseRingBandNumber(RingTaperRatio, "taper ratio", out taperRatio, out error)) return false;
        }

        try
        {
            var definition = new JewelleryProfileDefinition(
                "ui-" + profile.Kind.ToString().ToLowerInvariant(),
                profile.Kind,
                taperRatio);
            parameters = new RingBandParameters(
                Length.From(innerDiameter, LengthUnit.Millimeters),
                Length.From(bandWidth, LengthUnit.Millimeters),
                Length.From(radialThickness, LengthUnit.Millimeters),
                definition,
                RingDisplayName.Trim(),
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
            error = validation.Errors.FirstOrDefault()?.Message ?? "Ring parameters do not pass domain validation.";
            parameters = null;
            return false;
        }
        return true;
    }

    private static bool TryParseRingBandNumber(string text, string field, out double value, out string? error)
    {
        error = null;
        value = 0d;
        if (!double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            double.IsNaN(value) || double.IsInfinity(value))
        {
            error = $"The {field} must be a finite number (use a dot as the decimal separator).";
            return false;
        }
        if (value <= 0d)
        {
            error = $"The {field} must be greater than zero.";
            return false;
        }
        return true;
    }

    private static string BuildRingReadout(RingBandParameters parameters)
    {
        var inner = parameters.InnerDiameter;
        var outer = parameters.OuterDiameter;
        var circumference = RingSize.InnerCircumference(inner);
        string isoText;
        string usText;
        try { isoText = RingSize.FromInnerDiameter(inner, RingSizeScale.IsoCircumferenceMillimeters).Value.ToString("0.#", CultureInfo.InvariantCulture) + " mm"; }
        catch (DomainValidationException) { isoText = "n/a"; }
        try { usText = RingSize.FromInnerDiameter(inner, RingSizeScale.UsCanada).Value.ToString("0.#", CultureInfo.InvariantCulture); }
        catch (DomainValidationException) { usText = "n/a"; }

        return string.Create(CultureInfo.InvariantCulture,
            $"Inner Ø {inner.Millimeters:0.###} mm · outer Ø {outer.Millimeters:0.###} mm · circumference {circumference.Millimeters:0.###} mm · ISO {isoText} · US {usText}");
    }

    private static string CreateRingApprovalId()
    {
        var material = Encoding.UTF8.GetBytes($"JJ-JEWEL-CAD|ring-approval|{Guid.NewGuid():N}|{DateTimeOffset.UtcNow.UtcTicks.ToString(CultureInfo.InvariantCulture)}");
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

    private async Task ExecuteRingBandMutationAsync(JewelleryModellingOperationKind operation, CancellationToken cancellationToken)
    {
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
            throw new InvalidOperationException("Open a document in Rhino 8 before running a ring band operation.");
        if (!TryParseRingBandIds(out var ids, out var idError))
        {
            Status = idError ?? "Design and component identifiers must be GUIDs.";
            RingLastResult = Status;
            return;
        }
        if (!TryBuildRingParameters(out var parameters, out var parameterError) || parameters is null)
        {
            Status = parameterError ?? "Ring parameters are invalid.";
            RingLastResult = Status;
            return;
        }

        if (!RingWorkflowReviewed || !_ringWorkflowReady || document.DocumentId != _ringWorkflowDocumentId || document.Revision != _ringWorkflowRevision)
            throw new InvalidOperationException("Ring inputs/context need fresh workflow review and dimension-source confirmation.");
        var verb = operation == JewelleryModellingOperationKind.CreateRingBand ? "Create" : "Regenerate";
        var confirmation =
            $"{verb} ring band '{parameters.DisplayName}' in Rhino document '{document.Name}' (revision {document.Revision}).\n\n" +
            $"Design {ids.DesignId}\nComponent {ids.ComponentId}\n" +
            $"Inner Ø {parameters.InnerDiameter.Millimeters:0.###} mm · width {parameters.BandWidth.Millimeters:0.###} mm · thickness {parameters.RadialThickness.Millimeters:0.###} mm\n" +
            $"Profile {parameters.Profile.Kind}\n\n" +
            "Rhino replaces only the managed component geometry after the new ring solid passes validation. Continue?";
        var confirmed = await _userInteraction.ConfirmAsync($"{verb} ring band in Rhino", confirmation, cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            Status = $"{verb} canceled. No Rhino operation was sent.";
            RingLastResult = Status;
            return;
        }

        if (!RingWorkflowReviewed || !_ringWorkflowReady) throw new InvalidOperationException("Ring inputs changed during confirmation; review again.");
        var approvalId = CreateRingApprovalId();
        var request = new JewelleryModellingRequest(
            operation,
            document.DocumentId,
            document.Revision,
            ids.DesignId,
            ids.ComponentId,
            approvalId,
            parameters);
        await WriteRingAuditAsync("ring.band.approved", ids, cancellationToken).ConfigureAwait(true);

        Status = $"{verb}ing ring band in Rhino 8…";
        var result = await _ringBand.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
        await WriteRingAuditAsync(result.Succeeded ? "ring.band.completed" : "ring.band.failed", ids, cancellationToken).ConfigureAwait(true);
        ReportRingResult(verb, result);
        if (result.Succeeded)
            UpdateRhinoStatus(await _rhino.GetSessionAsync(cancellationToken).ConfigureAwait(true));
    }

    private async Task InspectRingBandAsync(CancellationToken cancellationToken)
    {
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
            throw new InvalidOperationException("Open a document in Rhino 8 before inspecting a ring band.");
        if (!TryParseRingBandIds(out var ids, out var idError))
        {
            Status = idError ?? "Design and component identifiers must be GUIDs.";
            RingLastResult = Status;
            return;
        }

        Status = "Inspecting ring band in Rhino 8…";
        var request = new JewelleryModellingRequest(
            JewelleryModellingOperationKind.InspectRingBand,
            document.DocumentId,
            document.Revision,
            ids.DesignId,
            ids.ComponentId);
        var result = await _ringBand.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
        ReportRingResult("Inspect", result);
    }

    private void ReportRingResult(string verb, JewelleryModellingResult result)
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
            if (result.PersistedParameters is { } persisted)
            {
                builder.Append(" Persisted parameters v").Append(persisted.ParameterVersion.ToString(CultureInfo.InvariantCulture))
                    .Append(": inner Ø ").Append(persisted.InnerDiameter.Millimeters.ToString("0.###", CultureInfo.InvariantCulture)).Append(" mm, width ")
                    .Append(persisted.BandWidth.Millimeters.ToString("0.###", CultureInfo.InvariantCulture)).Append(" mm, thickness ")
                    .Append(persisted.RadialThickness.Millimeters.ToString("0.###", CultureInfo.InvariantCulture)).Append(" mm, profile ")
                    .Append(persisted.Profile.Kind).Append('.');
            }
            if (warnings.Length > 0) builder.Append(" Warnings: ").Append(warnings);
            RingLastResult = builder.ToString();
            Status = RingLastResult;
            IsStatusError = false;
            return;
        }

        if (!result.OutcomeKnown)
        {
            RingLastResult = $"{verb} outcome is unknown ({result.ErrorCode}). {result.Message} Inspect the Rhino document before retrying.";
            Status = RingLastResult;
            IsStatusError = true;
            return;
        }

        RingLastResult = $"{verb} failed ({result.ErrorCode}). {result.Message}" + (warnings.Length > 0 ? $" Warnings: {warnings}" : string.Empty);
        Status = RingLastResult;
        IsStatusError = true;
    }

    private async Task WriteRingAuditAsync(string action, (string DesignId, string ComponentId) ids, CancellationToken cancellationToken)
    {
        try
        {
            await _ringAuditLog.WriteAsync(
                new AuditEvent(
                    Guid.NewGuid().ToString("N"),
                    "local-customer",
                    action,
                    "JewelleryRingBand",
                    ids.ComponentId,
                    ids.DesignId,
                    DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Could not persist the {Action} ring band audit event.", action);
        }
    }
}
