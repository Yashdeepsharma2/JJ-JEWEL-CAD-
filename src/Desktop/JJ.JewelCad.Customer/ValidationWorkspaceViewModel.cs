using System.Collections.ObjectModel;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The validation workspace: run a check, read the result, filter it, compare two runs.
///
/// The view model holds no rules and no measurements of its own. Everything it displays came back from the host in a
/// <see cref="RhinoValidationResult"/>, including the verdict, the counts and the disclaimer. It is deliberately incapable of
/// producing a verdict itself: a UI that could compute "looks fine" from the absence of a result would be the exact failure
/// the whole engine is built to avoid.
/// </summary>
public sealed class ValidationWorkspaceViewModel : ObservableObject
{
    private readonly Func<RhinoValidationRequest, CancellationToken, Task<RhinoValidationResult?>> _runValidation;
    private readonly Action<string, string>? _reportError;

    private ValidationRunViewModel? _current;
    private ValidationRunViewModel? _previous;
    private ValidationComparisonViewModel? _comparison;
    private bool _isRunning;
    private string? _statusMessage;
    private string _filterText = string.Empty;
    private ValidationSeverityFilter _severityFilter = ValidationSeverityFilter.All;

    public ValidationWorkspaceViewModel(
        Func<RhinoValidationRequest, CancellationToken, Task<RhinoValidationResult?>> runValidation,
        Action<string, string>? reportError = null)
    {
        _runValidation = runValidation ?? throw new ArgumentNullException(nameof(runValidation));
        _reportError = reportError;
    }

    public ObservableCollection<ValidationFindingViewModel> Findings { get; } = new();

    public ValidationRunViewModel? Current
    {
        get => _current;
        private set
        {
            if (!SetProperty(ref _current, value)) return;
            RaisePropertyChanged(nameof(HasResult));
            RaisePropertyChanged(nameof(VerdictText));
            RaisePropertyChanged(nameof(VerdictExplanation));
            RaisePropertyChanged(nameof(Disclaimer));
            RaisePropertyChanged(nameof(SummaryText));
            RaisePropertyChanged(nameof(CanCompare));
        }
    }

    public ValidationRunViewModel? Previous
    {
        get => _previous;
        private set
        {
            if (!SetProperty(ref _previous, value)) return;
            RaisePropertyChanged(nameof(CanCompare));
        }
    }

    public ValidationComparisonViewModel? Comparison
    {
        get => _comparison;
        private set => SetProperty(ref _comparison, value);
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetProperty(ref _isRunning, value)) return;
            RaisePropertyChanged(nameof(StatusMessage));
        }
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (!SetProperty(ref _filterText, value)) return;
            ApplyFilter();
        }
    }

    public ValidationSeverityFilter SeverityFilter
    {
        get => _severityFilter;
        set
        {
            if (!SetProperty(ref _severityFilter, value)) return;
            ApplyFilter();
        }
    }

    public bool HasResult => _current is not null;
    public bool CanCompare => _current is not null && _previous is not null;

    /// <summary>
    /// The verdict as a short label. Empty when there is no result, never "OK": an absent result is not a pass.
    /// </summary>
    public string VerdictText => _current?.VerdictLabel ?? string.Empty;

    public string VerdictExplanation => _current?.VerdictExplanation ?? string.Empty;

    /// <summary>
    /// The host's disclaimer, shown beside the verdict.
    ///
    /// It comes from the result rather than being a constant in the view, so a build whose disclaimer changed cannot show a
    /// stale one, and removing it from the UI would be visible as an empty string rather than silently accepted.
    /// </summary>
    public string Disclaimer => _current?.Disclaimer ?? string.Empty;

    public string SummaryText => _current?.Summary ?? string.Empty;

    public int VisibleFindingCount => Findings.Count(finding => finding.IsVisible);

    public bool CanRun => !_isRunning;

    /// <summary>Runs a validation and shows it. A null result means the run failed; it is reported, never shown as a pass.</summary>
    public async Task RunAsync(RhinoValidationRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (_isRunning) return;

        IsRunning = true;
        StatusMessage = "Checking the model against the profile\u2026";
        try
        {
            var result = await _runValidation(request, cancellationToken).ConfigureAwait(true);
            if (result is null)
            {
                // No result is not a clean result. The previous run stays on screen, and the status says what happened.
                StatusMessage = "The check did not complete. Nothing is known about this model from this run.";
                _reportError?.Invoke("validation.failed", StatusMessage);
                return;
            }

            Adopt(result);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "The check was cancelled. Nothing was concluded from it.";
        }
        catch (Exception exception)
        {
            StatusMessage = "The check failed: " + exception.Message;
            _reportError?.Invoke("validation.failed", exception.Message);
        }
        finally
        {
            IsRunning = false;
            RaisePropertyChanged(nameof(CanRun));
        }
    }

    private void Adopt(RhinoValidationResult result)
    {
        // The run being replaced becomes the comparison baseline, so "compare before and after" needs no extra user action.
        if (_current is not null) Previous = _current;

        Current = new ValidationRunViewModel(result);
        Comparison = null;

        Findings.Clear();
        foreach (var finding in result.Findings)
            Findings.Add(new ValidationFindingViewModel(finding));

        StatusMessage = result.Findings.Count == 0
            ? "The check produced no findings. Treat that as a gap to investigate, not a pass."
            : null;

        ApplyFilter();
        RaisePropertyChanged(nameof(VisibleFindingCount));
    }

    /// <summary>Compares the current run with the previous one, for the before/after view.</summary>
    public void Compare()
    {
        if (_current is null || _previous is null)
        {
            Comparison = null;
            return;
        }

        Comparison = ValidationComparisonViewModel.Between(_previous.Result, _current.Result);
    }

    private void ApplyFilter()
    {
        var query = _filterText.Trim();
        foreach (var finding in Findings)
            finding.SetVisible(finding.Matches(query) && finding.PassesSeverityFilter(_severityFilter));

        RaisePropertyChanged(nameof(VisibleFindingCount));
    }
}

