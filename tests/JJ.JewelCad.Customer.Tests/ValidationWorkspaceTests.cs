using JJ.JewelCad.Contracts;
using JJ.JewelCad.Customer;
using Xunit;

namespace JJ.JewelCad.Customer.Tests;

/// <summary>
/// Tests for the validation workspace.
///
/// These are about what the UI refuses to do as much as what it shows: it must not invent a verdict, must not present a failed
/// run as a clean one, and must keep showing the disclaimer that came back with the result.
/// </summary>
public sealed class ValidationWorkspaceTests
{
    private static RhinoValidationFindingDto Finding(
        string ruleId,
        string severity,
        double? measured = null,
        double? minimum = null,
        string? unit = "mm",
        string? rhinoObjectId = null) =>
        new(ruleId, 1, severity, "WallThickness", "Wall thickness", "Measured below the configured minimum.",
            "Thicken the wall.", measured, minimum, null, unit, rhinoObjectId);

    private static RhinoValidationResult Result(
        string verdict = "SatisfiesProfiledRules",
        RhinoValidationFindingDto[]? findings = null,
        int errorCount = 0,
        int warningCount = 0,
        int passedCount = 1,
        int coverageGapCount = 0,
        bool geometryIsValid = true,
        string? digest = "digest-a",
        string? disclaimer = "This report checks a CAD model against the configured rules. It is not a manufacturing certification.")
    {
        findings ??= new[] { Finding("wall.minimum", "Passed", 1.4, 0.8) };
        return new RhinoValidationResult(
            "report-1", verdict, "The geometry is valid and every rule that ran passed.",
            findings, errorCount, warningCount, 0, passedCount, coverageGapCount, geometryIsValid,
            "Selection", profileId: "test.profile", profileVersion: 1,
            reproducibilityDigest: digest, inspectionMethod: "test method",
            parameters: new Dictionary<string, string>(), disclaimer: disclaimer);
    }

    // ---------------------------------------------------------------- no result is never a pass

    [Fact]
    public async Task A_failed_run_leaves_no_result_and_says_nothing_is_known()
    {
        var errors = new List<string>();
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => Task.FromResult<RhinoValidationResult?>(null),
            (code, message) => errors.Add(code + ": " + message));

        await workspace.RunAsync(Request());

