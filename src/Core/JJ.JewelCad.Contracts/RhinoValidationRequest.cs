namespace JJ.JewelCad.Contracts;

/// <summary>What a validation request asks the host to do.</summary>
public enum RhinoValidationOperationKind
{
    /// <summary>Validates the currently selected geometry.</summary>
    ValidateSelection = 0,

    /// <summary>Validates every candidate body the document contains.</summary>
    ValidateDocument = 1,

    /// <summary>Validates one named component of the active design.</summary>
    ValidateComponent = 2,

    /// <summary>Validates the whole assembly, taking the worst case across every component.</summary>
    ValidateAssembly = 3
}

/// <summary>The scope a validation run covers. Recorded in the report because it changes what "passed" means.</summary>
public enum RhinoValidationScope
{
    /// <summary>One body, selected in the viewport.</summary>
    Selection = 0,

    /// <summary>Every body in the document.</summary>
    Document = 1,

    /// <summary>A single named design component.</summary>
    Component = 2,

    /// <summary>Every component, aggregated as an assembly.</summary>
    Assembly = 3
}

/// <summary>
/// A request to validate geometry against a manufacturing profile.
///
/// The request carries no measurements and no findings. It names what to inspect and which rule set to apply, and the host
/// measures the live geometry itself. That division matters: a client that could send its own measurements could send
/// comfortable ones, and the report would no longer be evidence about the model that was validated.
/// </summary>
public sealed class RhinoValidationRequest
{
    /// <summary>The largest number of explicit object ids a single request may name.</summary>
    public const int MaximumTargets = 200;

    /// <summary>The longest profile id accepted. Ids are identifiers, not descriptions.</summary>
    public const int MaximumProfileIdLength = 120;

    public RhinoValidationRequest(
        RhinoValidationOperationKind operation,
        RhinoValidationScope scope,
        string? profileId = null,
        IReadOnlyList<string>? targetObjectIds = null,
        string? categoryHint = null,
        double thinWallThresholdMillimeters = 0.5d,
        double modelToleranceFraction = 0.05d,
        string? documentId = null)
    {
        if (!Enum.IsDefined(typeof(RhinoValidationOperationKind), operation))
            throw new ArgumentException("The validation operation is unsupported.", nameof(operation));
        if (!Enum.IsDefined(typeof(RhinoValidationScope), scope))
            throw new ArgumentException("The validation scope is unsupported.", nameof(scope));

        if (profileId is not null && ((profileId is null || string.IsNullOrWhiteSpace(profileId)) || profileId.Length > MaximumProfileIdLength))
            throw new ArgumentException(
                $"A profile id must be non-blank and at most {MaximumProfileIdLength} characters.", nameof(profileId));

        var targets = targetObjectIds ?? Array.Empty<string>();
        if (targets.Count > MaximumTargets)
            throw new ArgumentException($"At most {MaximumTargets} targets may be named in one request.", nameof(targetObjectIds));
        foreach (var target in targets)
        {
            if ((target is null || string.IsNullOrWhiteSpace(target)))
                throw new ArgumentException("A target object id cannot be blank.", nameof(targetObjectIds));
        }

        // The scope and the operation have to agree. A request to validate the selection while naming the document as its
        // scope is a caller bug, and guessing which one it meant would put the wrong scope on a signed-off report.
        var expectedScope = operation switch
        {
            RhinoValidationOperationKind.ValidateSelection => RhinoValidationScope.Selection,
            RhinoValidationOperationKind.ValidateDocument => RhinoValidationScope.Document,
            RhinoValidationOperationKind.ValidateComponent => RhinoValidationScope.Component,
            RhinoValidationOperationKind.ValidateAssembly => RhinoValidationScope.Assembly,
            _ => (RhinoValidationScope?)null
        };
        if (expectedScope.HasValue && expectedScope.Value != scope)
            throw new ArgumentException(
                $"Operation {operation} implies scope {expectedScope.Value}, but scope {scope} was given.",
                nameof(scope));

        if (double.IsNaN(thinWallThresholdMillimeters) || thinWallThresholdMillimeters <= 0d ||
            thinWallThresholdMillimeters > 100d)
            throw new ArgumentException(
                "A thin-wall threshold must be positive and below 100 mm.", nameof(thinWallThresholdMillimeters));
        if (double.IsNaN(modelToleranceFraction) || modelToleranceFraction < 0d || modelToleranceFraction > 1d)
            throw new ArgumentException("A model tolerance must be within [0, 1].", nameof(modelToleranceFraction));

        DocumentId = documentId;
        Operation = operation;
        Scope = scope;
        ProfileId = (profileId is null || string.IsNullOrWhiteSpace(profileId)) ? null : profileId;
        TargetObjectIds = targets.ToArray();
        CategoryHint = (categoryHint is null || string.IsNullOrWhiteSpace(categoryHint)) ? null : categoryHint;
        ThinWallThresholdMillimeters = thinWallThresholdMillimeters;
        ModelToleranceFraction = modelToleranceFraction;
    }