/// <summary>
/// Which severities the list shows.
///
/// <see cref="All"/> is the default because a passed check is information: "the wall was measured and it is 1.4 mm" answers a
/// question the user asked. <see cref="ProblemsOnly"/> and <see cref="ErrorsOnly"/> narrow it without ever turning a
/// non-passing finding into a hidden one.
/// </summary>
public enum ValidationSeverityFilter
{
    All = 0,
    ErrorsOnly = 1,
    WarningsAndErrors = 2,
    ProblemsOnly = 3
}

/// <summary>One completed run, as displayed.</summary>
public sealed class ValidationRunViewModel
{
    public ValidationRunViewModel(RhinoValidationResult result)
    {
        Result = result ?? throw new ArgumentNullException(nameof(result));
    }

    public RhinoValidationResult Result { get; }

    public string ReportId => Result.ReportId;

    public string VerdictLabel => Result.Verdict switch
    {
        "NotManufacturable" => "Not manufacturable: the geometry is not valid CAD",
        "GeometricallyValidRulesViolated" => "Valid CAD, but the model violates configured rules",
        "SatisfiesProfiledRulesWithGaps" => "Valid CAD and no rule failures, but some checks could not run",
        "SatisfiesProfiledRules" => "Valid CAD, and every configured rule that ran passed",
        _ => Result.Verdict
    };

    public string VerdictExplanation => Result.VerdictExplanation;

    public string Disclaimer => Result.Disclaimer ?? string.Empty;

    public string Summary =>
        $"{Result.ErrorCount} error(s), {Result.WarningCount} warning(s), " +
        $"{Result.InformationCount} note(s), {Result.PassedCount} passed" +
        (Result.CoverageGapCount > 0 ? $", {Result.CoverageGapCount} check(s) could not run" : string.Empty);

    public string Provenance =>
        $"Profile {Result.ProfileId ?? "(geometry only)"}" +
        (Result.ProfileVersion is { } version ? $" v{version}" : string.Empty) +
        $" \u00b7 scope {Result.Scope} \u00b7 {Result.InspectionMethod ?? "unknown method"}" +
        (Result.ReproducibilityDigest is { } digest ? $" \u00b7 {digest}" : string.Empty);
}

/// <summary>One finding, as displayed.</summary>
public sealed class ValidationFindingViewModel : ObservableObject
{
    private readonly RhinoValidationFindingDto _finding;
    private bool _isVisible = true;

    public ValidationFindingViewModel(RhinoValidationFindingDto finding)
    {
        _finding = finding ?? throw new ArgumentNullException(nameof(finding));
    }

    public string RuleId => _finding.RuleId;
    public string Severity => _finding.Severity;
    public string Category => _finding.Category;
    public string Title => _finding.Title;
    public string Message => _finding.Message;
    public string? Guidance => _finding.Guidance;
    public string? RuleSource => _finding.RuleSource;
    public bool IsVisible { get => _isVisible; private set => SetProperty(ref _isVisible, value); }

    public bool IsError => string.Equals(_finding.Severity, "Error", StringComparison.OrdinalIgnoreCase);

    public bool IsWarning => string.Equals(_finding.Severity, "Warning", StringComparison.OrdinalIgnoreCase);

