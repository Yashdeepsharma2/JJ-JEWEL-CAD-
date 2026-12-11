namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// How serious a validation finding is.
///
/// The ordering is deliberate and load-bearing: <see cref="Passed"/> sorts before <see cref="Error"/> in severity rank so
/// that "no errors" can be computed by comparison rather than by enumerating members, and a caller that filters on
/// "at least a warning" gets errors too.
/// </summary>
public enum ValidationSeverity
{
    /// <summary>A check that ran and found nothing wrong. Reported so the user can see the check was performed.</summary>
    Passed = 0,

    /// <summary>Context the user may want — a measurement, a method limitation, an assumption that was applied.</summary>
    Information = 1,

    /// <summary>Something outside the configured guidance. A jeweller should look at it, but the design is not disqualified.</summary>
    Warning = 2,

    /// <summary>A violation of a rule the design is being measured against. The design does not satisfy its own profile.</summary>
    Error = 3
}

/// <summary>Groups findings so a report can be read by subject rather than read top to bottom.</summary>
public enum ValidationCategory
{
    /// <summary>Closed, valid, manifold geometry: nothing that cannot be manufactured at all.</summary>
    GeometryIntegrity = 0,

    /// <summary>Material walls, feature sizes and narrow regions.</summary>
    WallThickness = 1,

    /// <summary>Distances between parts, and distances into which a stone must fit.</summary>
    Clearance = 2,

    /// <summary>Stone seats, prongs, bezels, channels and pavé layout.</summary>
    StoneSetting = 3,

    /// <summary>Dimensional checks against a profile: shank width, band depth, stone spread.</summary>
    Dimensions = 4,

    /// <summary>Mass, volume, and the assumptions behind them.</summary>
    WeightProduction = 5,

    /// <summary>Rules that could not be evaluated because the input did not support the analysis.</summary>
    AnalysisCoverage = 6,

    /// <summary>Profile, material and rule-provenance findings: is the rule set itself trustworthy for this use.</summary>
    Provenance = 7
}

/// <summary>
/// What the validation is allowed to claim about a design.
///
/// This enum exists because the difference between "valid CAD" and "safe to cast" is the entire point of the phase. A
/// user who sees "Passed" must be able to find out which of these four claims was actually made, and the top of the scale
/// is deliberately still not certification.
/// </summary>
public enum ManufacturingVerdict
{
    /// <summary>
    /// The geometry is broken, or an error-level rule was violated. Nothing further can be said about manufacture.
    /// </summary>
    NotManufacturable = 0,

    /// <summary>
    /// The geometry is valid CAD, but at least one error-level manufacturing rule was violated. The model may still be
    /// buildable by a jeweller who disagrees with the rule; software is not making that call.
    /// </summary>
    GeometricallyValidRulesViolated = 1,

    /// <summary>
    /// The geometry is valid and every evaluated rule passed, but some checks could not run because the input did not
    /// support them. The result is incomplete and must say so.
    /// </summary>
    SatisfiesProfiledRulesWithGaps = 2,

    /// <summary>
    /// The geometry is valid and every enabled rule in the profile passed with no coverage gaps.
    ///
    /// This is still not a certification. It means the design satisfies the configured checks; it does not mean it will
    /// cast, set, polish or wear successfully. <see cref="ManufacturingReport.Disclaimer"/> says so in every report.
    /// </summary>
    SatisfiesProfiledRules = 3
}

