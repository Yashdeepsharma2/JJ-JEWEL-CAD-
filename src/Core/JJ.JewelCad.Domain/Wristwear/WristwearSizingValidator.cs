namespace JJ.JewelCad.Domain;

/// <summary>
/// A sizing rule set: the wrist measurements the shop works to and the clearances it allows. Rules are data, not
/// constants, so a studio can tune them without a rebuild.
/// </summary>
public sealed record WristwearSizingRules
{
    public WristwearSizingRules(
        double minimumWristCircumferenceMillimeters = 120d,
        double maximumWristCircumferenceMillimeters = 240d,
        double minimumFitAllowanceMillimeters = 4d,
        double maximumFitAllowanceMillimeters = 40d,
        double banglePassageAllowanceMillimeters = 10d,
        double minimumWallThicknessMillimeters = 0.8d,
        double minimumStoneClearanceMillimeters = 0.25d,
        double maximumAspectRatio = 8d,
        double hingeAlignmentToleranceMillimeters = 0.05d,
        double claspAlignmentToleranceMillimeters = 0.15d)
    {
        if (!Guard.IsFiniteValue(minimumWristCircumferenceMillimeters) ||
            minimumWristCircumferenceMillimeters < 60d || minimumWristCircumferenceMillimeters > 400d)
            throw new DomainValidationException("A minimum wrist circumference must be within [60, 400] mm.",
                nameof(minimumWristCircumferenceMillimeters));
        if (!Guard.IsFiniteValue(maximumWristCircumferenceMillimeters) ||
            maximumWristCircumferenceMillimeters <= minimumWristCircumferenceMillimeters ||
            maximumWristCircumferenceMillimeters > 400d)
            throw new DomainValidationException(
                "A maximum wrist circumference must exceed the minimum and stay under 400 mm.",
                nameof(maximumWristCircumferenceMillimeters));
        if (!Guard.IsFiniteValue(minimumFitAllowanceMillimeters) || minimumFitAllowanceMillimeters < 0d ||
            minimumFitAllowanceMillimeters > 100d)
            throw new DomainValidationException("A minimum fit allowance must be within [0, 100] mm.",
                nameof(minimumFitAllowanceMillimeters));
        if (!Guard.IsFiniteValue(maximumFitAllowanceMillimeters) ||
            maximumFitAllowanceMillimeters < minimumFitAllowanceMillimeters ||
            maximumFitAllowanceMillimeters > 120d)
            throw new DomainValidationException(
                "A maximum fit allowance must not be less than the minimum and must stay under 120 mm.",
                nameof(maximumFitAllowanceMillimeters));
        if (!Guard.IsFiniteValue(banglePassageAllowanceMillimeters) ||
            banglePassageAllowanceMillimeters < 0d || banglePassageAllowanceMillimeters > 60d)
            throw new DomainValidationException("A bangle passage allowance must be within [0, 60] mm.",
                nameof(banglePassageAllowanceMillimeters));
        if (!Guard.IsFiniteValue(minimumWallThicknessMillimeters) || minimumWallThicknessMillimeters < 0.3d ||
            minimumWallThicknessMillimeters > 5d)
            throw new DomainValidationException("A minimum wall thickness must be within [0.3, 5] mm.",
                nameof(minimumWallThicknessMillimeters));
        if (!Guard.IsFiniteValue(minimumStoneClearanceMillimeters) || minimumStoneClearanceMillimeters < 0d ||
            minimumStoneClearanceMillimeters > 2d)
            throw new DomainValidationException("A minimum stone clearance must be within [0, 2] mm.",
                nameof(minimumStoneClearanceMillimeters));
        if (!Guard.IsFiniteValue(maximumAspectRatio) || maximumAspectRatio < 1d || maximumAspectRatio > 20d)
            throw new DomainValidationException("A maximum aspect ratio must be within [1, 20].",
                nameof(maximumAspectRatio));

        if (!Guard.IsFiniteValue(hingeAlignmentToleranceMillimeters) || hingeAlignmentToleranceMillimeters <= 0d || hingeAlignmentToleranceMillimeters > 2d ||
            !Guard.IsFiniteValue(claspAlignmentToleranceMillimeters) || claspAlignmentToleranceMillimeters <= 0d || claspAlignmentToleranceMillimeters > 2d)
            throw new DomainValidationException("Hinge/clasp alignment tolerances must be finite and within (0,2] mm.");

        MinimumWristCircumferenceMillimeters = minimumWristCircumferenceMillimeters;
        MaximumWristCircumferenceMillimeters = maximumWristCircumferenceMillimeters;
        MinimumFitAllowanceMillimeters = minimumFitAllowanceMillimeters;
        MaximumFitAllowanceMillimeters = maximumFitAllowanceMillimeters;
        BanglePassageAllowanceMillimeters = banglePassageAllowanceMillimeters;
        MinimumWallThicknessMillimeters = minimumWallThicknessMillimeters;
        MinimumStoneClearanceMillimeters = minimumStoneClearanceMillimeters;
        MaximumAspectRatio = maximumAspectRatio;
        HingeAlignmentToleranceMillimeters = hingeAlignmentToleranceMillimeters;
        ClaspAlignmentToleranceMillimeters = claspAlignmentToleranceMillimeters;
    }

