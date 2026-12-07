namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// A measurable fact about the geometry being validated.
///
/// The inspection subject is a <em>flat bag of named measurements</em> rather than a live Rhino object, and that choice is
/// the reason the rules in this phase are testable at all. A rule that takes "a Brep" can only be exercised with Rhino
/// present; a rule that takes "a wall thickness of 0.18 mm and a minimum of 0.30 mm" can be exercised with a dictionary, and
/// the Rhino-specific work — measuring the wall — is confined to one place that converts a document into this bag.
///
/// The bag is deliberately not strongly typed per rule. A typed model would need a field for every geometric quantity the
/// product will ever measure, and the rules are the part that changes most. The cost is that a rule can ask for a quantity
/// that no probe supplied; that case is handled explicitly by marking the rule as skipped with
/// <see cref="ValidationCategory.AnalysisCoverage"/> rather than by silently passing.
/// </summary>
public sealed class InspectionSubject
{
    private readonly Dictionary<string, double> _measurements = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _labels = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ValidationFinding> _evidence = new();

    public InspectionSubject(string subjectId, string category, string? componentId = null)
    {
        SubjectId = ValidationFinding.Require(subjectId, nameof(subjectId), 120);
        Category = ValidationFinding.Require(category, nameof(category), 60);
        ComponentId = componentId;
    }

    /// <summary>A stable identifier for what was inspected: a Rhino object id, a component id, or an assembly id.</summary>
    public string SubjectId { get; }

    /// <summary>What kind of thing this is — <c>ring</c>, <c>pendant</c>, <c>setting</c>, <c>assembly</c> — as the profile names it.</summary>
    public string Category { get; }

    public string? ComponentId { get; }

    /// <summary>Every named quantity the probe could measure, in millimetres or the unit in the name.</summary>
    public IReadOnlyDictionary<string, double> Measurements => _measurements;

    /// <summary>Free-text facts the probe recorded, such as the inspection method or a limitation it hit.</summary>
    public IReadOnlyDictionary<string, string> Labels => _labels;

    /// <summary>Findings the probe itself produced while measuring — an open shell, a failed boolean result.</summary>
    public IReadOnlyList<ValidationFinding> Evidence => _evidence.AsReadOnly();

    /// <summary>Records a measurement. A later write for the same name replaces the earlier one.</summary>
    public InspectionSubject Measure(string name, double value)
    {
        var key = ValidationFinding.Require(name, nameof(name), 80);
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new DomainValidationException("A measurement must be finite.", nameof(value));
        _measurements[key] = value;
        return this;
    }

    /// <summary>Records several measurements at once.</summary>
    public InspectionSubject Measure(IEnumerable<KeyValuePair<string, double>> values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));
        foreach (var pair in values) Measure(pair.Key, pair.Value);
        return this;
    }

    /// <summary>Records a labelled fact, such as which method produced a thickness number.</summary>
    public InspectionSubject Label(string key, string value)
    {
        _labels[ValidationFinding.Require(key, nameof(key), 80)] = ValidationFinding.Require(value, nameof(value), 240);
        return this;
    }

    /// <summary>Records a finding the probe discovered while measuring.</summary>
    public InspectionSubject AddEvidence(ValidationFinding finding)
    {
        if (finding is null) throw new ArgumentNullException(nameof(finding));
        _evidence.Add(finding);
        return this;
    }

    public bool Has(string measurement) => _measurements.ContainsKey(measurement);

    /// <summary>Reads a measurement, or null when the probe did not supply it.</summary>
    public double? Value(string measurement) =>
        _measurements.TryGetValue(measurement, out var value) ? value : null;

    /// <summary>Reads a label, or null when the probe did not record it.</summary>
    public string? LabelValue(string key) =>
        _labels.TryGetValue(key, out var value) ? value : null;

    /// <summary>
    /// Whether the subject's geometry is known to be valid CAD.
    ///
    /// This is a separate fact from "every rule passed", because the two answer different questions and a report has to be
    /// able to say "the walls are fine but the body is not closed". Defaults to true only when the probe supplied no
    /// integrity evidence at all, which cannot happen for a real inspection: a probe that cannot judge validity records an
    /// informational finding rather than pretending.
    /// </summary>
    public bool GeometryIsValid { get; private set; } = true;

    /// <summary>Marks the geometry invalid, with the finding that establishes it.</summary>
    public InspectionSubject MarkInvalid(ValidationFinding finding)
    {
        if (finding is null) throw new ArgumentNullException(nameof(finding));
        GeometryIsValid = false;
        _evidence.Add(finding);
        return this;
    }
}

