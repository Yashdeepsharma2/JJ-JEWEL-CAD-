namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// The result of one validation run: every finding, the profile that produced it, and what the run is entitled to claim.
///
/// The report is the product of this phase. Everything else either measures geometry or defines a limit; the report is where
/// those two meet, and it is the only place the word "manufacturable" is allowed to appear — inside a verdict that names its
/// own limits.
/// </summary>
public sealed class ManufacturingReport
{
    /// <summary>
    /// The sentence every report carries. Not configurable, not localisable into something weaker, not removable by a
    /// client that would prefer a cleaner answer. Software validation of a CAD model cannot certify that a piece of
    /// jewellery can be made.
    /// </summary>
    public const string Disclaimer =
        "This report checks a CAD model against the configured rules. It is not a manufacturing certification. It does not " +
        "guarantee that the design will cast, machine, set, polish or wear successfully, and it does not replace physical " +
        "prototyping or inspection by a qualified jeweller. Measured values are only as reliable as the inspection method " +
        "recorded against each finding.";

    private readonly ValidationFinding[] _findings;

    public ManufacturingReport(
        string reportId,
        ManufacturingProfile? profile,
        string subjectSummary,
        IEnumerable<ValidationFinding> findings,
        DateTimeOffset generatedAt,
        string inspectionMethod,
        bool geometryIsValid,
        ManufacturingWorkflow? workflow = null,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        ReportId = ValidationFinding.Require(reportId, nameof(reportId), 120);
        Profile = profile;
        SubjectSummary = ValidationFinding.Require(subjectSummary, nameof(subjectSummary), 240);
        GeneratedAt = generatedAt;
        InspectionMethod = ValidationFinding.Require(inspectionMethod, nameof(inspectionMethod), 160);
        Workflow = workflow ?? profile?.Workflow;

        var list = (findings ?? Array.Empty<ValidationFinding>()).Where(finding => finding is not null).ToArray();
        if (list.Length > MaximumFindings)
            throw new DomainValidationException($"A report holds at most {MaximumFindings} findings.", nameof(findings));
        _findings = list;

        // Geometry validity is a fact the probe establishes. A report cannot be constructed claiming valid geometry while
        // carrying an error about the geometry itself - that combination is what a partial inspection looks like when it
        // has gone wrong.
        GeometryIsValid = geometryIsValid && list.All(finding =>
            finding.Category != ValidationCategory.GeometryIntegrity || !finding.IsError);

        Parameters = parameters is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : parameters.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
    }

    public const int MaximumFindings = 5000;

    public string ReportId { get; }
    public ManufacturingProfile? Profile { get; }
    public string SubjectSummary { get; }
    public DateTimeOffset GeneratedAt { get; }
    public string InspectionMethod { get; }
    public ManufacturingWorkflow? Workflow { get; }
    public bool GeometryIsValid { get; }

    /// <summary>
    /// The exact parameter values used, as strings, so a report can be reproduced without the profile still existing.
    /// Stored as text rather than as typed values because a rule added in a later version may read a parameter that does not
    /// exist today, and a report that cannot round-trip an unknown parameter is a report that loses evidence.
    /// </summary>
    public IReadOnlyDictionary<string, string> Parameters { get; }

    public IReadOnlyList<ValidationFinding> Findings => Array.AsReadOnly((ValidationFinding[])_findings.Clone());

    public IReadOnlyList<ValidationFinding> Errors =>
        Array.AsReadOnly(_findings.Where(finding => finding.Severity == ValidationSeverity.Error).ToArray());

    public IReadOnlyList<ValidationFinding> Warnings =>
        Array.AsReadOnly(_findings.Where(finding => finding.Severity == ValidationSeverity.Warning).ToArray());

    public IReadOnlyList<ValidationFinding> Informational =>
        Array.AsReadOnly(_findings.Where(finding => finding.Severity == ValidationSeverity.Information).ToArray());

    public IReadOnlyList<ValidationFinding> Passed =>
        Array.AsReadOnly(_findings.Where(finding => finding.Severity == ValidationSeverity.Passed).ToArray());

    /// <summary>Findings that report a coverage gap: a check that was configured but could not run.</summary>
    public IReadOnlyList<ValidationFinding> CoverageGaps =>
        Array.AsReadOnly(_findings.Where(finding =>
            finding.Category == ValidationCategory.AnalysisCoverage &&
            finding.Severity == ValidationSeverity.Information).ToArray());

    public int ErrorCount => _findings.Count(finding => finding.Severity == ValidationSeverity.Error);
    public int WarningCount => _findings.Count(finding => finding.Severity == ValidationSeverity.Warning);
    public int InformationCount => _findings.Count(finding => finding.Severity == ValidationSeverity.Information);
    public int PassedCount => _findings.Count(finding => finding.Severity == ValidationSeverity.Passed);
    public int CoverageGapCount => CoverageGaps.Count;