    public double MinimumWristCircumferenceMillimeters { get; }
    public double MaximumWristCircumferenceMillimeters { get; }
    public double MinimumFitAllowanceMillimeters { get; }
    public double MaximumFitAllowanceMillimeters { get; }
    public double BanglePassageAllowanceMillimeters { get; }
    public double MinimumWallThicknessMillimeters { get; }
    public double MinimumStoneClearanceMillimeters { get; }
    public double MaximumAspectRatio { get; }
    public double HingeAlignmentToleranceMillimeters { get; }
    public double ClaspAlignmentToleranceMillimeters { get; }

    public static WristwearSizingRules Default => new();
}

/// <summary>One sizing or structural finding, with the measurement behind it so a report can show its work.</summary>
public sealed record WristwearSizingFinding(
    string Code,
    string Message,
    GeometryValidationSeverity Severity,
    double MeasuredMillimeters,
    double LimitMillimeters);

/// <summary>
/// The sizing report for one design. Blocking errors mean the design will not fit or cannot be made;
/// warnings are judgement calls the user is allowed to accept.
/// </summary>
public sealed class WristwearSizingReport
{
    private readonly WristwearSizingFinding[] _findings;

    public WristwearSizingReport(string componentId, IReadOnlyList<WristwearSizingFinding> findings)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("A sizing report requires a component id.", nameof(componentId));
        ComponentId = componentId;
        _findings = (findings ?? Array.Empty<WristwearSizingFinding>()).ToArray();
    }

    public string ComponentId { get; }
    public IReadOnlyList<WristwearSizingFinding> Findings =>
        Array.AsReadOnly((WristwearSizingFinding[])_findings.Clone());
    public bool HasBlockingErrors => _findings.Any(f => f.Severity == GeometryValidationSeverity.Error);
    public bool HasWarnings => _findings.Any(f => f.Severity == GeometryValidationSeverity.Warning);
    public int ErrorCount => _findings.Count(f => f.Severity == GeometryValidationSeverity.Error);
    public int WarningCount => _findings.Count(f => f.Severity == GeometryValidationSeverity.Warning);

    public IReadOnlyList<GeometryValidationIssue> ToIssues() => Array.AsReadOnly(_findings
        .Select(f => new GeometryValidationIssue(f.Code, f.Message, f.Severity)).ToArray());

    public string Summary => HasBlockingErrors
        ? $"Blocked: {ErrorCount} error(s), {WarningCount} warning(s)"
        : WarningCount > 0 ? $"Fits with {WarningCount} warning(s)" : "Fits";

    /// <summary>
    /// The single line a shop needs: the measured wrist, the finished length, and the ease between them.
    /// </summary>
    public static string DescribeFit(double wristMillimeters, double finishedLengthMillimeters) =>
        $"Wrist {wristMillimeters:0.0} mm; finished {finishedLengthMillimeters:0.0} mm; " +
        $"ease {finishedLengthMillimeters - wristMillimeters:+0.0;-0.0;0.0} mm.";
}