    public RhinoValidationOperationKind Operation { get; }

    public RhinoValidationScope Scope { get; }

    /// <summary>The profile to apply, or null to run geometry integrity only.</summary>
    public string? ProfileId { get; }

    /// <summary>Which bodies to inspect, when the operation names them explicitly.</summary>
    public IReadOnlyList<string> TargetObjectIds { get; }

    /// <summary>
    /// What kind of jewellery this is, when the client knows and the host cannot infer it.
    ///
    /// The host prefers its own inference from the geometry, because a category hint that disagreed with a mostly-ring-shaped
    /// body would select the wrong profile without anyone noticing. The hint is used only where inference has no answer.
    /// </summary>
    public string? CategoryHint { get; }

    public double ThinWallThresholdMillimeters { get; }

    public double ModelToleranceFraction { get; }

    /// <summary>
    /// The runtime document to validate.
    ///
    /// Missing until now, which meant a validation request could never reach the document it named: the registry requires a
    /// document and the dispatcher could not find one, so every validation was refused as "document unavailable".
    /// </summary>
    public string? DocumentId { get; }
}

/// <summary>
/// One finding, flattened for transport.
///
/// The domain finding is richer than this: it holds a measurement record, a target and a guidance string. Flattening keeps the
/// wire format stable across domain changes, at the cost of having to restate the severity as a string. The serialisation side
/// is responsible for mapping, and it must never invent a severity the domain did not produce.
/// </summary>
public sealed class RhinoValidationFindingDto
{
    public RhinoValidationFindingDto(
        string ruleId,
        int ruleVersion,
        string severity,
        string category,
        string title,
        string message,
        string? guidance = null,
        double? measured = null,
        double? minimum = null,
        double? maximum = null,
        string? unit = null,
        string? rhinoObjectId = null,
        string? componentId = null,
        double? locationX = null,
        double? locationY = null,
        double? locationZ = null,
        string? ruleSource = null)
    {
        RuleId = ruleId ?? throw new ArgumentNullException(nameof(ruleId));
        Severity = severity ?? throw new ArgumentNullException(nameof(severity));
        Category = category ?? throw new ArgumentNullException(nameof(category));
        Title = title ?? throw new ArgumentNullException(nameof(title));
        Message = message ?? throw new ArgumentNullException(nameof(message));
        RuleVersion = ruleVersion;
        Guidance = guidance;
        Measured = measured;
        Minimum = minimum;
        Maximum = maximum;
        Unit = unit;
        RhinoObjectId = rhinoObjectId;
        ComponentId = componentId;
        LocationX = locationX;
        LocationY = locationY;
        LocationZ = locationZ;
        RuleSource = ruleSource;
    }

    public string RuleId { get; }
    public int RuleVersion { get; }

    /// <summary>The domain severity name, e.g. <c>Error</c>. A string so the wire format survives an enum reorder.</summary>
    public string Severity { get; }

    public string Category { get; }
    public string Title { get; }
    public string Message { get; }
    public string? Guidance { get; }

