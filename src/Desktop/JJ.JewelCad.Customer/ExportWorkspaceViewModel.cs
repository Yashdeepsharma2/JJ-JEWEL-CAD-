using System.Collections.ObjectModel;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Export;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>One format in the export list.</summary>
public sealed class FormatRowViewModel : ObservableObject
{
    private string _readiness;
    private string _detail;
    private long? _lastByteCount;

    public FormatRowViewModel(RhinoExportFormatStatus status)
    {
        FormatId = status.FormatId;
        DisplayName = status.DisplayName;
        Family = status.Family;
        Limitation = status.Limitation;
        _readiness = status.Readiness;
        _detail = status.Detail;
        _lastByteCount = status.LastByteCount;
    }

    public string FormatId { get; }
    public string DisplayName { get; }
    public string Family { get; }
    public string Limitation { get; }

    /// <summary>"Untested", "Verified", "Failed" or "Unavailable". Never inferred from the format merely existing.</summary>
    public string Readiness
    {
        get => _readiness;
        private set
        {
            if (!SetProperty(ref _readiness, value)) return;
            RaisePropertyChanged(nameof(IsVerified));
            RaisePropertyChanged(nameof(ReadinessLine));
        }
    }

    public string Detail
    {
        get => _detail;
        private set => SetProperty(ref _detail, value);
    }

    public long? LastByteCount
    {
        get => _lastByteCount;
        private set
        {
            if (!SetProperty(ref _lastByteCount, value)) return;
            RaisePropertyChanged(nameof(ReadinessLine));
        }
    }

    public bool IsVerified => string.Equals(Readiness, "Verified", StringComparison.Ordinal);

    /// <summary>Whether this is native editable CAD rather than a mesh. The distinction the brief requires.</summary>
    public bool IsEditable => string.Equals(Family, "EditableModel", StringComparison.Ordinal);

    public string FamilyLabel => Family switch
    {
        "EditableModel" => "editable CAD",
        "Mesh" => "mesh only",
        "Drawing" => "2D drawing",
        _ => Family
    };

    /// <summary>The line a user reads. Phrased so "not yet tested" cannot be mistaken for a fault or a tick.</summary>
    public string ReadinessLine => Readiness switch
    {
        "Verified" => LastByteCount is { } bytes ? $"verified · last write {bytes:N0} bytes" : "verified on this machine",
        "Failed" => "failed on this machine",
        "Unavailable" => "not available here",
        _ => "not yet tested"
    };

    public void Update(RhinoExportFormatStatus status)
    {
        Readiness = status.Readiness;
        Detail = status.Detail;
        LastByteCount = status.LastByteCount;
    }
}

/// <summary>One issue or finding, flattened for a list.</summary>
public sealed class ExportFindingRowViewModel
{
    public ExportFindingRowViewModel(string title, string severity, string detail, string? action = null)
    {
        Title = title ?? string.Empty;
        Severity = severity ?? string.Empty;
        Detail = detail ?? string.Empty;
        Action = action ?? string.Empty;
    }

    public string Title { get; }
    public string Severity { get; }
    public string Detail { get; }
    public string Action { get; }

    /// <summary>Whether this row is a check that did not run, which must never look like a pass.</summary>
    public bool IsNotEvaluated =>
        Severity is "NotEvaluated" or "NoLimitInProfile" or "NotSupportedBySdk";

    public bool IsBlocking => string.Equals(Severity, "Blocking", StringComparison.Ordinal) ||
                              string.Equals(Severity, "Failed", StringComparison.Ordinal);

    public string Display => string.IsNullOrWhiteSpace(Action) ? $"{Title}: {Detail}" : $"{Title}: {Detail} {Action}";
}