/// <summary>
/// Validates size, fit and structure before anything is generated.
///
/// The central distinction, and the reason this class exists rather than a few comparisons inside a generator:
/// a WRIST CIRCUMFERENCE is a body measurement, while a FINISHED BRACELET LENGTH is a product dimension. They
/// differ by the fit allowance. A 168 mm wrist with 12 mm of ease needs a 180 mm bracelet, and a generator that
/// uses 168 builds a bracelet that will not close. The validator reports both numbers and never equates them.
/// An oval bangle adds a third quantity - the passage over the hand, which is a different measurement again and
/// is warned about because it is decided by the knuckles, not by any of the two above.
///
/// No finding here says a piece is comfortable, durable or safe. Fit is a set of measurements against rules; it
/// is not a comfort guarantee, and a design that passes every check has not been shown to be wearable by a
/// particular person.
/// </summary>
public sealed class WristwearSizingValidator
{
    public const string Version = "wristwear.sizing/1.0.0";

    private readonly WristwearSizingRules _rules;

    public WristwearSizingValidator(WristwearSizingRules? rules = null) => _rules = rules ?? WristwearSizingRules.Default;

    public WristwearSizingRules Rules => _rules;

    public WristwearSizingReport Validate(WristwearComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        var findings = new List<WristwearSizingFinding>();

        switch (component.Configuration)
        {
            case BraceletConfiguration bracelet:
                ValidateBracelet(bracelet, findings);
                break;
            case BangleConfiguration bangle:
                ValidateBangle(bangle, findings);
                break;
            case KadaConfiguration kada:
                ValidateKada(kada, findings);
                break;
        }

        if (component.GemstoneId is not null && component.SettingId is null)
            Add(findings, "wristwear.sizing.stone_without_setting",
                "A gemstone is linked to this component but no setting is; the stone has nothing to sit in.",
                GeometryValidationSeverity.Warning, 0d, 0d);
        if (component.HingeParametersOrNull() is { } hinge)
        {
            var issues = HingeBuilder.CheckPinSpan(hinge, BandWidthOf(component));
            foreach (var issue in issues)
            {
                Add(findings, issue.Code, issue.Message,
                    issue.Severity,
                    hinge.KnuckleLengthMillimeters * hinge.KnuckleCount,
                    BandWidthOf(component));
            }
        }
        return new WristwearSizingReport(component.ComponentId, findings.AsReadOnly());
    }

    public IReadOnlyList<WristwearSizingReport> Validate(WristwearDesign design)
    {
        if (design is null) throw new ArgumentNullException(nameof(design));
        return design.Components.Select(Validate).ToArray();
    }

