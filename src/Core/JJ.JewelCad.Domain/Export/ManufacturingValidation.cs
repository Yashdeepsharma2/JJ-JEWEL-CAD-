namespace JJ.JewelCad.Domain.Export;

/// <summary>What a manufacturing check is about.</summary>
public enum ManufacturingCheckKind
{
    MinimumWallThickness = 0,
    MinimumFeatureSize = 1,
    StoneSeatClearance = 2,
    ProngGeometry = 3,
    RingShankDimensions = 4,
    ThinSections = 5,
    HollowOpenings = 6,
    SolidIntegrity = 7,
    MeshWatertightness = 8,
    ComponentIntersections = 9,
    BoundingDimensions = 10,
    SmallUnsupportedDetails = 11,
    FragileGeometry = 12
}

/// <summary>
/// The result of one manufacturing check: passed, failed, or not evaluated.
///
/// <para><b>Why <see cref="NotEvaluated"/> is a first-class value.</b> The brief's own rule and this project's Phase 13 rule are the same: an
/// unevaluated rule is never a pass. But there is a subtler case specific to manufacturing. A check may be unevaluated because the SDK has no
/// member for it, <i>or</i> because the selected profile states no limit for it. Both must read differently to the user, because the first is a
/// limit of this software and the second is something the user can fix in ten seconds by entering their provider's figure.</para>
/// </summary>
public enum ManufacturingCheckResult
{
    Passed = 0,
    Failed = 1,

    /// <summary>The SDK has no way to measure this. Nothing can be done about it here.</summary>
    NotSupportedBySdk = 2,

    /// <summary>The selected profile states no limit, so there is nothing to compare against.</summary>
    NoLimitInProfile = 3,

    /// <summary>The document could not supply what the check needs.</summary>
    NotEvaluated = 4
}

/// <summary>One manufacturing check's outcome.</summary>
public sealed record ManufacturingFinding
{
    public ManufacturingCheckKind Kind { get; }
    public ManufacturingCheckResult Result { get; }
    public MeshIssueSeverity Severity { get; }

    /// <summary>The measured value, when one was measured.</summary>
    public double? MeasuredMm { get; }

    /// <summary>The limit it was compared against, when the profile stated one.</summary>
    public double? LimitMm { get; }

    /// <summary>Which object or component the finding concerns.</summary>
    public string Subject { get; }

    public string Description { get; }
    public string SuggestedAction { get; }

    public ManufacturingFinding(
        ManufacturingCheckKind kind,
        ManufacturingCheckResult result,
        MeshIssueSeverity severity,
        string subject,
        string description,
        double? measuredMm = null,
        double? limitMm = null,
        string suggestedAction = "")
    {
        if (!Enum.IsDefined(typeof(ManufacturingCheckKind), kind))
            throw new DomainValidationException("A manufacturing check kind is unrecognised.", nameof(kind));

        if (!Enum.IsDefined(typeof(ManufacturingCheckResult), result))
            throw new DomainValidationException("A manufacturing check result is unrecognised.", nameof(result));

        Kind = kind;
        Result = result;
        Severity = severity;
        Subject = (subject is null || string.IsNullOrWhiteSpace(subject)) ? "(piece)" : subject.Trim();
        Description = (description is null || string.IsNullOrWhiteSpace(description)) ? kind.ToString() : description.Trim();
        MeasuredMm = measuredMm;
        LimitMm = limitMm;
        SuggestedAction = (suggestedAction is null || string.IsNullOrWhiteSpace(suggestedAction)) ? string.Empty : suggestedAction.Trim();
    }

    /// <summary>The check name in a user's words.</summary>
    public string CheckName => Kind switch
    {
        ManufacturingCheckKind.MinimumWallThickness => "Minimum wall thickness",
        ManufacturingCheckKind.MinimumFeatureSize => "Minimum feature size",
        ManufacturingCheckKind.StoneSeatClearance => "Stone-seat clearance",
        ManufacturingCheckKind.ProngGeometry => "Prong geometry",
        ManufacturingCheckKind.RingShankDimensions => "Ring shank dimensions",
        ManufacturingCheckKind.ThinSections => "Thin connecting sections",
        ManufacturingCheckKind.HollowOpenings => "Hollow component openings",
        ManufacturingCheckKind.SolidIntegrity => "Solid integrity",
        ManufacturingCheckKind.MeshWatertightness => "Mesh watertightness",
        ManufacturingCheckKind.ComponentIntersections => "Component intersections",
        ManufacturingCheckKind.BoundingDimensions => "Bounding dimensions",
        ManufacturingCheckKind.SmallUnsupportedDetails => "Small unsupported details",
        _ => "Fragile geometry"
    };

    /// <summary>A one-line record, complete enough that a report needs no other source.</summary>
    public string Line
    {
        get
        {
            var measured = MeasuredMm.HasValue ? $"{MeasuredMm.Value:0.###} mm" : "not measured";
            var limit = LimitMm.HasValue ? $"{LimitMm.Value:0.###} mm" : "no limit set";

            return Result switch
            {
                ManufacturingCheckResult.Passed => $"{CheckName}: passed ({measured} against {limit}).",
                ManufacturingCheckResult.Failed => $"{CheckName}: FAILED ({measured} against {limit}). {SuggestedAction}",
                ManufacturingCheckResult.NoLimitInProfile =>
                    $"{CheckName}: not checked, because the selected process profile states no limit. {SuggestedAction}",
                ManufacturingCheckResult.NotSupportedBySdk =>
                    $"{CheckName}: not checked, because this build has no supported way to measure it. {SuggestedAction}",
                _ => $"{CheckName}: not checked. {SuggestedAction}"
            };
        }
    }
}