/// <summary>
/// The export and manufacturing workspace.
///
/// <para><b>What this screen is for.</b> Getting a design out of the app and to someone who will make it. That means three things the brief insists on and
/// this view model is built around:</para>
///
/// <list type="number">
/// <item>An export is not real until a file exists. The workspace shows the byte count it was told, and refuses to display a success with no file.</item>
/// <item>Editable CAD and mesh-only exchange are different things, and the list says which is which without being asked.</item>
/// <item>Validation is not approval. The refusal sentence travels with every result, because the user is about to send this somewhere.</item>
/// </list>
///
/// <para><b>What it will not show.</b> A green tick for a format nobody exported. The readiness column is fed from the host, which only reports Verified
/// after writing a non-empty file; the initial state is "not yet tested" for every format, which is what a fresh session actually knows.</para>
/// </summary>
public sealed class ExportWorkspaceViewModel : ObservableObject
{
    private readonly Func<RhinoExportRequest, CancellationToken, Task<RhinoExportResult?>>? _send;
    private readonly Action<string, string>? _reportError;
    private readonly Func<string?>? _pickOutputDirectory;
    private readonly Action<string>? _openFolder;
    private readonly ObservableCollection<FormatRowViewModel> _formats = new();
    private readonly ObservableCollection<ExportFindingRowViewModel> _findings = new();
    private readonly ObservableCollection<string> _warnings = new();

    private string? _documentId;
    private string _outputFolder = string.Empty;
    private string _fileName = "design";
    private string _selectedFormatId = "step";
    private string _meshPreset = "Standard";
    private bool _selectionOnly;
    private bool _isBusy;
    private string _statusMessage = "No export has run yet. Choose a format and a folder.";
    private string? _lastFilePath;
    private long _lastByteCount;
    private string _meshSummary = string.Empty;
    private string _validationSummary = string.Empty;
    private bool _lastValidationWasClean;

    /// <summary>
    /// Builds the workspace.
    ///
    /// Delegates rather than an interface, matching the rendering workspace: the desktop is the only caller, and a delegate keeps the view model
    /// testable without a fake that has to implement everything a gateway could do.
    /// </summary>
    public ExportWorkspaceViewModel(
        Func<RhinoExportRequest, CancellationToken, Task<RhinoExportResult?>>? send = null,
        Action<string, string>? reportError = null,
        Func<string?>? pickOutputDirectory = null,
        Action<string>? openFolder = null)
    {
        _send = send;
        _reportError = reportError;
        _pickOutputDirectory = pickOutputDirectory;
        _openFolder = openFolder;

        Formats = new ReadOnlyObservableCollection<FormatRowViewModel>(_formats);
        Findings = new ReadOnlyObservableCollection<ExportFindingRowViewModel>(_findings);
        Warnings = new ReadOnlyObservableCollection<string>(_warnings);

        RefreshCapabilitiesCommand = new AsyncRelayCommand(_ => RefreshCapabilitiesAsync(), () => !IsBusy);
        ChooseFolderCommand = new RelayCommand(ChooseFolder, () => _pickOutputDirectory is not null && !IsBusy);
        ExportCommand = new AsyncRelayCommand(_ => ExportAsync(), () => CanExport);
        ValidateMeshesCommand = new AsyncRelayCommand(_ => ValidateMeshesAsync(), () => !IsBusy && HasDocument);
        ValidateManufacturingCommand = new AsyncRelayCommand(_ => ValidateManufacturingAsync(), () => !IsBusy && HasDocument);
        VerifyLastFileCommand = new AsyncRelayCommand(_ => VerifyLastFileAsync(), () => !IsBusy && LastFilePath is not null && IsThreeDm);
        OpenLastFileFolderCommand = new RelayCommand(OpenLastFileFolder, () => LastFilePath is not null);
        CycleMeshPresetCommand = new RelayCommand(CycleMeshPreset, () => true);

        _formats.Add(new FormatRowViewModel(new RhinoExportFormatStatus("step", "STEP", "EditableModel", "Untested",
            "Ask the host for the real state.", "Not yet checked.")));
    }

    public ReadOnlyObservableCollection<FormatRowViewModel> Formats { get; }
    public ReadOnlyObservableCollection<ExportFindingRowViewModel> Findings { get; }
    public ReadOnlyObservableCollection<string> Warnings { get; }