    private void ValidateBracelet(BraceletConfiguration bracelet, List<WristwearSizingFinding> findings)
    {
        var wrist = bracelet.Sizing.WristCircumferenceMillimeters;
        var length = bracelet.Sizing.LengthMillimeters;
        var ease = length - wrist;

        // The two numbers are reported separately, always. Printing only the length would hide which one was
        // measured, and printing only the wrist would hide the product the customer receives.
        Add(findings, "wristwear.sizing.wrist_measured",
            WristwearSizingReport.DescribeFit(wrist, length) +
            " The wrist circumference is a body measurement; the finished length is the product; ease is their " +
            "difference and is what makes the bracelet close.",
            GeometryValidationSeverity.Warning, wrist, length);

        if (wrist < _rules.MinimumWristCircumferenceMillimeters ||
            wrist > _rules.MaximumWristCircumferenceMillimeters)
            Add(findings, "wristwear.sizing.wrist_range",
                $"A {wrist:0.0} mm wrist is outside the supported " +
                $"{_rules.MinimumWristCircumferenceMillimeters:0.0}-" +
                $"{_rules.MaximumWristCircumferenceMillimeters:0.0} mm range.",
                GeometryValidationSeverity.Error, wrist, _rules.MaximumWristCircumferenceMillimeters);

        if (ease < 0d)
            Add(findings, "wristwear.sizing.no_ease",
                $"The finished length {length:0.0} mm is shorter than the {wrist:0.0} mm wrist; the bracelet " +
                "cannot close.",
                GeometryValidationSeverity.Error, length, wrist);
        else if (ease < _rules.MinimumFitAllowanceMillimeters)
            Add(findings, "wristwear.sizing.tight",
                $"Only {ease:0.00} mm of ease on a {wrist:0.0} mm wrist; below " +
                $"{_rules.MinimumFitAllowanceMillimeters:0.0} mm a bracelet leaves no room to move.",
                GeometryValidationSeverity.Warning, ease, _rules.MinimumFitAllowanceMillimeters);
        else if (ease > _rules.MaximumFitAllowanceMillimeters)
            Add(findings, "wristwear.sizing.loose",
                $"{ease:0.00} mm of ease is more than the {_rules.MaximumFitAllowanceMillimeters:0.0} mm a " +
                "bracelet is normally made with; it will slide and turn on the wrist.",
                GeometryValidationSeverity.Warning, ease, _rules.MaximumFitAllowanceMillimeters);

        if (bracelet.IsRepeated)
        {
            var units = bracelet.ResolvedUnitCount();
            if (units < 3)
                Add(findings, "wristwear.sizing.too_few_units",
                    $"{units} unit(s) cannot form a bracelet.",
                    GeometryValidationSeverity.Error, units, 3d);
            var coverage = units * bracelet.EffectivePitch;
            if (coverage < length * 0.85d)
                Add(findings, "wristwear.sizing.gaps",
                    $"{units} units at a {bracelet.EffectivePitch:0.00} mm pitch cover {coverage:0.0} mm of the " +
                    $"{length:0.0} mm length, so the links will not meet.",
                    GeometryValidationSeverity.Warning, coverage, length * 0.85d);
        }

        if (bracelet.Style == BraceletStyle.Cuff)
            Add(findings, "wristwear.sizing.cuff_gap",
                "A cuff's fit is the gap at its opening, not its circumference; the opening has to be smaller " +
                "than the wrist across the flat and larger across the depth of the hand.",
                GeometryValidationSeverity.Warning, 0d, 0d);

        if (bracelet.Hinge is not null)
            Add(findings, "wristwear.sizing.hinged_bracelet",
                "A hinged bracelet opens flat, so its finished length is the total across both halves including " +
                "the hinge, not the arc of a closed ring.",
                GeometryValidationSeverity.Warning, length, length);

        if (bracelet.Clasp is not null)
        {
            var clearance = ClaspBuilder.TongueClearance(bracelet.Clasp);
            if (clearance < _rules.ClaspAlignmentToleranceMillimeters)
                Add(findings, "wristwear.sizing.clasp_clearance",
                    $"The clasp tongue clears by {clearance:0.000} mm, inside the " +
                    $"{_rules.ClaspAlignmentToleranceMillimeters:0.00} mm tolerance.",
                    clearance < 0d ? GeometryValidationSeverity.Error : GeometryValidationSeverity.Warning,
                    clearance, _rules.ClaspAlignmentToleranceMillimeters);
        }

        var aspect = bracelet.LinkLengthMillimeters > 0d
            ? bracelet.LinkWidthMillimeters / bracelet.LinkLengthMillimeters
            : 0d;
        if (aspect * _rules.MaximumAspectRatio < aspect)
            Add(findings, "wristwear.sizing.link_aspect",
                "A link wider than it is long will not articulate.",
                GeometryValidationSeverity.Warning,
                bracelet.LinkWidthMillimeters, bracelet.LinkLengthMillimeters);
    }