    /// <summary>The measured value and the range it was checked against, so the client can show the arithmetic.</summary>
    public double? Measured { get; }
    public double? Minimum { get; }
    public double? Maximum { get; }
    public string? Unit { get; }

    /// <summary>The geometry this finding is about, so the client can locate and highlight it.</summary>
    public string? RhinoObjectId { get; }
    public string? ComponentId { get; }
    public double? LocationX { get; }
    public double? LocationY { get; }
    public double? LocationZ { get; }

    public string? RuleSource { get; }
}

/// <summary>
/// The result of a validation run.
///
/// It carries the verdict, the counts, every finding, and the provenance needed to reproduce the run: which profile and rule
/// versions were applied, what the measured parameters were, and which inspection method produced them. A result without
/// its provenance is a screenshot, not evidence.
/// </summary>
public sealed class RhinoValidationResult
{
    public RhinoValidationResult(
        string reportId,
        string verdict,
        string verdictExplanation,
        IReadOnlyList<RhinoValidationFindingDto> findings,
        int errorCount,
        int warningCount,
        int informationCount,
        int passedCount,
        int coverageGapCount,
        bool geometryIsValid,
        string scope,
        string? profileId = null,
        int? profileVersion = null,
        string? reproducibilityDigest = null,
        string? inspectionMethod = null,
        IReadOnlyDictionary<string, string>? parameters = null,
        string? disclaimer = null,
        DateTimeOffset? generatedAt = null)
    {
        ReportId = reportId ?? throw new ArgumentNullException(nameof(reportId));
        Verdict = verdict ?? throw new ArgumentNullException(nameof(verdict));
        VerdictExplanation = verdictExplanation ?? throw new ArgumentNullException(nameof(verdictExplanation));
        Findings = findings ?? throw new ArgumentNullException(nameof(findings));
        ErrorCount = errorCount;
        WarningCount = warningCount;
        InformationCount = informationCount;
        PassedCount = passedCount;
        CoverageGapCount = coverageGapCount;
        GeometryIsValid = geometryIsValid;
        Scope = scope ?? throw new ArgumentNullException(nameof(scope));
        ProfileId = profileId;
        ProfileVersion = profileVersion;
        ReproducibilityDigest = reproducibilityDigest;
        InspectionMethod = inspectionMethod;
        Parameters = parameters ?? new Dictionary<string, string>();
        Disclaimer = disclaimer;
        GeneratedAt = generatedAt ?? DateTimeOffset.UtcNow;
    }

    public string ReportId { get; }

    /// <summary>The claim ladder rung, e.g. <c>SatisfiesProfiledRulesWithGaps</c>.</summary>
    public string Verdict { get; }

    /// <summary>What the verdict does and does not mean, for display beside it.</summary>
    public string VerdictExplanation { get; }

    public IReadOnlyList<RhinoValidationFindingDto> Findings { get; }
    public int ErrorCount { get; }
    public int WarningCount { get; }
    public int InformationCount { get; }
    public int PassedCount { get; }
    public int CoverageGapCount { get; }

    /// <summary>False when Rhino or the mesh inspector found the body open or invalid.</summary>
    public bool GeometryIsValid { get; }

    public string Scope { get; }
    public string? ProfileId { get; }
    public int? ProfileVersion { get; }

    /// <summary>A short, stable digest of the run for comparing two reports by eye.</summary>
    public string? ReproducibilityDigest { get; }

    public string? InspectionMethod { get; }

    /// <summary>The measured values and rule limits the run used.</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; }

    /// <summary>
    /// The disclaimer, carried on the result itself.
    ///
    /// It travels with the data rather than being added by the client at render time, so a client that forgot to add it
    /// cannot present a validation result as a manufacturing certification.
    /// </summary>
    public string? Disclaimer { get; }

    public DateTimeOffset GeneratedAt { get; }

    /// <summary>
    /// True when the result is worth acting on and false when it is not, for a caller that only wants one flag.
    ///
    /// This is not the verdict: an errored design with valid geometry is still actionable, and an incomplete one is not.
    /// </summary>
    public bool IsActionable => GeometryIsValid && CoverageGapCount == 0;
}