/// <summary>
/// One configurable rule.
///
/// A rule is a named comparison against a configured limit, and it is a value rather than behaviour so that a profile can be
/// stored, versioned, exported and diffed. Rules that need bespoke analysis (a seat-bearing calculation, an
/// intersection test) are not expressed here; they arrive as <see cref="InspectionSubject.Evidence"/> from the probe that
/// performed them, and the profile only carries the thresholds those probes consume.
/// </summary>
public sealed record ManufacturingRule
{
    private static readonly HashSet<string> KnownCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "ring", "earring", "pendant", "necklace", "bracelet", "bangle", "kada", "setting", "assembly", "any"
    };

    public ManufacturingRule(
        string id,
        int version,
        string title,
        string measurement,
        double? minimum,
        double? maximum,
        ValidationSeverity severityWhenViolated,
        ValidationCategory category,
        string guidance,
        string? unit = "mm",
        string? source = null,
        IEnumerable<string>? appliesTo = null)
    {
        Id = ValidationFinding.Require(id, nameof(id), 80);
        if (version < 1)
            // Version 0 would mean "unversioned", and an unversioned rule cannot be reproduced from a report.
            throw new DomainValidationException("A rule version must be at least 1.", nameof(version));
        if (minimum is null && maximum is null)
            throw new DomainValidationException(
                "A rule must constrain something: it needs a minimum, a maximum, or both.", nameof(minimum));
        if (minimum.HasValue && maximum.HasValue && minimum.Value >= maximum.Value)
            throw new DomainValidationException(
                "A rule's minimum must be strictly below its maximum; a range that admits nothing is a mistake, not a rule.",
                nameof(minimum));
        if (!Enum.IsDefined(typeof(ValidationSeverity), severityWhenViolated))
            throw new DomainValidationException("The rule severity is unsupported.", nameof(severityWhenViolated));
        if (severityWhenViolated == ValidationSeverity.Passed)
            throw new DomainValidationException(
                "A violated rule cannot be reported as Passed; the severity must describe the violation.",
                nameof(severityWhenViolated));
        if (!Enum.IsDefined(typeof(ValidationCategory), category))
            throw new DomainValidationException("The rule category is unsupported.", nameof(category));

        Version = version;
        Title = ValidationFinding.Require(title, nameof(title), 160);
        Measurement = ValidationFinding.Require(measurement, nameof(measurement), 80);
        Minimum = minimum;
        Maximum = maximum;
        SeverityWhenViolated = severityWhenViolated;
        Category = category;
        Guidance = ValidationFinding.Require(guidance, nameof(guidance), ValidationFinding.MaximumGuidanceLength);
        Unit = ValidationFinding.Optional(unit, 20, nameof(unit)) ?? "mm";
        Source = ValidationFinding.Optional(source, 160, nameof(source));

        var categories = new List<string>();
        if (appliesTo is not null)
        {
            foreach (var entry in appliesTo)
            {
                var value = ValidationFinding.Require(entry, nameof(appliesTo), 40).ToLowerInvariant();
                if (!KnownCategories.Contains(value))
                    // A misspelt category would silently make a rule apply to nothing, which reads as a passing check.
                    throw new DomainValidationException(
                        $"'{value}' is not a jewellery category; a rule that applies to nothing would never run.", nameof(appliesTo));
                categories.Add(value);
            }
        }

        AppliesTo = categories.Count == 0
            ? new[] { "any" }
            : categories.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Stable identifier such as <c>wall.minimum</c>. Recorded in every finding for traceability.</summary>
    public string Id { get; }

    public int Version { get; }
    public string Title { get; }

    /// <summary>The name of the measurement this rule reads from the subject, e.g. <c>wall.minimumMillimeters</c>.</summary>
    public string Measurement { get; }

    public double? Minimum { get; }
    public double? Maximum { get; }

    /// <summary>The severity a violation is reported at. Never <see cref="ValidationSeverity.Passed"/>.</summary>
    public ValidationSeverity SeverityWhenViolated { get; }

    public ValidationCategory Category { get; }
    public string Guidance { get; }
    public string Unit { get; }
    public string? Source { get; }

    /// <summary>Jewellery categories this rule applies to, lower-case. <c>any</c> when unrestricted.</summary>
    public IReadOnlyList<string> AppliesTo { get; }

    /// <summary>Whether this rule should run against a subject of the given category.</summary>
    public bool AppliesToCategory(string? category)
    {
        if ((category is null || string.IsNullOrWhiteSpace(category))) return AppliesTo.Contains("any", StringComparer.OrdinalIgnoreCase);
        foreach (var entry in AppliesTo)
        {
            if (string.Equals(entry, "any", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(entry, category, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Evaluates the rule against a subject.
    ///
    /// Never throws for a missing measurement: it returns a <see cref="ValidationSeverity.Information"/> finding in
    /// <see cref="ValidationCategory.AnalysisCoverage"/>. A rule that could not run must not look like a rule that passed,
    /// because a "clean" report that silently skipped half its checks is the most dangerous output this engine can produce.
    /// </summary>
    public ValidationFinding Evaluate(InspectionSubject subject)
    {
        if (subject is null) throw new ArgumentNullException(nameof(subject));

        var measured = subject.Value(Measurement);
        if (measured is null)
        {
            return new ValidationFinding(
                CoverageRuleId,
                1,
                ValidationSeverity.Information,
                ValidationCategory.AnalysisCoverage,
                "Not evaluated",
                $"'{Title}' could not run because the inspection did not measure '{Measurement}'. " +
                "This is a coverage gap, not a pass.",
                correctiveGuidance:
                "Run the validation against solid geometry in an open Rhino document, or check that the selected object " +
                "is a closed body the inspection can measure.",
                target: SubjectTarget(subject),
                ruleSource: Source);
        }

        var value = measured.Value;
        var within = (Minimum is null || value >= Minimum.Value - ValidationMeasurement.Tolerance) &&
                     (Maximum is null || value <= Maximum.Value + ValidationMeasurement.Tolerance);

        var measurement = ValidationMeasurement.Against(Measurement, value, Minimum, Maximum, Unit);

        if (within)
        {
            return new ValidationFinding(
                Id, Version, ValidationSeverity.Passed, Category, Title,
                $"'{Title}' passed: {measurement.Describe()}.",
                measurement: measurement,
                target: SubjectTarget(subject),
                ruleSource: Source);
        }

        return new ValidationFinding(
            Id, Version, SeverityWhenViolated, Category, Title,
            $"'{Title}' failed: {measurement.Describe()}.",
            correctiveGuidance: Guidance,
            measurement: measurement,
            target: SubjectTarget(subject),
            ruleSource: Source);
    }

    /// <summary>The rule id used when the rule could not run. Distinct from <see cref="Id"/> so a report can tell them apart.</summary>
    public string CoverageRuleId => "coverage." + Id;

    private static ValidationTarget SubjectTarget(InspectionSubject subject) =>
        new(null, subject.ComponentId, subject.Category);

    public override string ToString() =>
        $"{Id} v{Version}: {Measurement} in [{Minimum?.ToString() ?? "-inf"}, {Maximum?.ToString() ?? "+inf"}] {Unit}";
}