    public bool IsProblem => !string.Equals(_finding.Severity, "Passed", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// "0.18 mm, needs at least 0.30 mm" rather than "too thin".
    ///
    /// The measured value and the limit are shown together because a finding without the number cannot be checked by the
    /// person reading it, and a finding that cannot be checked is a finding that has to be taken on trust.
    /// </summary>
    public string MeasurementText
    {
        get
        {
            if (_finding.Measured is not { } measured) return string.Empty;
            var unit = _finding.Unit ?? string.Empty;
            var text = $"{measured:0.###} {unit}".Trim();
            if (_finding.Minimum is { } minimum && _finding.Maximum is { } maximum)
                return $"{text} (expected {minimum:0.###}-{maximum:0.###} {unit})".Trim();
            if (_finding.Minimum is { } min)
                return $"{text} (minimum {min:0.###} {unit})".Trim();
            if (_finding.Maximum is { } max)
                return $"{text} (maximum {max:0.###} {unit})".Trim();
            return text;
        }
    }

    /// <summary>True when the finding can be located in Rhino, so the UI only offers the button when it would work.</summary>
    public bool CanLocate => !string.IsNullOrWhiteSpace(_finding.RhinoObjectId) ||
                            (_finding.LocationX is not null && _finding.LocationY is not null && _finding.LocationZ is not null);

    public string? RhinoObjectId => _finding.RhinoObjectId;

    public bool Matches(string query) =>
        query.Length == 0 ||
        Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        Message.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        RuleId.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        Category.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    public bool PassesSeverityFilter(ValidationSeverityFilter filter) => filter switch
    {
        ValidationSeverityFilter.ErrorsOnly => IsError,
        // Warnings and errors: everything that is neither a pass nor a note. Notes are method limitations and assumptions,
        // which belong with the passes they qualify rather than in a list of things to fix.
        ValidationSeverityFilter.WarningsAndErrors => IsError || IsWarning,
        // Problems: anything that is not a pass, including notes. This is the widest non-pass filter.
        ValidationSeverityFilter.ProblemsOnly => IsProblem,
        _ => true
    };

    internal void SetVisible(bool visible) => IsVisible = visible;
}

/// <summary>The before/after view: what a correction fixed, broke, or left alone.</summary>
public sealed class ValidationComparisonViewModel
{
    private ValidationComparisonViewModel(
        int resolvedCount,
        int introducedCount,
        int persistedCount,
        bool isUnchanged,
        IReadOnlyList<string> resolvedTitles,
        IReadOnlyList<string> introducedTitles)
    {
        ResolvedCount = resolvedCount;
        IntroducedCount = introducedCount;
        PersistedCount = persistedCount;
        IsUnchanged = isUnchanged;
        ResolvedTitles = resolvedTitles;
        IntroducedTitles = introducedTitles;
    }

    public int ResolvedCount { get; }
    public int IntroducedCount { get; }
    public int PersistedCount { get; }
    public bool IsUnchanged { get; }
    public IReadOnlyList<string> ResolvedTitles { get; }
    public IReadOnlyList<string> IntroducedTitles { get; }

    /// <summary>
    /// Compares two wire results by rule id and severity.
    ///
    /// A finding is "resolved" when it was a problem before and is not a problem now - either absent or now passing. A finding
    /// that merely moved position in the list has not changed, and reporting it as a change would bury the ones that matter.
    /// </summary>
    public static ValidationComparisonViewModel Between(RhinoValidationResult before, RhinoValidationResult after)
    {
        if (before is null) throw new ArgumentNullException(nameof(before));
        if (after is null) throw new ArgumentNullException(nameof(after));

        static bool IsProblem(RhinoValidationFindingDto finding) =>
            !string.Equals(finding.Severity, "Passed", StringComparison.OrdinalIgnoreCase);

        var beforeProblems = before.Findings
            .Where(IsProblem)
            .GroupBy(finding => finding.RuleId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var afterProblems = after.Findings
            .Where(IsProblem)
            .GroupBy(finding => finding.RuleId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var resolved = beforeProblems.Keys.Where(key => !afterProblems.ContainsKey(key)).OrderBy(key => key).ToArray();
        var introduced = afterProblems.Keys.Where(key => !beforeProblems.ContainsKey(key)).OrderBy(key => key).ToArray();
        var persisted = beforeProblems.Keys.Count(key => afterProblems.ContainsKey(key));

        return new ValidationComparisonViewModel(
            resolved.Length,
            introduced.Length,
            persisted,
            before.ReproducibilityDigest == after.ReproducibilityDigest && resolved.Length == 0 && introduced.Length == 0,
            resolved.Select(key => beforeProblems[key].Title).ToArray(),
            introduced.Select(key => afterProblems[key].Title).ToArray());
    }

    public string Summary
    {
        get
        {
            if (IsUnchanged) return "No change: the same checks passed and failed as before.";
            var parts = new List<string>();
            if (ResolvedCount > 0) parts.Add($"{ResolvedCount} resolved");
            if (IntroducedCount > 0) parts.Add($"{IntroducedCount} newly failing");
            if (PersistedCount > 0) parts.Add($"{PersistedCount} unchanged");
            return string.Join(", ", parts) + ".";
        }
    }
}