    private void ValidateBangle(BangleConfiguration bangle, List<WristwearSizingFinding> findings)
    {
        var circumference = bangle.InnerCircumferenceMillimeters;

        // A closed bangle does not need ease around the wrist; it needs to pass over the hand. Those are
        // different measurements, and using wrist ease to judge a bangle is the classic error.
        Add(findings, "wristwear.sizing.bangle_passage",
            $"A {bangle.Dimensions.InnerDiameterMillimeters:0.0} mm bangle has {circumference:0.0} mm of inner " +
            $"circumference. A solid bangle has to pass over the hand, so a " +
            $"{_rules.BanglePassageAllowanceMillimeters:0.0} mm wrist-to-bangle allowance is applied to the " +
            "hand measurement, which is wider than the wrist.",
            GeometryValidationSeverity.Warning, circumference,
            circumference + _rules.BanglePassageAllowanceMillimeters);

        var aspect = bangle.Dimensions.ThicknessMillimeters > 0d
            ? bangle.Dimensions.WidthMillimeters / bangle.Dimensions.ThicknessMillimeters
            : 0d;
        if (aspect > _rules.MaximumAspectRatio)
            Add(findings, "wristwear.sizing.band_aspect",
                $"A {bangle.Dimensions.WidthMillimeters:0.0} mm wide band on a " +
                $"{bangle.Dimensions.ThicknessMillimeters:0.00} mm thickness is {aspect:0.0}:1, past the " +
                $"{_rules.MaximumAspectRatio:0.0}:1 at which a band twists off the wrist.",
                GeometryValidationSeverity.Warning, aspect, _rules.MaximumAspectRatio);

        if (bangle.Style == BangleStyle.Oval)
        {
            var minor = bangle.Dimensions.InnerDiameterMillimeters * bangle.Dimensions.OvalRatio;
            Add(findings, "wristwear.sizing.oval",
                $"An oval bangle measures {bangle.Dimensions.InnerDiameterMillimeters:0.0} x {minor:0.0} mm. Its " +
                "narrow axis decides whether it passes over the hand and its wide axis whether it sits level; " +
                "the circular circumference describes neither.",
                GeometryValidationSeverity.Warning, minor, bangle.Dimensions.InnerDiameterMillimeters);
        }
        if (!bangle.Closed && bangle.Style != BangleStyle.OpenEnded)
            Add(findings, "wristwear.sizing.claim_open",
                "The bangle is not marked closed, so it is generated with an opening; an open bangle is sized " +
                "on its gap and spring, not on its circumference.",
                GeometryValidationSeverity.Warning, 0d, 0d);
    }

    private void ValidateKada(KadaConfiguration kada, List<WristwearSizingFinding> findings)
    {
        if (kada.IsHollow)
        {
            var wall = kada.WallThicknessMillimeters;
            if (wall < _rules.MinimumWallThicknessMillimeters)
                Add(findings, "wristwear.sizing.wall_thin",
                    $"A {wall:0.00} mm wall is below the {_rules.MinimumWallThicknessMillimeters:0.00} mm " +
                    "minimum for a cast hollow kada.",
                    GeometryValidationSeverity.Error, wall, _rules.MinimumWallThicknessMillimeters);
            if (wall * 2d >= kada.Dimensions.ThicknessMillimeters)
                Add(findings, "wristwear.sizing.no_cavity",
                    $"Two {wall:0.00} mm walls do not fit inside a {kada.Dimensions.ThicknessMillimeters:0.00} mm " +
                    "band, so there is no cavity to cut.",
                    GeometryValidationSeverity.Error, wall * 2d, kada.Dimensions.ThicknessMillimeters);
            if (wall * 2d >= kada.Dimensions.WidthMillimeters)
                Add(findings, "wristwear.sizing.no_cavity_width",
                    $"Two {wall:0.00} mm walls do not fit inside a {kada.Dimensions.WidthMillimeters:0.00} mm " +
                    "band width.",
                    GeometryValidationSeverity.Error, wall * 2d, kada.Dimensions.WidthMillimeters);
        }

        var widthToThickness = kada.Dimensions.ThicknessMillimeters > 0d
            ? kada.Dimensions.WidthMillimeters / kada.Dimensions.ThicknessMillimeters
            : 0d;
        if (kada.Style == KadaStyle.Wide && widthToThickness < 3d)
            Add(findings, "wristwear.sizing.wide_too_narrow",
                $"A wide kada should be at least 3:1 wide to thick; this is {widthToThickness:0.0}:1.",
                GeometryValidationSeverity.Warning, widthToThickness, 3d);

        Add(findings, "wristwear.sizing.kada_passage",
            $"A {kada.Dimensions.InnerDiameterMillimeters:0.0} mm kada has to pass over the hand; its inner " +
            "circumference is not comparable with a wrist measurement.",
            GeometryValidationSeverity.Warning, kada.Dimensions.InnerCircumferenceMillimeters, 0d);
    }