/// <summary>
/// A complete manufacturing-readiness report for one design against one profile.
///
/// <para><b>What this report is not.</b> It is not a casting guarantee, a strength analysis, a resin-compatibility statement, a certification, or a
/// manufacturing approval. The brief says so, and the type says so in a constant that travels with every report, every manifest and every screen. A
/// geometric check can find a wall thinner than the number the user typed; it cannot know whether that alloy, in that mould, at that temperature,
/// will fill.</para>
///
/// <para><b>Why the profile is recorded in the report.</b> A validation is only meaningful against the numbers it used. A report that says "passed"
/// without saying "against profile v3, which states 0.6 mm minimum" is unauditable, and becomes a false claim the moment the profile is edited.</para>
/// </summary>
public sealed record ManufacturingValidationReport
{
    /// <summary>The refusal that travels with every report.</summary>
    public const string GuaranteeRefusal =
        "This report describes geometry measured against limits you or a provider supplied. It is not a guarantee that a piece will cast, print, " +
        "hold a stone, or survive wear, and it is not a manufacturing approval or certification. Confirm every limit against the actual process and " +
        "provider before production.";

    public string DesignName { get; }
    public string ProfileId { get; }
    public string ProfileName { get; }
    public int ProfileVersion { get; }
    public ProfileProvenance ProfileProvenance { get; }
    public IReadOnlyList<ManufacturingFinding> Findings { get; }
    public DateTimeOffset EvaluatedAt { get; }
    public int ObjectCount { get; }

    public ManufacturingValidationReport(
        string designName,
        ManufacturingProfile profile,
        IEnumerable<ManufacturingFinding>? findings = null,
        int objectCount = 0)
    {
        if (profile is null) throw new DomainValidationException("A validation needs a profile to validate against.", nameof(profile));

        DesignName = (designName is null || string.IsNullOrWhiteSpace(designName)) ? "(design)" : designName.Trim();
        ProfileId = profile.Id;
        ProfileName = profile.Name;
        ProfileVersion = profile.Version;
        ProfileProvenance = profile.Provenance;
        Findings = Array.AsReadOnly((findings ?? Array.Empty<ManufacturingFinding>()).ToArray());
        EvaluatedAt = DateTimeOffset.UtcNow;
        ObjectCount = Math.Max(0, objectCount);
    }

    public IReadOnlyList<ManufacturingFinding> Failed =>
        Findings.Where(finding => finding.Result == ManufacturingCheckResult.Failed).ToArray();

    /// <summary>Checks that did not run, whatever the reason. The list that stops a partial report reading as a clean one.</summary>
    public IReadOnlyList<ManufacturingFinding> NotChecked =>
        Findings.Where(finding => finding.Result is ManufacturingCheckResult.NoLimitInProfile
                                     or ManufacturingCheckResult.NotSupportedBySdk
                                     or ManufacturingCheckResult.NotEvaluated).ToArray();

    public IReadOnlyList<ManufacturingFinding> Passed =>
        Findings.Where(finding => finding.Result == ManufacturingCheckResult.Passed).ToArray();

    /// <summary>Whether every check that could run, ran and passed. False when any check was skipped, whatever the reason.</summary>
    public bool IsClean => Findings.Count > 0 && Failed.Count == 0 && NotChecked.Count == 0;

    /// <summary>Whether any finding would block an export.</summary>
    public bool HasBlockingIssues => Failed.Any(finding => finding.Severity == MeshIssueSeverity.Blocking);

    /// <summary>
    /// The warning an export should carry when this report is attached to it.
    ///
    /// Empty when the report is clean, so a caller can concatenate rather than branch, and so an export of a fully-checked design is not buried
    /// under boilerplate it does not need.
    /// </summary>
    public IReadOnlyList<string> ExportWarnings()
    {
        var warnings = new List<string>();

        foreach (var finding in Failed)
            warnings.Add($"Manufacturing check failed: {finding.Line}");

        if (NotChecked.Count > 0)
        {
            warnings.Add(
                $"{NotChecked.Count} manufacturing check(s) did not run, so this export is not evidence that the design meets the process limits. " +
                "See the validation report for which, and why.");
        }

        if (ProfileProvenance == ProfileProvenance.Unspecified)
        {
            warnings.Add(
                "No process profile with stated limits was selected, so no manufacturing limit was enforced on this export.");
        }

        return warnings;
    }

    /// <summary>The sentence a user reads first.</summary>
    public string Summary
    {
        get
        {
            if (Findings.Count == 0)
                return "No check ran, so nothing is claimed about this design's manufacturability.";

            var failed = Failed.Count;
            var notChecked = NotChecked.Count;

            if (failed > 0)
                return $"{failed} of {Findings.Count} checks failed against '{ProfileName}' version {ProfileVersion}. " +
                       $"{GuaranteeRefusal}";

            if (notChecked > 0)
                return $"No check failed, but {notChecked} of {Findings.Count} did not run, so this is a partial result and not a clean one. " +
                       $"{GuaranteeRefusal}";

            return $"All {Findings.Count} checks passed against '{ProfileName}' version {ProfileVersion}. {GuaranteeRefusal}";
        }
    }
}