    /// <summary>True when the run had something to say and nothing at error severity.</summary>
    public bool HasNoErrors => ErrorCount == 0;

    /// <summary>
    /// What this run is entitled to claim.
    ///
    /// Computed rather than stored, so that a report edited after the fact cannot present a weaker set of findings under a
    /// stronger verdict: the verdict is always a function of what is actually in the list.
    /// </summary>
    public ManufacturingVerdict Verdict
    {
        get
        {
            if (!GeometryIsValid) return ManufacturingVerdict.NotManufacturable;
            if (ErrorCount > 0) return ManufacturingVerdict.GeometricallyValidRulesViolated;
            if (CoverageGapCount > 0) return ManufacturingVerdict.SatisfiesProfiledRulesWithGaps;
            return ManufacturingVerdict.SatisfiesProfiledRules;
        }
    }

    /// <summary>A sentence stating what the verdict does and does not mean, for display next to it.</summary>
    public string VerdictExplanation => Verdict switch
    {
        ManufacturingVerdict.NotManufacturable =>
            "The geometry is not valid CAD: there are open or invalid bodies, or an integrity check failed. Manufacturing " +
            "cannot be assessed from this model until the geometry is repaired.",
        ManufacturingVerdict.GeometricallyValidRulesViolated =>
            "The geometry is valid CAD, but the model violates rules in the selected profile. A jeweller may still be able " +
            "to make it; the rules are configurable guidance, and overriding a rule is a decision for a person.",
        ManufacturingVerdict.SatisfiesProfiledRulesWithGaps =>
            $"The geometry is valid and every rule that ran passed, but {CoverageGapCount} configured check(s) could not " +
            "be evaluated, so this result is incomplete.",
        ManufacturingVerdict.SatisfiesProfiledRules =>
            "The geometry is valid and every enabled rule in the selected profile passed. This means the design satisfies " +
            "the configured checks; it is not a casting, setting or wear certification.",
        _ => "The verdict could not be determined."
    };