/// <summary>
/// One measured value against one expected range, kept as separate optional pieces so a finding can say exactly what it
/// knows.
///
/// A check that produces no measurement (a boolean that returned an invalid body) sets neither, and the report renders
/// that honestly rather than inventing a "0 mm" that reads like a real measurement.
/// </summary>
public sealed record ValidationMeasurement(
    string Quantity,
    double? Measured,
    double? Minimum,
    double? Maximum,
    string Unit)
{
    /// <summary>A measurement with no numeric comparison, for informational findings that only report a value.</summary>
    public static ValidationMeasurement Reported(string quantity, double measured, string unit) =>
        new(quantity, measured, null, null, unit);

    /// <summary>A measurement checked against a one-sided or two-sided range.</summary>
    public static ValidationMeasurement Against(
        string quantity, double measured, double? minimum, double? maximum, string unit) =>
        new(quantity, measured, minimum, maximum, unit);

    /// <summary>Missing/nonfinite values and contradictory bounds are unknown/invalid, never passing evidence.</summary>
    public bool HasValidNumericEvidence => Measured.HasValue && Guard.IsFiniteValue(Measured.Value) &&
        (!Minimum.HasValue || Guard.IsFiniteValue(Minimum.Value)) &&
        (!Maximum.HasValue || Guard.IsFiniteValue(Maximum.Value)) &&
        (!Minimum.HasValue || !Maximum.HasValue || Minimum.Value <= Maximum.Value);

    public bool IsWithinRange => HasValidNumericEvidence &&
        (!Minimum.HasValue || Measured!.Value >= Minimum.Value - Tolerance) &&
        (!Maximum.HasValue || Measured!.Value <= Maximum.Value + Tolerance);

    /// <summary>
    /// How far outside the range the measurement sits, in the measurement's own unit; zero when inside.
    ///
    /// Reported alongside the severity because "0.18 mm, needs 0.30 mm" is actionable and "wall too thin" is not.
    /// </summary>
    public double Excess
    {
        get
        {
            if (!HasValidNumericEvidence) return double.NaN;
            var measured = Measured.GetValueOrDefault(); // HasValidNumericEvidence above establishes a present finite value.
            if (Minimum.HasValue && measured < Minimum.Value) return Minimum.Value - measured;
            if (Maximum.HasValue && measured > Maximum.Value) return measured - Maximum.Value;
            return 0d;
        }
    }

    /// <summary>
    /// Comparison slack. Deliberately tiny: it absorbs floating-point noise in a computed measurement, not a real
    /// under-run. A 0.02 mm shortfall is a defect and must not be rounded away.
    /// </summary>
    public const double Tolerance = 1e-9d;

    /// <summary>Human-readable form, e.g. "Wall thickness 0.18 mm (minimum 0.30 mm)".</summary>
    public string Describe()
    {
        var quantity = Quantity;
        if (Measured.HasValue) quantity += " " + Format(Measured.Value) + " " + Unit;
        if (Minimum.HasValue && Maximum.HasValue)
            quantity += $" (expected {Format(Minimum.Value)}-{Format(Maximum.Value)} {Unit})";
        else if (Minimum.HasValue)
            quantity += $" (minimum {Format(Minimum.Value)} {Unit})";
        else if (Maximum.HasValue)
            quantity += $" (maximum {Format(Maximum.Value)} {Unit})";
        return quantity;
    }

    private static string Format(double value) =>
        Math.Abs(value) >= 100d
            ? value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Which geometry a finding is about.
///
/// The object id is a Rhino object id as a string when the finding came from a document inspection, and a stable design
/// component id when it came from a modelling request. Both are recorded because a report has to be able to point at the
/// thing it is complaining about even after the document has been reopened under different runtime ids.
/// </summary>
public sealed record ValidationTarget(
    string? RhinoObjectId = null,
    string? ComponentId = null,
    string? PartLabel = null,
    double? LocationX = null,
    double? LocationY = null,
    double? LocationZ = null)
{
    /// <summary>A target with a location but no stable ids, for a finding about a point on a surface.</summary>
    public static ValidationTarget At(double x, double y, double z, string? partLabel = null) =>
        new(null, null, partLabel, x, y, z);

    public static ValidationTarget OfObject(string rhinoObjectId, string? partLabel = null) =>
        new(rhinoObjectId, null, partLabel);

    public bool HasLocation => LocationX.HasValue && LocationY.HasValue && LocationZ.HasValue;

    /// <summary>Whether the target names something a UI can select or highlight.</summary>
    public bool IsAddressable =>
        !(RhinoObjectId is null || string.IsNullOrWhiteSpace(RhinoObjectId)) || !(ComponentId is null || string.IsNullOrWhiteSpace(ComponentId)) || HasLocation;
}

/// <summary>
/// One finding: what was checked, what was measured, what was expected, and what to do about it.
///
/// A finding is immutable and carries its rule identity and version, because a report whose findings cannot be traced back to
/// the exact rule that produced them cannot be reproduced — and an unreproducible validation report is not evidence.
/// </summary>
public sealed record ValidationFinding
{
    public const int MaximumMessageLength = 512;
    public const int MaximumGuidanceLength = 1024;

    public ValidationFinding(
        string ruleId,
        int ruleVersion,
        ValidationSeverity severity,
        ValidationCategory category,
        string title,
        string message,
        string? correctiveGuidance = null,
        ValidationMeasurement? measurement = null,
        ValidationTarget? target = null,
        string? ruleSource = null)
    {
        RuleId = Require(ruleId, nameof(ruleId), 80);
        if (ruleVersion < 0)
            throw new DomainValidationException("A rule version cannot be negative.", nameof(ruleVersion));
        if (!Enum.IsDefined(typeof(ValidationSeverity), severity))
            throw new DomainValidationException("The finding severity is unsupported.", nameof(severity));
        if (!Enum.IsDefined(typeof(ValidationCategory), category))
            throw new DomainValidationException("The finding category is unsupported.", nameof(category));

        RuleVersion = ruleVersion;
        Severity = severity;
        Category = category;
        Title = Require(title, nameof(title), 160);
        Message = Require(message, nameof(message), MaximumMessageLength);
        CorrectiveGuidance = Optional(correctiveGuidance, MaximumGuidanceLength, nameof(correctiveGuidance));
        Measurement = measurement;
        Target = target;
        RuleSource = Optional(ruleSource, 160, nameof(ruleSource));
    }

    /// <summary>The stable rule identifier, e.g. <c>wall.minimum</c>. Never a display string.</summary>
    public string RuleId { get; }

    /// <summary>The version of the rule that produced this finding, recorded for reproducibility.</summary>
    public int RuleVersion { get; }

    public ValidationSeverity Severity { get; }
    public ValidationCategory Category { get; }
    public string Title { get; }
    public string Message { get; }

    /// <summary>What the user can do about it, in the specific terms the finding has available. Null when nothing is known.</summary>
    public string? CorrectiveGuidance { get; }

    public ValidationMeasurement? Measurement { get; }

    /// <summary>The geometry this finding is about, when the check could identify it.</summary>
    public ValidationTarget? Target { get; }

    /// <summary>Where the rule's numbers came from — a profile author, a supplied standard, an inspection method.</summary>
    public string? RuleSource { get; }

    public bool IsError => Severity == ValidationSeverity.Error;
    public bool IsActionable => IsError || Severity == ValidationSeverity.Warning;

    /// <summary>A one-line form for a list row.</summary>
    public override string ToString()
    {
        var text = $"[{Severity}] {RuleId}: {Title}";
        return Measurement is null ? text : text + " - " + Measurement.Describe();
    }

    internal static string Require(string? value, string parameter, int maximum)
    {
        if ((value is null || string.IsNullOrWhiteSpace(value)))
            throw new DomainValidationException("A required value was not supplied.", parameter);
        var trimmed = value.Trim();
        if (trimmed.Length > maximum)
            throw new DomainValidationException($"A value cannot exceed {maximum} characters.", parameter);
        if (trimmed.Any(char.IsControl))
            throw new DomainValidationException("A value cannot contain control characters.", parameter);
        return trimmed;
    }

    internal static string? Optional(string? value, int maximum, string parameter)
    {
        if ((value is null || string.IsNullOrWhiteSpace(value))) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maximum)
            throw new DomainValidationException($"A value cannot exceed {maximum} characters.", parameter);
        if (trimmed.Any(char.IsControl))
            throw new DomainValidationException("A value cannot contain control characters.", parameter);
        return trimmed;
    }
}