        Assert.False(workspace.HasResult);
        Assert.Null(workspace.Current);
        Assert.Empty(workspace.VerdictText);
        // The failure must be reported to the user, not swallowed.
        Assert.Single(errors);
        Assert.Contains("Nothing is known", workspace.StatusMessage);
    }

    [Fact]
    public async Task A_failed_run_does_not_erase_the_previous_successful_run()
    {
        // Throwing away a good result because a later check failed would hide evidence.
        var succeed = true;
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => Task.FromResult(succeed ? Result() : null));

        await workspace.RunAsync(Request());
        var first = workspace.Current;
        succeed = false;
        await workspace.RunAsync(Request());

        Assert.Same(first, workspace.Current);
        Assert.True(workspace.HasResult);
    }

    [Fact]
    public async Task A_thrown_exception_is_reported_rather_than_propagated()
    {
        var errors = new List<string>();
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => throw new InvalidOperationException("rhino went away"),
            (code, message) => errors.Add(code + ": " + message));

        await workspace.RunAsync(Request()); // must not throw

        Assert.False(workspace.HasResult);
        Assert.Contains("rhino went away", workspace.StatusMessage);
        Assert.Single(errors);
    }

    [Fact]
    public async Task A_cancelled_run_is_reported_as_concluded_nothing()
    {
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => throw new OperationCanceledException());

        await workspace.RunAsync(Request());

        Assert.False(workspace.HasResult);
        Assert.Contains("cancelled", workspace.StatusMessage);
        Assert.Contains("Nothing was concluded", workspace.StatusMessage);
    }

    [Fact]
    public async Task An_empty_finding_list_is_called_a_gap_not_a_pass()
    {
        // A run that produced no findings at all is suspicious, and the UI says so rather than showing a clean bill.
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => Task.FromResult<RhinoValidationResult?>(Result(findings: Array.Empty<RhinoValidationFindingDto>(), passedCount: 0)));

        await workspace.RunAsync(Request());

        Assert.Contains("gap to investigate, not a pass", workspace.StatusMessage);
    }

    // ---------------------------------------------------------------- the disclaimer travels with the data

    [Fact]
    public async Task The_disclaimer_shown_is_the_one_the_host_returned()
    {
        const string disclaimer = "A host-specific disclaimer that must be shown verbatim.";
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => Task.FromResult<RhinoValidationResult?>(Result(disclaimer: disclaimer)));

        await workspace.RunAsync(Request());

        Assert.Equal(disclaimer, workspace.Disclaimer);
    }

    [Fact]
    public async Task A_result_with_no_disclaimer_shows_an_empty_string_not_an_invented_one()
    {
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => Task.FromResult<RhinoValidationResult?>(Result(disclaimer: null)));

        await workspace.RunAsync(Request());

        Assert.Equal(string.Empty, workspace.Disclaimer);
    }

    // ---------------------------------------------------------------- the verdict is the host's, verbatim in meaning

    [Fact]
    public async Task Each_verdict_gets_a_distinct_label_that_does_not_overclaim()
    {
        var labels = new Dictionary<string, string>();
        foreach (var verdict in new[]
                 {
                     "NotManufacturable", "GeometricallyValidRulesViolated",
                     "SatisfiesProfiledRulesWithGaps", "SatisfiesProfiledRules"
                 })
        {
            var workspace = new ValidationWorkspaceViewModel(
                (_, _) => Task.FromResult<RhinoValidationResult?>(Result(verdict: verdict)));
            await workspace.RunAsync(Request());
            labels[verdict] = workspace.VerdictText;
        }

        Assert.All(labels.Values, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        // The four claims must not collapse into the same sentence, or the ladder is lost at the last step.
        Assert.Equal(labels.Count, labels.Values.Distinct().Count());
        // "Not manufacturable" is about invalid CAD, and the label must say so rather than implying the design is unmakeable.
        Assert.Contains("geometry is not valid", labels["NotManufacturable"]);
        Assert.DoesNotContain("certified", labels["SatisfiesProfiledRules"], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("guarantee", labels["SatisfiesProfiledRules"], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void There_is_no_verdict_before_a_run()
    {
        var workspace = new ValidationWorkspaceViewModel((_, _) => Task.FromResult<RhinoValidationResult?>(null));
        Assert.Equal(string.Empty, workspace.VerdictText);
        Assert.False(workspace.HasResult);
    }

    // ---------------------------------------------------------------- findings carry measured vs limit

    [Fact]
    public void A_finding_shows_the_measured_value_and_the_limit_together()
    {
        var finding = new ValidationFindingViewModel(Finding("wall.minimum", "Error", 0.18, 0.30));
        Assert.Equal("0.18 mm (minimum 0.3 mm)", finding.MeasurementText);
    }

    [Fact]
    public void A_finding_with_no_measurement_shows_no_measurement()
    {
        // Rather than "0 mm", which would read as a measured zero.
        var finding = new ValidationFindingViewModel(Finding("geometry.open_edges", "Error"));
        Assert.Equal(string.Empty, finding.MeasurementText);
    }

    [Fact]
    public void A_two_sided_range_is_shown_as_a_range()
    {
        var finding = new ValidationFindingViewModel(
            new RhinoValidationFindingDto("dimension.shank_width", 1, "Warning", "Dimensions", "Shank width",
                "Outside range.", null, 2.5, 1.8, 2.2, "mm"));
        Assert.Equal("2.5 mm (expected 1.8-2.2 mm)", finding.MeasurementText);
    }

    [Fact]
    public void Locating_a_finding_is_offered_only_when_it_can_work()
    {
        // A button that cannot locate anything must not be shown as one that can.
        Assert.False(new ValidationFindingViewModel(Finding("wall.minimum", "Error")).CanLocate);
        Assert.True(new ValidationFindingViewModel(
            Finding("wall.minimum", "Error", rhinoObjectId: "0f8fad5b-d9cb-469f-a165-70867728950e")).CanLocate);
    }

    // ---------------------------------------------------------------- filtering never hides a failure

    [Theory]
    [InlineData("Error", ValidationSeverityFilter.ErrorsOnly, true)]
    [InlineData("Warning", ValidationSeverityFilter.ErrorsOnly, false)]
    [InlineData("Warning", ValidationSeverityFilter.WarningsAndErrors, true)]
    [InlineData("Information", ValidationSeverityFilter.WarningsAndErrors, false)]
    [InlineData("Information", ValidationSeverityFilter.ProblemsOnly, true)]
    [InlineData("Passed", ValidationSeverityFilter.ProblemsOnly, false)]
    [InlineData("Passed", ValidationSeverityFilter.All, true)]
    public void Every_filter_keeps_failures_and_only_narrows_notes(
        string severity, ValidationSeverityFilter filter, bool expected)
    {
        Assert.Equal(expected, new ValidationFindingViewModel(Finding("r", severity)).PassesSeverityFilter(filter));
    }

    [Fact]
    public async Task A_filter_never_changes_the_counts_that_were_reported()
    {
        // The summary is the host's count, not the number of visible rows: hiding rows must not look like fixing findings.
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => Task.FromResult<RhinoValidationResult?>(Result(
                findings: new[]
                {
                    Finding("wall.minimum", "Error", 0.18, 0.3),
                    Finding("clearance.stone", "Passed", 0.2, 0.15)
                },
                errorCount: 1, passedCount: 1)));

        await workspace.RunAsync(Request());
        workspace.SeverityFilter = ValidationSeverityFilter.ErrorsOnly;

        Assert.Equal(1, workspace.Findings.Count(finding => finding.IsVisible));
        Assert.Contains("1 error(s)", workspace.SummaryText);
    }

    [Fact]
    public async Task The_text_filter_matches_the_message_and_the_rule_id()
    {
        var workspace = new ValidationWorkspaceViewModel(
            (_, _) => Task.FromResult<RhinoValidationResult?>(Result(
                findings: new[]
                {
                    Finding("wall.minimum", "Error", 0.18, 0.3),
                    Finding("clearance.stone", "Warning", 0.05, 0.15)
                })));

        await workspace.RunAsync(Request());
        workspace.FilterText = "clearance";

        Assert.Equal(1, workspace.Findings.Count(finding => finding.IsVisible));
    }

    // ---------------------------------------------------------------- comparison

    [Fact]
    public async Task A_run_that_fixes_a_finding_compares_as_resolved()
    {
        var first = true;
        var workspace = new ValidationWorkspaceViewModel((_, _) => Task.FromResult<RhinoValidationResult?>(
            first
                ? Result("GeometricallyValidRulesViolated", new[] { Finding("wall.minimum", "Error", 0.18, 0.3) }, errorCount: 1, passedCount: 0)
                : Result("SatisfiesProfiledRules", new[] { Finding("wall.minimum", "Passed", 1.2, 0.3) }, passedCount: 1)));

        await workspace.RunAsync(Request());
        first = false;
        await workspace.RunAsync(Request());
        workspace.Compare();

        Assert.NotNull(workspace.Comparison);
        Assert.Equal(1, workspace.Comparison!.ResolvedCount);
        Assert.Equal(0, workspace.Comparison.IntroducedCount);
        Assert.Contains("resolved", workspace.Comparison.Summary);
    }

    [Fact]
    public async Task A_run_that_breaks_something_compares_as_newly_failing()
    {
        var first = true;
        var workspace = new ValidationWorkspaceViewModel((_, _) => Task.FromResult<RhinoValidationResult?>(
            first
                ? Result("SatisfiesProfiledRules", new[] { Finding("wall.minimum", "Passed", 1.2, 0.3) }, passedCount: 1)
                : Result("GeometricallyValidRulesViolated",
                    new[] { Finding("wall.minimum", "Passed", 1.2, 0.3), Finding("clearance.stone", "Error", 0.02, 0.15) },
                    errorCount: 1, passedCount: 1)));

        await workspace.RunAsync(Request());
        first = false;
        await workspace.RunAsync(Request());
        workspace.Compare();

        Assert.NotNull(workspace.Comparison);
        Assert.Equal(1, workspace.Comparison!.IntroducedCount);
        Assert.Contains("newly failing", workspace.Comparison.Summary);
    }

    [Fact]
    public void Comparing_without_two_runs_returns_nothing_rather_than_a_vacuous_result()
    {
        var workspace = new ValidationWorkspaceViewModel((_, _) => Task.FromResult<RhinoValidationResult?>(null));
        workspace.Compare();
        Assert.Null(workspace.Comparison);
    }

    [Fact]
    public async Task A_finding_that_moved_position_is_not_reported_as_a_change()
    {
        // Rule order is not a defect. Reporting a reorder as a change would bury the ones that matter.
        var first = true;
        var workspace = new ValidationWorkspaceViewModel((_, _) => Task.FromResult<RhinoValidationResult?>(
            first
                ? Result(findings: new[] { Finding("a.rule", "Error", 1, 2), Finding("b.rule", "Error", 1, 2) }, errorCount: 2, passedCount: 0)
                : Result(findings: new[] { Finding("b.rule", "Error", 1, 2), Finding("a.rule", "Error", 1, 2) }, errorCount: 2, passedCount: 0)));

        await workspace.RunAsync(Request());
        first = false;
        await workspace.RunAsync(Request());
        workspace.Compare();

        Assert.Equal(0, workspace.Comparison!.ResolvedCount);
        Assert.Equal(0, workspace.Comparison.IntroducedCount);
        Assert.Equal(2, workspace.Comparison.PersistedCount);
    }

    // ---------------------------------------------------------------- the app-level command is honest when unconnected

    [Fact]
    public void The_workspace_has_no_verdict_before_any_transport_is_attached()
    {
        var workspace = new ValidationWorkspaceViewModel((_, _) => Task.FromResult<RhinoValidationResult?>(null));
        Assert.False(workspace.HasResult);
        Assert.Empty(workspace.Findings);
    }

    private static RhinoValidationRequest Request() =>
        new(RhinoValidationOperationKind.ValidateSelection, RhinoValidationScope.Selection, profileId: "test.profile");
}
