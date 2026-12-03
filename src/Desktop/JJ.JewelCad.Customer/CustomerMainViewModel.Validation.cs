using System.Globalization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// Manufacturing validation workspace.
///
/// The rules live in the domain and the measurements come from the Rhino host; this partial only moves a request out and a
/// result back in. It deliberately cannot compute a verdict: every label it shows came from a <see cref="RhinoValidationResult"/>
/// the host produced, including the disclaimer.
///
/// The runner is nullable. When the app is not connected to a host, or a build has no validation transport wired, the command
/// reports that plainly instead of appearing to succeed. There is no local fallback that "validates" a model without measuring
/// it, because such a fallback would be a passing result with nothing behind it.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private ValidationWorkspaceViewModel? _validationWorkspace;
    private Func<RhinoValidationRequest, CancellationToken, Task<RhinoValidationResult?>>? _validationRunner;
    private string _validationStatus = "No manufacturing check has run in this session.";
    private string _validationSeverityFilterLabel = "All findings";
    private string? _validationProfileId;
    private bool _validationIncludeAssembly;
    private string _validationReadout =
        "Run a check to measure the model's walls, clearances and setting geometry against a manufacturing profile.";

    /// <summary>
    /// The workspace view model, created on first use.
    ///
    /// It is built lazily so that constructing the main view model never depends on a host connection: a user who is not
    /// connected can still open the app.
    /// </summary>
    public ValidationWorkspaceViewModel ValidationWorkspace =>
        _validationWorkspace ??= new ValidationWorkspaceViewModel(
            (request, cancellationToken) => RunValidationAsync(request, cancellationToken), ReportValidationError);

    /// <summary>The profile to validate against, or empty to inspect geometry only.</summary>
    public string? ValidationProfileId
    {
        get => _validationProfileId;
        set
        {
            if (!SetProperty(ref _validationProfileId, string.IsNullOrWhiteSpace(value) ? null : value)) return;
            RaisePropertyChanged(nameof(ValidationProfileSummary));
        }
    }

    /// <summary>True when the run should cover the whole assembly rather than one body.</summary>
    public bool ValidationIncludeAssembly
    {
        get => _validationIncludeAssembly;
        set
        {
            if (!SetProperty(ref _validationIncludeAssembly, value)) return;
            RaisePropertyChanged(nameof(ValidationProfileSummary));
        }
    }

    public string ValidationProfileSummary => _validationProfileId is null
        ? "No profile selected: only geometry integrity will be checked, and every rule will report a coverage gap."
        : $"Profile {_validationProfileId}" + (_validationIncludeAssembly ? " \u00b7 whole assembly" : " \u00b7 current selection");

    /// <summary>What the validation last did, in the user's terms. Never a bare "done".</summary>
    public string ValidationStatus
    {
        get => _validationStatus;
        private set => SetProperty(ref _validationStatus, value);
    }

    /// <summary>The headline readout: the verdict, the counts and the disclaimer, as the host reported them.</summary>
    public string ValidationReadout
    {
        get => _validationReadout;
        private set => SetProperty(ref _validationReadout, value);
    }

    /// <summary>The severity filter currently applied to the findings list.</summary>
    public string ValidationSeverityFilterLabel
    {
        get => _validationSeverityFilterLabel;
        private set => SetProperty(ref _validationSeverityFilterLabel, value);
    }

    /// <summary>True when a validation transport has been supplied by the host of this view model.</summary>
    public bool IsValidationAvailable => _validationRunner is not null;

    /// <summary>
    /// Supplies the transport that sends a request to Rhino and returns its result.
    ///
    /// Injection rather than a constructor dependency for two reasons: it keeps the main constructor stable for the many
    /// existing call sites and tests, and it lets a test substitute a transport without a host. Passing null disables the
    /// command, and the command then says the feature is unavailable rather than doing nothing.
    /// </summary>
    public void AttachValidationTransport(
        Func<RhinoValidationRequest, CancellationToken, Task<RhinoValidationResult?>> runner)
    {
        _validationRunner = runner;
        RaisePropertyChanged(nameof(IsValidationAvailable));
        RaisePropertyChanged(nameof(ValidationProfileSummary));
        ValidateDocumentCommand.RaiseCanExecuteChanged();
        if (runner is null)
            ValidationStatus = "Manufacturing validation is unavailable in this build: no Rhino transport is connected.";
    }

    /// <summary>Cycles the findings filter so the user can narrow the list without a separate control binding.</summary>
    public void CycleValidationFilter()
    {
        var next = ValidationWorkspace.SeverityFilter switch
        {
            ValidationSeverityFilter.All => ValidationSeverityFilter.WarningsAndErrors,
            ValidationSeverityFilter.WarningsAndErrors => ValidationSeverityFilter.ErrorsOnly,
            ValidationSeverityFilter.ErrorsOnly => ValidationSeverityFilter.ProblemsOnly,
            _ => ValidationSeverityFilter.All
        };

        ValidationWorkspace.SeverityFilter = next;
        ValidationSeverityFilterLabel = next switch
        {
            ValidationSeverityFilter.All => "All findings",
            ValidationSeverityFilter.WarningsAndErrors => "Warnings and errors",
            ValidationSeverityFilter.ErrorsOnly => "Errors only",
            _ => "Everything that is not a pass"
        };
    }

    /// <summary>Compares the current run with the previous one.</summary>
    public void CompareValidationRuns()
    {
        ValidationWorkspace.Compare();
        ValidationStatus = ValidationWorkspace.Comparison is { } comparison
            ? comparison.Summary
            : "There is nothing to compare yet: a comparison needs two completed runs.";
    }

    private async Task ValidateDocumentAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_validationRunner is null)
        {
            // The button must say why rather than silently doing nothing.
            ValidationStatus =
                "Manufacturing validation is unavailable in this build: no Rhino transport is connected, so no check was run.";
            return;
        }

        // A request whose scope and operation disagree is rejected by the contract, so the scope is derived from the same
        // choice the operation is: the two cannot drift apart here.
        var operation = _validationIncludeAssembly
            ? RhinoValidationOperationKind.ValidateAssembly
            : RhinoValidationOperationKind.ValidateSelection;
        var scope = _validationIncludeAssembly
            ? RhinoValidationScope.Assembly
            : RhinoValidationScope.Selection;

        RhinoValidationRequest request;
        try
        {
            request = new RhinoValidationRequest(
                operation,
                scope,
                profileId: _validationProfileId,
                categoryHint: null,
                thinWallThresholdMillimeters: DefaultThinWallThreshold);
        }
        catch (ArgumentException exception)
        {
            ValidationStatus = "The check could not be requested: " + exception.Message;
            return;
        }

        ValidationStatus = "Checking the model. This measures the live geometry and can take a moment on a large assembly.";
        await ValidationWorkspace.RunAsync(request, cancellationToken).ConfigureAwait(true);

        var current = ValidationWorkspace.Current;
        if (current is null)
        {
            ValidationReadout = "No result. The check did not complete, so nothing is known about this model from this run.";
            ValidationStatus = ValidationWorkspace.StatusMessage ?? ValidationStatus;
            return;
        }

        ValidationReadout =
            current.VerdictLabel + Environment.NewLine +
            current.Summary + Environment.NewLine +
            current.Provenance + Environment.NewLine + Environment.NewLine +
            current.Disclaimer;

        ValidationStatus = ValidationWorkspace.StatusMessage ??
            "The check completed. Read the verdict and the findings; the disclaimer says what this result does and does not mean.";
    }

    private Task OpenValidationWorkspaceAsync(CancellationToken cancellationToken)
    {
        // Opening the workspace does not require a transport: a user can open it to read the last run.
        ValidationStatus = "Validation workspace ready. " +
            (IsValidationAvailable
                ? "Run a check to populate it."
                : "Manufacturing validation is unavailable in this build, so a new check cannot be run.");
        return Task.CompletedTask;
    }

    private async Task<RhinoValidationResult?> RunValidationAsync(
        RhinoValidationRequest request, CancellationToken cancellationToken)
    {
        if (_validationRunner is null) return null;
        return await _validationRunner(request, cancellationToken).ConfigureAwait(true);
    }

    private void ReportValidationError(string code, string message) =>
        ValidationStatus = $"{code}: {message}";

    /// <summary>
    /// The wall threshold used when the user has not chosen one.
    ///
    /// It is the casting-ring guidance value from the shipped profile, used only to decide which samples are grouped into a
    /// thin region. It is not a claim that 0.8 mm is sufficient for this design; the profile's own rule makes that call and
    /// reports the limit it used.
    /// </summary>
    private const double DefaultThinWallThreshold = 0.8d;

    /// <summary>A short, culture-invariant description of the last run's counts, for a status bar or log line.</summary>
    public string DescribeLastValidation()
    {
        var current = ValidationWorkspace.Current;
        if (current is null) return "No manufacturing check has run in this session.";

        var result = current.Result;
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0}: {1} error(s), {2} warning(s), {3} passed, {4} not checked (profile {5}).",
            current.VerdictLabel,
            result.ErrorCount,
            result.WarningCount,
            result.PassedCount,
            result.CoverageGapCount,
            result.ProfileId ?? "none");
    }
}