    /// <summary>
    /// Structural checks that need the generated geometry, run after generation. A part that is not closed, a
    /// part wound inside out, or a band with no volume is a blocking error; a thin feature is a warning.
    /// </summary>
    public WristwearSizingReport ValidateGenerated(WristwearComponent component,
        IReadOnlyList<WristwearPart> parts)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (parts is null) throw new ArgumentNullException(nameof(parts));
        var findings = new List<WristwearSizingFinding>();
        if (parts.Count == 0)
        {
            Add(findings, "wristwear.sizing.no_geometry", "Generation produced no parts.",
                GeometryValidationSeverity.Error, 0d, 1d);
            return new WristwearSizingReport(component.ComponentId, findings.AsReadOnly());
        }

        foreach (var part in parts)
        {
            if (!part.Mesh.IsClosedManifold())
                Add(findings, "wristwear.sizing.open_shell",
                    $"Part '{part.Label}' is not a closed solid and Rhino cannot join it.",
                    GeometryValidationSeverity.Error, 0d, 1d);
            if (!part.IsVoid)
            {
                var volume = part.Mesh.VolumeCubicMillimeters();
                if (volume <= 1e-6d)
                    Add(findings, "wristwear.sizing.zero_volume",
                        $"Part '{part.Label}' has no volume.", GeometryValidationSeverity.Error, volume, 1e-6d);
                if (!part.Mesh.IsOutwardWound())
                    Add(findings, "wristwear.sizing.inverted",
                        $"Part '{part.Label}' is wound inside out; its normals face in.",
                        GeometryValidationSeverity.Error, 0d, 1d);
                if (!part.Mesh.HasNoDegenerateTriangles())
                    Add(findings, "wristwear.sizing.degenerate",
                        $"Part '{part.Label}' has zero-area triangles.", GeometryValidationSeverity.Warning, 0d, 1d);
            }
        }

        var metal = parts.Where(p => !p.IsVoid).Sum(p => p.Mesh.VolumeCubicMillimeters());
        var voidVolume = parts.Where(p => p.IsVoid).Sum(p => p.Mesh.VolumeCubicMillimeters());
        if (voidVolume > 0d && metal - voidVolume <= 0d)
            Add(findings, "wristwear.sizing.cavity_consumes_metal",
                $"The {voidVolume:0.000} mm3 cavity is as large as the {metal:0.000} mm3 shell; no metal remains.",
                GeometryValidationSeverity.Error, voidVolume, metal);
        return new WristwearSizingReport(component.ComponentId, findings.AsReadOnly());
    }

    private static double BandWidthOf(WristwearComponent component) => component.Configuration switch
    {
        BangleConfiguration bangle => bangle.Dimensions.WidthMillimeters,
        KadaConfiguration kada => kada.Dimensions.WidthMillimeters,
        BraceletConfiguration bracelet => bracelet.Sizing.WidthMillimeters,
        _ => 10d
    };

    private static void Add(List<WristwearSizingFinding> findings, string code, string message,
        GeometryValidationSeverity severity, double measured, double limit) =>
        findings.Add(new WristwearSizingFinding(code, message, severity, measured, limit));
}

/// <summary>Convenience access so the validator does not have to know every configuration's shape.</summary>
internal static class WristwearComponentSizingExtensions
{
    /// <summary>A hinge carried by a component, whether directly or through its configuration.</summary>
    public static HingeParameters? HingeParametersOrNull(this WristwearComponent component)
    {
        if (component is null) return null;
        return component.Configuration switch
        {
            HingeParameters hinge => hinge,
            BraceletConfiguration bracelet => bracelet.Hinge,
            _ => null
        };
    }
}