    /// <summary>
    /// The reproducibility key: profile provenance plus every finding's rule and version, plus the parameters used.
    ///
    /// Two runs with the same key applied the same rules to the same measurements and reached the same conclusions. If a
    /// stored report's key does not match a fresh run, something changed — the profile, a rule version, a parameter or the
    /// geometry — and the difference is a fact worth knowing rather than a discrepancy to hide.
    /// </summary>
    public string ReproducibilityKey
    {
        get
        {
            var builder = new System.Text.StringBuilder();
            builder.Append("profile=").Append(Profile?.ProvenanceKey ?? "none");
            builder.Append("|workflow=").Append(Workflow?.ToString() ?? "none");
            builder.Append("|method=").Append(InspectionMethod);
            builder.Append("|geometryValid=").Append(GeometryIsValid);

            foreach (var pair in Parameters.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
                builder.Append('|').Append(pair.Key).Append('=').Append(pair.Value);

            // Findings are ordered so that the key is stable regardless of the order the rules happened to run in.
            foreach (var finding in _findings
                .OrderBy(finding => finding.RuleId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(finding => finding.RuleVersion)
                .ThenBy(finding => finding.Severity))
            {
                builder.Append("|finding:").Append(finding.RuleId).Append(':').Append(finding.RuleVersion)
                    .Append(':').Append(finding.Severity)
                    .Append(':').Append(finding.Measurement?.Measured?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "-");
            }

            return builder.ToString();
        }
    }

    /// <summary>
    /// A short digest of <see cref="ReproducibilityKey"/>, suitable for showing in a UI or putting in a file name.
    ///
    /// This is a non-cryptographic FNV-1a hash. It is an identity aid for humans comparing two reports, not a security
    /// control, and the report does not present it as one.
    /// </summary>
    public string ReproducibilityDigest
    {
        get
        {
            const uint offset = 2166136261;
            const uint prime = 16777619;
            var hash = offset;
            foreach (var character in ReproducibilityKey)
            {
                hash ^= character;
                hash *= prime;
            }
            return hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Findings grouped by category, in a fixed order, for a report that reads by subject.</summary>
    public IReadOnlyList<IGrouping<ValidationCategory, ValidationFinding>> ByCategory() =>
        _findings
            .GroupBy(finding => finding.Category)
            .OrderBy(group => (int)group.Key)
            .ToArray();
}

/// <summary>
/// Runs a profile against an inspection subject.
///
/// The engine's whole job is ordering and honesty:
///
/// <list type="number">
/// <item>Probe evidence is carried through first, so a geometry defect appears at the top of the report rather than being
/// buried under forty passing wall checks.</item>
/// <item>Rules run in a fixed order so two runs of the same input produce identical output, which is what makes the
/// reproducibility key mean anything.</item>
/// <item>A rule whose measurement is missing produces a coverage-gap finding, never a pass.</item>
/// <item>Nothing here can raise the profile's authority or soften the disclaimer.</item>
/// </list>
/// </summary>
public static class ManufacturingValidationEngine
{
    /// <summary>
    /// Validates a subject against a profile.
    ///
    /// A null profile is allowed and produces a report carrying only the probe's own evidence plus an informational finding
    /// that no profile was selected — which is the honest result for "validate this geometry without a rule set".
    /// </summary>
    public static ManufacturingReport Validate(
        InspectionSubject subject,
        ManufacturingProfile? profile,
        DateTimeOffset generatedAt,
        string inspectionMethod,
        string? reportId = null)
    {
        if (subject is null) throw new ArgumentNullException(nameof(subject));

        var findings = new List<ValidationFinding>();

        // Probe evidence first: integrity defects are the reason the rest of the report may be meaningless.
        findings.AddRange(subject.Evidence);

        if (profile is null)
        {
            findings.Add(new ValidationFinding(
                "profile.none", 1, ValidationSeverity.Information, ValidationCategory.Provenance,
                "No profile selected",
                "No manufacturing profile was selected, so only geometry integrity was inspected. Wall thickness, " +
                "clearance and setting rules were not applied.",
                correctiveGuidance: "Select a manufacturing profile for the jewellery category and workflow being designed for.",
                ruleSource: "JJ-JEWEL-CAD"));
        }
        else
        {
            if (!profile.IsEffectiveOn(generatedAt))
            {
                // Applying an out-of-date profile silently would attribute today's design to a rule set that had not been
                // written yet, or that has been superseded. It is still applied — that is the user's choice — but said out loud.
                findings.Add(new ValidationFinding(
                    "profile.not_current", 1, ValidationSeverity.Warning, ValidationCategory.Provenance,
                    "Profile is not in force for this date",
                    $"The profile '{profile.Name}' v{profile.Version} is not effective on {generatedAt:yyyy-MM-dd}. " +
                    "Its rules were still applied, but the report records that they were not in force.",
                    correctiveGuidance: "Choose a profile that is currently effective, or update this profile's effective dates.",
                    ruleSource: profile.Id));
            }

            var applicable = profile.RulesFor(subject.Category);
            if (applicable.Count == 0)
            {
                findings.Add(new ValidationFinding(
                    "profile.no_rules", 1, ValidationSeverity.Warning, ValidationCategory.AnalysisCoverage,
                    "Profile has no rules for this category",
                    $"The profile '{profile.Name}' v{profile.Version} has no rules that apply to a '{subject.Category}'. " +
                    "Nothing about this design was checked against it.",
                    correctiveGuidance: "Select a profile written for this jewellery category, or add rules covering it.",
                    ruleSource: profile.Id));
            }

            foreach (var rule in applicable.OrderBy(rule => rule.Id, StringComparer.OrdinalIgnoreCase))
                findings.Add(rule.Evaluate(subject));
        }

        // A coverage summary is only useful when something was skipped; stating "0 gaps" adds a line nobody reads.
        return new ManufacturingReport(
            reportId ?? Guid.NewGuid().ToString("N"),
            profile,
            $"{subject.Category} '{subject.SubjectId}'",
            findings,
            generatedAt,
            inspectionMethod,
            subject.GeometryIsValid,
            profile?.Workflow,
            BuildParameters(subject, profile));
    }

    /// <summary>
    /// The parameter snapshot recorded in the report.
    ///
    /// It holds the measured values the rules consumed plus the limits they were compared against, so a reader can check the
    /// arithmetic without re-running anything. This is what makes a report auditable after the profile has been deleted.
    /// </summary>
    private static Dictionary<string, string> BuildParameters(InspectionSubject subject, ManufacturingProfile? profile)
    {
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in subject.Measurements)
            parameters["measured:" + pair.Key] = pair.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        foreach (var pair in subject.Labels)
            parameters["label:" + pair.Key] = pair.Value;

        if (profile is not null)
        {
            parameters["profile.id"] = profile.Id;
            parameters["profile.version"] = profile.Version.ToString(System.Globalization.CultureInfo.InvariantCulture);
            parameters["profile.authority"] = profile.Authority.ToString();
            parameters["profile.workflow"] = profile.Workflow.ToString();
            parameters["profile.provenance"] = profile.ProvenanceKey;

            foreach (var rule in profile.RulesFor(subject.Category).OrderBy(rule => rule.Id, StringComparer.OrdinalIgnoreCase))
            {
                var key = "rule:" + rule.Id;
                var minimum = rule.Minimum?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "";
                var maximum = rule.Maximum?.ToString("R", System.Globalization.CultureInfo.InvariantCulture) ?? "";
                parameters[key] = $"v{rule.Version} min={minimum} max={maximum} {rule.Unit}";
            }
        }

        return parameters;
    }

    /// <summary>
    /// Compares two reports of the same subject and returns what changed, for the before/after view.
    ///
    /// Comparison is by rule identity and severity rather than by index, because a rule that moved position in the list has
    /// not changed and reporting it as a change would bury the ones that matter.
    /// </summary>
    public static ReportComparison Compare(ManufacturingReport before, ManufacturingReport after)
    {
        if (before is null) throw new ArgumentNullException(nameof(before));
        if (after is null) throw new ArgumentNullException(nameof(after));

        var beforeByRule = new Dictionary<string, ValidationFinding>(StringComparer.OrdinalIgnoreCase);
        foreach (var finding in before.Findings) beforeByRule[finding.RuleId] = finding;

        var afterByRule = new Dictionary<string, ValidationFinding>(StringComparer.OrdinalIgnoreCase);
        foreach (var finding in after.Findings) afterByRule[finding.RuleId] = finding;

        var resolved = new List<ValidationFinding>();
        var introduced = new List<ValidationFinding>();
        var changed = new List<(ValidationFinding Before, ValidationFinding After)>();

        foreach (var pair in afterByRule.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (!beforeByRule.TryGetValue(pair.Key, out var previous))
            {
                if (pair.Value.Severity is ValidationSeverity.Error or ValidationSeverity.Warning)
                    introduced.Add(pair.Value);
                continue;
            }

            if (previous.Severity != pair.Value.Severity)
            {
                // A finding that got worse is an introduction; one that got better is a resolution. Anything else is a
                // change of kind and stays in the middle list for the reader to look at.
                if ((int)pair.Value.Severity > (int)previous.Severity) introduced.Add(pair.Value);
                else if ((int)pair.Value.Severity < (int)previous.Severity) changed.Add((previous, pair.Value));
            }
            else if (!MeasurementsEqual(previous, pair.Value))
            {
                changed.Add((previous, pair.Value));
            }

            if (pair.Value.Severity == ValidationSeverity.Passed &&
                previous.Severity is ValidationSeverity.Error or ValidationSeverity.Warning)
                resolved.Add(previous);
        }

        foreach (var pair in beforeByRule)
        {
            if (afterByRule.ContainsKey(pair.Key)) continue;
            if (pair.Value.Severity is ValidationSeverity.Error or ValidationSeverity.Warning) resolved.Add(pair.Value);
        }

        return new ReportComparison(before, after, resolved, introduced, changed);
    }

    private static bool MeasurementsEqual(ValidationFinding left, ValidationFinding right)
    {
        var a = left.Measurement?.Measured;
        var b = right.Measurement?.Measured;
        if (a is null && b is null) return true;
        if (a is null || b is null) return false;
        return Math.Abs(a.Value - b.Value) <= 1e-6d;
    }
}

/// <summary>What changed between two validation runs of the same subject.</summary>
public sealed record ReportComparison(
    ManufacturingReport Before,
    ManufacturingReport After,
    IReadOnlyList<ValidationFinding> Resolved,
    IReadOnlyList<ValidationFinding> Introduced,
    IReadOnlyList<(ValidationFinding Before, ValidationFinding After)> Changed)
{
    /// <summary>True when the two runs agree on every rule's severity and measurement.</summary>
    public bool IsUnchanged =>
        Resolved.Count == 0 && Introduced.Count == 0 && Changed.Count == 0 &&
        string.Equals(Before.ReproducibilityKey, After.ReproducibilityKey, StringComparison.Ordinal);

    /// <summary>True when the second run is strictly better: nothing became worse.</summary>
    public bool Improved => Introduced.Count == 0 && (Resolved.Count > 0 || Before.ErrorCount > After.ErrorCount);

    /// <summary>True when the second run is strictly worse.</summary>
    public bool Regressed => Introduced.Count > 0 || After.ErrorCount > Before.ErrorCount;

    /// <summary>A one-line summary for a status bar.</summary>
    public string Summarise()
    {
        if (IsUnchanged) return "No change: the two runs reached the same conclusions.";
        var parts = new List<string>();
        if (Resolved.Count > 0) parts.Add($"{Resolved.Count} resolved");
        if (Introduced.Count > 0) parts.Add($"{Introduced.Count} introduced");
        if (Changed.Count > 0) parts.Add($"{Changed.Count} changed");
        return string.Join(", ", parts) + ".";
    }
}