    public AsyncRelayCommand RefreshCapabilitiesCommand { get; }
    public RelayCommand ChooseFolderCommand { get; }
    public AsyncRelayCommand ExportCommand { get; }
    public AsyncRelayCommand ValidateMeshesCommand { get; }
    public AsyncRelayCommand ValidateManufacturingCommand { get; }
    public AsyncRelayCommand VerifyLastFileCommand { get; }
    public RelayCommand OpenLastFileFolderCommand { get; }
    public RelayCommand CycleMeshPresetCommand { get; }

    public string Title => "Export and manufacturing";

    /// <summary>
    /// The sentence that sits at the top of the screen and never changes.
    ///
    /// Not a hint, not a tooltip: the brief requires that a validation result is never presented as a manufacturing guarantee, and the cheapest way to
    /// keep that promise is to have the refusal on screen whether or not a validation has run.
    /// </summary>
    public string StandingRefusal => ManufacturingValidationReport.GuaranteeRefusal;

    public string SlicingRefusal =>
        "This screen exports geometry and checks that it fits a build volume. It does not slice, and it produces no printer file. " +
        "Slicing, supports and print time come from your printer's own software.";

    public string? DocumentId
    {
        get => _documentId;
        set
        {
            if (!SetProperty(ref _documentId, value)) return;
            RaisePropertyChanged(nameof(HasDocument));
            ExportCommand.RaiseCanExecuteChanged();
            ValidateMeshesCommand.RaiseCanExecuteChanged();
            ValidateManufacturingCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasDocument => !string.IsNullOrWhiteSpace(_documentId);

    public string OutputFolder
    {
        get => _outputFolder;
        private set
        {
            if (!SetProperty(ref _outputFolder, value)) return;
            RaisePropertyChanged(nameof(HasOutputFolder));
            RaisePropertyChanged(nameof(TargetPath));
            ExportCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasOutputFolder => !string.IsNullOrWhiteSpace(_outputFolder);

    public string FileName
    {
        get => _fileName;
        set
        {
            if (!SetProperty(ref _fileName, value)) return;
            RaisePropertyChanged(nameof(TargetPath));
            ExportCommand.RaiseCanExecuteChanged();
        }
    }

    public string SelectedFormatId
    {
        get => _selectedFormatId;
        set
        {
            if (!SetProperty(ref _selectedFormatId, value)) return;
            RaisePropertyChanged(nameof(TargetPath));
            RaisePropertyChanged(nameof(SelectedFormatHandoff));
            RaisePropertyChanged(nameof(SelectedFormatFamily));
            RaisePropertyChanged(nameof(IsThreeDm));
            ExportCommand.RaiseCanExecuteChanged();
            VerifyLastFileCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>What the recipient will be able to do with the chosen format. Refreshed when the format changes.</summary>
    public string SelectedFormatHandoff => ExportFormatMatrix.ExplainHandoff(_selectedFormatId);

    public string SelectedFormatFamily => ExportFormats.ById(_selectedFormatId) is { } format
        ? format.Family switch
        {
            ExportFormatFamily.EditableModel => "editable CAD",
            ExportFormatFamily.Mesh => "mesh only",
            _ => "2D drawing"
        }
        : "unknown";

    /// <summary>The full path the next export will write, so a user can see it before it happens.</summary>
    public string TargetPath
    {
        get
        {
            var format = ExportFormats.ById(_selectedFormatId);
            if (format is null || !HasOutputFolder) return "Choose a folder.";

            var name = string.IsNullOrWhiteSpace(_fileName) ? "design" : _fileName.Trim();
            return System.IO.Path.Combine(_outputFolder, name + "." + format.PrimaryExtension);
        }
    }

    public string MeshPreset
    {
        get => _meshPreset;
        private set
        {
            if (!SetProperty(ref _meshPreset, value)) return;
            RaisePropertyChanged(nameof(MeshPresetDescription));
        }
    }

    public string MeshPresetDescription
    {
        get
        {
            var preset = MeshPreset switch
            {
                "Draft" => MeshDensityPreset.Draft,
                "High" => MeshDensityPreset.High,
                _ => MeshDensityPreset.Standard
            };

            var settings = MeshPreparationSettings.ForPreset(preset);
            var suffix = settings.IsSuitableForPrinting
                ? string.Empty
                : " Draft is for checking shape, not for printing.";

            return settings.Description + suffix;
        }
    }

    public bool SelectionOnly
    {
        get => _selectionOnly;
        set
        {
            if (!SetProperty(ref _selectionOnly, value)) return;
            RaisePropertyChanged(nameof(ScopeDescription));
        }
    }

    public string ScopeDescription => _selectionOnly
        ? "Only the objects selected in Rhino will be written."
        : "Everything in the document will be written.";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            ExportCommand.RaiseCanExecuteChanged();
            ValidateMeshesCommand.RaiseCanExecuteChanged();
            ValidateManufacturingCommand.RaiseCanExecuteChanged();
            RefreshCapabilitiesCommand.RaiseCanExecuteChanged();
            VerifyLastFileCommand.RaiseCanExecuteChanged();
        }
    }

    public bool CanExport => !IsBusy && HasDocument && HasOutputFolder && !string.IsNullOrWhiteSpace(_fileName);

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string? LastFilePath
    {
        get => _lastFilePath;
        private set
        {
            if (!SetProperty(ref _lastFilePath, value)) return;
            RaisePropertyChanged(nameof(HasLastFile));
            RaisePropertyChanged(nameof(IsThreeDm));
            OpenLastFileFolderCommand.RaiseCanExecuteChanged();
            VerifyLastFileCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasLastFile => !string.IsNullOrWhiteSpace(_lastFilePath);

    /// <summary>Whether the last file can be reopened for verification. Only 3dm is readable by this build.</summary>
    public bool IsThreeDm => string.Equals(System.IO.Path.GetExtension(_lastFilePath) ?? string.Empty, ".3dm", StringComparison.OrdinalIgnoreCase);

    public long LastByteCount
    {
        get => _lastByteCount;
        private set
        {
            if (!SetProperty(ref _lastByteCount, value)) return;
            RaisePropertyChanged(nameof(LastFileSummary));
        }
    }

    public string LastFileSummary => HasLastFile
        ? $"{System.IO.Path.GetFileName(_lastFilePath)} · {_lastByteCount:N0} bytes"
        : "Nothing exported yet.";

    public string MeshSummary
    {
        get => _meshSummary;
        private set => SetProperty(ref _meshSummary, value);
    }

    public string ValidationSummary
    {
        get => _validationSummary;
        private set => SetProperty(ref _validationSummary, value);
    }

    /// <summary>Whether the last validation had nothing wrong with it. False when any check did not run.</summary>
    public bool LastValidationWasClean
    {
        get => _lastValidationWasClean;
        private set
        {
            if (!SetProperty(ref _lastValidationWasClean, value)) return;
            RaisePropertyChanged(nameof(ValidationHeadline));
        }
    }

    public string ValidationHeadline => _lastValidationWasClean
        ? "Every check that could run, ran and passed."
        : "Some checks did not run or did not pass. Read the list before sending this to anyone.";

    private async Task RefreshCapabilitiesAsync()
    {
        if (!HasDocument) return;

        IsBusy = true;

        try
        {
            var request = new RhinoExportRequest(_documentId!, RhinoExportOperationKind.Capabilities);
            if (await SendAsync(request).ConfigureAwait(true) is not { Succeeded: true } result)
            {
                StatusMessage = "The host did not report its export formats.";
                return;
            }

            _formats.Clear();
            foreach (var status in result.Formats) _formats.Add(new FormatRowViewModel(status));

            ReplaceWarnings(result.Warnings);
            StatusMessage = result.Formats.Count(status => status.Readiness == "Verified") is var verified && verified > 0
                ? $"{verified} of {result.Formats.Count} formats verified on this machine."
                : $"{result.Formats.Count} formats listed. None has been exported to yet, so none is marked verified.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExportAsync()
    {
        if (!CanExport) return;

        IsBusy = true;
        StatusMessage = "Exporting…";

        try
        {
            var request = new RhinoExportRequest(
                _documentId!,
                RhinoExportOperationKind.ExportFile,
                filePath: TargetPath,
                formatId: _selectedFormatId,
                selectionOnly: _selectionOnly,
                meshPreset: _meshPreset);

            var result = await SendAsync(request).ConfigureAwait(true);

            if (result is null || !result.Succeeded || result.File is null)
            {
                // No file means the export did not happen, whatever the message says. The status line carries the reason and the last-file
                // panel is deliberately left alone, so a previous success cannot be mistaken for this one.
                StatusMessage = result?.FailureReason ?? "The export did not produce a file.";
                ReplaceWarnings(result?.Warnings);
                return;
            }

            LastFilePath = result.File.FilePath;
            LastByteCount = result.File.ByteCount;

            ReplaceWarnings(result.Warnings);

            StatusMessage =
                $"Wrote {System.IO.Path.GetFileName(result.File.FilePath)}, {result.File.ByteCount:N0} bytes, " +
                $"{result.File.ObjectCount} object(s), at {result.File.WrittenAtUtc}.";

            // The format list is only as good as the evidence, and this is new evidence.
            if (_formats.FirstOrDefault(row => row.FormatId == result.File.FormatId) is { } row)
            {
                row.Update(new RhinoExportFormatStatus(row.FormatId, row.DisplayName, row.Family, "Verified",
                    "An export produced a non-empty file.", row.Limitation, result.File.ByteCount));
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ValidateMeshesAsync()
    {
        if (!HasDocument) return;

        IsBusy = true;

        try
        {
            var request = new RhinoExportRequest(_documentId!, RhinoExportOperationKind.ValidateMeshes, meshPreset: _meshPreset);
            var result = await SendAsync(request).ConfigureAwait(true);

            if (result?.MeshValidation is not { } mesh)
            {
                MeshSummary = result?.FailureReason ?? "The mesh validation did not run.";
                _findings.Clear();
                return;
            }

            ApplyMeshValidation(mesh, result.Warnings);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ValidateManufacturingAsync()
    {
        if (!HasDocument) return;

        IsBusy = true;

        try
        {
            // A profile is required, and the workspace sends the shipped template rather than an invented one. Every limit is blank, so every check
            // reports "no limit in profile" and the user is told to enter their provider's numbers rather than shown a pass.
            var profile = new RhinoManufacturingProfileDto(
                "jj.profile.castable-resin.template",
                "Castable resin (template)",
                1,
                "Unspecified",
                "CastableResin");

            var request = new RhinoExportRequest(
                _documentId!,
                RhinoExportOperationKind.ValidateManufacturing,
                meshPreset: _meshPreset,
                profile: profile);

            var result = await SendAsync(request).ConfigureAwait(true);

            if (result?.ManufacturingValidation is not { } validation)
            {
                ValidationSummary = result?.FailureReason ?? "The manufacturing validation did not run.";
                _findings.Clear();
                LastValidationWasClean = false;
                return;
            }

            if (result.MeshValidation is { } mesh) ApplyMeshValidation(mesh, null);

            ApplyManufacturingValidation(validation);
            ReplaceWarnings(result.Warnings);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task VerifyLastFileAsync()
    {
        if (!HasDocument || LastFilePath is null) return;

        IsBusy = true;

        try
        {
            var request = new RhinoExportRequest(_documentId!, RhinoExportOperationKind.VerifyWritten, filePath: LastFilePath);
            var result = await SendAsync(request).ConfigureAwait(true);

            if (result?.Verification is not { Reopened: true } verification)
            {
                StatusMessage = result?.FailureReason ?? "The file could not be reopened.";
                return;
            }

            StatusMessage =
                $"Reopened {System.IO.Path.GetFileName(verification.FilePath)}: {verification.ObjectCount} object(s), " +
                $"{verification.SizeXmm:0.##} × {verification.SizeYmm:0.##} × {verification.SizeZmm:0.##} mm.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyMeshValidation(RhinoMeshValidationDto mesh, IEnumerable<string>? warnings)
    {
        _findings.Clear();

        foreach (var issue in mesh.Issues)
        {
            _findings.Add(new ExportFindingRowViewModel(
                $"{issue.Kind.Replace("NotEvaluated", "Not evaluated")} — {issue.ObjectName}",
                issue.Severity,
                issue.Description,
                issue.SuggestedAction));
        }

        // A check that did not run is listed, not omitted. The skipped list is the whole point of tracking it.
        foreach (var skipped in mesh.SkippedChecks)
        {
            _findings.Add(new ExportFindingRowViewModel(
                "Check not run",
                "NotEvaluated",
                $"'{skipped}' did not run for this validation, so it says nothing about the design."));
        }

        MeshSummary =
            $"{mesh.ObjectCount} object(s), {mesh.FaceCount:N0} faces, {mesh.VertexCount:N0} vertices, " +
            $"{mesh.VolumeCubicMillimetres:N2} mm³. {mesh.ChecksRun.Count} check(s) ran, {mesh.SkippedChecks.Count} did not.";

        if (warnings is not null) ReplaceWarnings(warnings);
    }

    private void ApplyManufacturingValidation(RhinoManufacturingValidationDto validation)
    {
        foreach (var finding in validation.Findings)
        {
            _findings.Add(new ExportFindingRowViewModel(
                finding.CheckName,
                finding.Result,
                finding.Description,
                finding.SuggestedAction));
        }

        var passed = validation.Findings.Count(finding => finding.Result == "Passed");
        var failed = validation.Findings.Count(finding => finding.Result == "Failed");
        var notChecked = validation.Findings.Count(finding => finding.Result is "NotEvaluated" or "NoLimitInProfile" or "NotSupportedBySdk");

        ValidationSummary =
            $"Against {validation.ProfileName} v{validation.ProfileVersion} ({validation.ProfileProvenance}): " +
            $"{passed} passed, {failed} failed, {notChecked} not checked.";

        // Clean means no failure AND nothing left unchecked. A report with three passes and four "not checked" is not clean, and the headline says so.
        LastValidationWasClean = failed == 0 && notChecked == 0 && passed > 0;
    }

    /// <summary>Sends one request, turning a thrown failure into a message rather than an unhandled task exception.</summary>
    private async Task<RhinoExportResult?> SendAsync(RhinoExportRequest request)
    {
        if (_send is null)
        {
            StatusMessage = "This window is not connected to Rhino, so nothing can be exported.";
            return null;
        }

        try
        {
            return await _send(request, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _reportError?.Invoke("Export", exception.Message);
            StatusMessage = "The export request could not be sent: " + exception.Message;
            return null;
        }
    }

    private void ReplaceWarnings(IEnumerable<string>? warnings)
    {
        _warnings.Clear();

        if (warnings is null) return;

        foreach (var warning in warnings.Where(text => !string.IsNullOrWhiteSpace(text)).Distinct(StringComparer.Ordinal))
            _warnings.Add(warning);
    }

    private void ChooseFolder()
    {
        if (_pickOutputDirectory is null) return;

        var chosen = _pickOutputDirectory();

        if (!string.IsNullOrWhiteSpace(chosen)) OutputFolder = chosen.Trim();
    }

    private void OpenLastFileFolder()
    {
        if (LastFilePath is null || _openFolder is null) return;

        var folder = System.IO.Path.GetDirectoryName(LastFilePath);

        if (!string.IsNullOrWhiteSpace(folder)) _openFolder(folder);
    }

    private void CycleMeshPreset()
    {
        // Draft is deliberately in the cycle: a user may want a fast preview. Its unsuitability for printing is in the description, not hidden by
        // removing the option.
        MeshPreset = MeshPreset switch
        {
            "Draft" => "Standard",
            "Standard" => "High",
            _ => "Draft"
        };
    }
}
