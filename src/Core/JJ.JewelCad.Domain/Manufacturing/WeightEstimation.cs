namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// Where a weight number came from. Kept separate from the number itself so no reader has to guess.
/// </summary>
public enum WeightBasis
{
    /// <summary>Computed from the modelled solid's own volume and a material density.</summary>
    ModelGeometry = 0,

    /// <summary>A simplified gemstone mass derived from its dimensions, not from a measured solid.</summary>
    EstimatedFromDimensions = 1,

    /// <summary>Weighed on a scale and entered by a person. The only figure here that is a measurement of real metal.</summary>
    Measured = 2,

    /// <summary>Derived from a model figure by applying a stated production allowance.</summary>
    ProductionEstimate = 3
}

/// <summary>
/// A mass with its basis, its material, and the assumptions behind it.
///
/// The type deliberately cannot be added to another mass of a different basis without the caller saying so. Adding a measured
/// weight to an estimated one produces a number that is neither, and the arithmetic is exactly where that mistake would
/// happen silently.
/// </summary>
public sealed record MassEstimate
{
    public MassEstimate(
        double grams,
        WeightBasis basis,
        string? materialId,
        string description,
        double? volumeCubicMillimeters = null,
        IReadOnlyList<string>? assumptions = null)
    {
        if (double.IsNaN(grams) || double.IsInfinity(grams) || grams < 0d)
            throw new DomainValidationException("A mass must be finite and cannot be negative.", nameof(grams));
        if (!Enum.IsDefined(typeof(WeightBasis), basis))
            throw new DomainValidationException("The weight basis is unsupported.", nameof(basis));
        if (basis is WeightBasis.ModelGeometry or WeightBasis.ProductionEstimate or WeightBasis.EstimatedFromDimensions
            && (materialId is null || string.IsNullOrWhiteSpace(materialId)))
            // A mass with no material cannot be reproduced: 8 g of what?
            throw new DomainValidationException("A computed mass must record the material it was computed for.", nameof(materialId));

        Grams = grams;
        Basis = basis;
        MaterialId = materialId;
        Description = ValidationFinding.Require(description, nameof(description), 240);
        VolumeCubicMillimeters = volumeCubicMillimeters;
        Assumptions = (assumptions ?? Array.Empty<string>()).ToArray();
    }

    public double Grams { get; }
    public WeightBasis Basis { get; }
    public string? MaterialId { get; }
    public string Description { get; }
    public double? VolumeCubicMillimeters { get; }
    public IReadOnlyList<string> Assumptions { get; }

    public double Milligrams => Grams * 1000d;

    /// <summary>
    /// How this figure was produced, in one sentence, for display beside it.
    ///
    /// The wording for a model figure names the estimate explicitly rather than saying "weight", because the difference
    /// between a computed mass and a weighed one is the difference between a plan and a fact.
    /// </summary>
    public string BasisStatement => Basis switch
    {
        WeightBasis.ModelGeometry =>
            "Estimated from the modelled solid volume and the material's nominal density. Not a weighed weight.",
        WeightBasis.EstimatedFromDimensions =>
            "Estimated from the gemstone's dimensions and a standard shape formula. Not a measured stone.",
        WeightBasis.Measured =>
            "Entered from a physical measurement.",
        WeightBasis.ProductionEstimate =>
            "Derived from the model estimate by applying the stated production allowances. Assumptions compound.",
        _ => "The basis of this figure is not stated."
    };

    public override string ToString() => $"{Grams:0.###} g ({Basis})";
}

/// <summary>
/// The production allowances that separate a model weight from the metal a bench actually needs.
///
/// Every field is an assumption the workshop makes, not a standard. They are stored as plain numbers with a default of zero
/// so that a caller who has not thought about them gets the model figure and nothing invented on their behalf.
/// </summary>
public sealed record ProductionAllowance
{
    public ProductionAllowance(
        double sprueAndButtonFraction = 0d,
        double castingLossFraction = 0d,
        double finishingLossFraction = 0d,
        double polishingLossFraction = 0d,
        string? note = null)
    {
        foreach (var (value, name) in new[]
                 {
                     (sprueAndButtonFraction, nameof(sprueAndButtonFraction)),
                     (castingLossFraction, nameof(castingLossFraction)),
                     (finishingLossFraction, nameof(finishingLossFraction)),
                     (polishingLossFraction, nameof(polishingLossFraction))
                 })
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0d || value > 1d)
                throw new DomainValidationException(
                    $"{name} must be a fraction within [0, 1]. A value of 1 or more would consume the whole piece.", name);
        }

        SprueAndButtonFraction = sprueAndButtonFraction;
        CastingLossFraction = castingLossFraction;
        FinishingLossFraction = finishingLossFraction;
        PolishingLossFraction = polishingLossFraction;
        Note = ValidationFinding.Optional(note, 300, nameof(note));
    }

    /// <summary>Metal in the sprue and button, as a fraction of the piece's mass. Zero when the caller has not stated one.</summary>
    public double SprueAndButtonFraction { get; }

    /// <summary>Metal lost to the casting process itself — spillage, crucible residue.</summary>
    public double CastingLossFraction { get; }

    /// <summary>Metal removed during filing and clean-up.</summary>
    public double FinishingLossFraction { get; }

    /// <summary>Metal removed during polishing.</summary>
    public double PolishingLossFraction { get; }

    public string? Note { get; }

    /// <summary>No allowances: the production weight equals the model weight and the report says why.</summary>
    public static ProductionAllowance None { get; } = new();

    /// <summary>
    /// The total factor applied to a model mass.
    ///
    /// Additive rather than multiplicative, because these are separate quantities of metal that all scale with the piece —
    /// compounding them would overstate the requirement, and understating metal needed for a casting run is the expensive
    /// direction to be wrong in only when it happens to be wrong favourably, which cannot be relied on.
    /// </summary>
    public double TotalFraction =>
        SprueAndButtonFraction + CastingLossFraction + FinishingLossFraction + PolishingLossFraction;

    public bool IsZero => TotalFraction <= 0d;

    /// <summary>The assumptions in words, for the report. Empty when no allowance was configured.</summary>
    public IReadOnlyList<string> Describe()
    {
        var statements = new List<string>();
        if (SprueAndButtonFraction > 0d)
            statements.Add($"Sprue and button add {SprueAndButtonFraction:P1} of the piece mass.");
        if (CastingLossFraction > 0d)
            statements.Add($"Casting loss is assumed at {CastingLossFraction:P1}.");
        if (FinishingLossFraction > 0d)
            statements.Add($"Finishing removes {FinishingLossFraction:P1}.");
        if (PolishingLossFraction > 0d)
            statements.Add($"Polishing removes {PolishingLossFraction:P1}.");
        if (statements.Count == 0)
            statements.Add("No production allowance was configured, so the production figure equals the model estimate.");
        if (Note is not null) statements.Add(Note);
        statements.Add("Every allowance here is an assumption supplied by the user; none is a standard.");
        return statements.AsReadOnly();
    }
}

/// <summary>
/// The full weight picture for one design: what the model says, what production is assumed to need, and what was actually
/// measured.
///
/// Keeping all three as separate fields — rather than one "weight" — is the point. A designer needs the model figure, a caster
/// needs the production figure, and quality control needs the measured figure, and conflating them produces a number that
/// answers none of those questions.
/// </summary>
public sealed record WeightEstimation
{
    public WeightEstimation(
        IReadOnlyList<MassEstimate> componentEstimates,
        MassEstimate? gemstoneEstimate,
        MassEstimate? productionEstimate,
        MassEstimate? measuredWeight,
        ProductionAllowance allowance,
        IReadOnlyList<string>? notes = null)
    {
        ComponentEstimates = (componentEstimates ?? Array.Empty<MassEstimate>()).ToArray();
        GemstoneEstimate = gemstoneEstimate;
        ProductionEstimate = productionEstimate;
        MeasuredWeight = measuredWeight;
        Allowance = allowance ?? ProductionAllowance.None;
        Notes = (notes ?? Array.Empty<string>()).ToArray();
    }

    public IReadOnlyList<MassEstimate> ComponentEstimates { get; }
    public MassEstimate? GemstoneEstimate { get; }
    public MassEstimate? ProductionEstimate { get; }
    public MassEstimate? MeasuredWeight { get; }
    public ProductionAllowance Allowance { get; }
    public IReadOnlyList<string> Notes { get; }

    /// <summary>Total metal the model itself says the piece contains.</summary>
    public double ModelMetalGrams => ComponentEstimates.Sum(estimate => estimate.Grams);

    /// <summary>Total gemstone mass, or null when no stone estimate was supplied.</summary>
    public double? GemstoneGrams => GemstoneEstimate?.Grams;

    /// <summary>
    /// Model metal plus gemstone estimate, or null when the stone figure is unknown.
    ///
    /// Null rather than treating the stone as weightless: a ring quoted at its metal weight alone, with a 2 ct stone
    /// invisible in the total, is a quote that is wrong by the price of the stone.
    /// </summary>
    public double? TotalModelGrams => GemstoneEstimate is null ? null : ModelMetalGrams + GemstoneEstimate.Grams;

    /// <summary>Metal production is assumed to consume, or null when the allowance was not configured.</summary>
    public double? ProductionMetalGrams => ProductionEstimate?.Grams;

    /// <summary>
    /// The difference between the measured weight and the model estimate, or null when either is missing.
    ///
    /// A large discrepancy is not automatically an error: it may be a casting defect, a material that is not what the design
    /// says, or an inspection that measured a different body. The engine reports it and does not diagnose it.
    /// </summary>
    public double? MeasuredVersusModelGrams =>
        MeasuredWeight is null ? null : MeasuredWeight.Grams - ModelMetalGrams;

    /// <summary>The same difference as a fraction of the model figure, for a tolerance comparison.</summary>
    public double? MeasuredVersusModelFraction
    {
        get
        {
            if (MeasuredVersusModelGrams is null || ModelMetalGrams <= 0d) return null;
            return MeasuredVersusModelGrams.Value / ModelMetalGrams;
        }
    }

    /// <summary>
    /// Every figure with its basis, in a form a report can print without re-deriving anything.
    ///
    /// The gemstone line is omitted rather than shown as zero when unknown, because a zero reads as "no stone" and the truth
    /// is "not estimated".
    /// </summary>
    public IReadOnlyList<string> Describe()
    {
        var lines = new List<string>
        {
            $"Model metal: {ModelMetalGrams:0.###} g from {ComponentEstimates.Count} component(s) of modelled solid volume."
        };
        if (GemstoneEstimate is not null)
            lines.Add($"Gemstone: {GemstoneEstimate.Grams:0.###} g estimated from dimensions.");
        else
            lines.Add("Gemstone: not estimated for this design.");
        if (TotalModelGrams is { } total)
            lines.Add($"Model total: {total:0.###} g including the gemstone estimate.");
        if (ProductionMetalGrams is { } production)
            lines.Add($"Production metal (metal only): {production:0.###} g with the configured allowances.");
        if (MeasuredWeight is not null)
            lines.Add($"Measured: {MeasuredWeight.Grams:0.###} g entered from a physical measurement.");
        lines.AddRange(Notes);
        return lines.AsReadOnly();
    }
}

/// <summary>
/// Computes weight estimates from modelled volumes and material densities.
///
/// Every method here takes volumes in cubic millimetres and materials with a stated density, and none of them invents a
/// figure. A missing material is a refusal, not a default: computing a ring's mass from an assumed gold density when the user
/// has not chosen a metal would produce a number that looks authoritative and is about nothing.
/// </summary>
public static class WeightEstimator
{
    /// <summary>A model volume beyond this is a units error rather than a piece of jewellery.</summary>
    public const double MaximumComponentVolumeCubicMillimeters = 1_000_000d;

    /// <summary>The mass of one component's modelled volume in a chosen material.</summary>
    public static MassEstimate EstimateComponent(
        string componentLabel,
        double volumeCubicMillimeters,
        JewelleryMaterial material,
        IReadOnlyList<string>? extraAssumptions = null)
    {
        if (material is null) throw new ArgumentNullException(nameof(material));
        if (double.IsNaN(volumeCubicMillimeters) || double.IsInfinity(volumeCubicMillimeters) || volumeCubicMillimeters < 0d)
            throw new DomainValidationException(
                "A component volume must be finite and cannot be negative.", nameof(volumeCubicMillimeters));
        if (volumeCubicMillimeters > MaximumComponentVolumeCubicMillimeters)
            throw new DomainValidationException(
                $"A component volume of {volumeCubicMillimeters:0} mm³ is outside any plausible jewellery size, so the model " +
                "is probably in the wrong units.", nameof(volumeCubicMillimeters));

        var grams = material.MassGramsForVolumeCubicMillimeters(volumeCubicMillimeters);
        var assumptions = new List<string>
        {
            $"Volume {volumeCubicMillimeters:0.###} mm³ measured from the modelled solid.",
            material.PrecisionStatement
        };
        var plausibility = material.PlausibilityNote();
        if (plausibility is not null) assumptions.Add(plausibility);
        if (extraAssumptions is not null) assumptions.AddRange(extraAssumptions);

        return new MassEstimate(grams, WeightBasis.ModelGeometry, material.Id,
            $"Model mass of {componentLabel}", volumeCubicMillimeters, assumptions.AsReadOnly());
    }

    /// <summary>
    /// The mass a production run is assumed to need, given a model total and the allowance.
    ///
    /// Returns null when the allowance is zero: producing an identical "production estimate" that merely repeats the model
    /// figure would suggest an allowance was applied when none was.
    /// </summary>
    public static MassEstimate? EstimateProduction(
        double modelMetalGrams, string materialId, ProductionAllowance allowance)
    {
        if (allowance is null) throw new ArgumentNullException(nameof(allowance));
        if (double.IsNaN(modelMetalGrams) || double.IsInfinity(modelMetalGrams) || modelMetalGrams < 0d)
            throw new DomainValidationException("A model mass must be finite and cannot be negative.", nameof(modelMetalGrams));
        if (allowance.IsZero) return null;

        var grams = modelMetalGrams * (1d + allowance.TotalFraction);
        return new MassEstimate(grams, WeightBasis.ProductionEstimate, materialId,
            "Production metal requirement for the metal content of this design",
            volumeCubicMillimeters: null,
            assumptions: allowance.Describe());
    }

    /// <summary>A measured weight entered by the user, with the note that it is the only measured figure in the report.</summary>
    public static MassEstimate RecordMeasured(double grams, string? note = null)
    {
        var assumptions = new List<string>
        {
            "Entered as a physical measurement. This is the only figure in the report that was weighed rather than computed."
        };
        if (note is not null) assumptions.Add(note);
        return new MassEstimate(grams, WeightBasis.Measured, null, "Measured weight", null, assumptions.AsReadOnly());
    }

    /// <summary>
    /// Builds the whole picture for a set of component volumes and an optional gemstone estimate.
    ///
    /// The production estimate is computed from the metal total only, never from the stone. A caster does not buy the
    /// diamond in the sprue.
    /// </summary>
    public static WeightEstimation Assemble(
        IReadOnlyList<(string Label, double VolumeCubicMillimeters)> components,
        JewelleryMaterial material,
        GemstoneCaratEstimate? gemstone = null,
        ProductionAllowance? allowance = null,
        MassEstimate? measured = null)
    {
        if (components is null) throw new ArgumentNullException(nameof(components));
        if (material is null) throw new ArgumentNullException(nameof(material));

        var estimates = new List<MassEstimate>(components.Count);
        foreach (var (label, volume) in components)
            estimates.Add(EstimateComponent(label, volume, material));

        var metalGrams = estimates.Sum(estimate => estimate.Grams);
        var effectiveAllowance = allowance ?? ProductionAllowance.None;

        MassEstimate? stoneEstimate = null;
        var notes = new List<string>();
        if (gemstone is not null)
        {
            stoneEstimate = GemstoneMass(gemstone);
            notes.Add("The gemstone figure is a shape-formula estimate from dimensions, not a measurement of the stone.");
        }

        return new WeightEstimation(
            estimates.AsReadOnly(),
            stoneEstimate,
            EstimateProduction(metalGrams, material.Id, effectiveAllowance),
            measured,
            effectiveAllowance,
            notes.AsReadOnly());
    }

    /// <summary>
    /// A mass figure for a gemstone estimate.
    ///
    /// The carat figure comes from <see cref="GemstoneCaratEstimate"/>, which is itself an estimate from dimensions. This
    /// method does not re-derive it; it labels it, which is the entire job.
    /// </summary>
    public static MassEstimate GemstoneMass(GemstoneCaratEstimate estimate)
    {
        if (estimate is null) throw new ArgumentNullException(nameof(estimate));

        var grams = estimate.WeightCarats * GemstoneCaratEstimate.GramsPerCarat;
        return new MassEstimate(grams, WeightBasis.EstimatedFromDimensions, null,
            $"Gemstone estimate ({estimate.WeightCarats:0.###} ct)",
            volumeCubicMillimeters: null,
            assumptions: new[]
            {
                $"Carat weight {estimate.WeightCarats:0.###} ct estimated from the stone's dimensions and a standard shape formula.",
                "The density used is the gemstone species' nominal figure; an actual stone of the same dimensions may weigh " +
                "differently because cut proportions vary."
            });
    }

    /// <summary>
    /// A finding describing how far the measured weight sits from the model estimate, or null when either is missing.
    ///
    /// The tolerance is the caller's, because a 5 % discrepancy on a 4 g ring is a different matter from 5 % on a 40 g
    /// bracelet. The engine does not choose a tolerance on the workshop's behalf.
    /// </summary>
    public static ValidationFinding? CompareMeasured(
        WeightEstimation estimation, double toleranceFraction, string ruleId = "weight.measured_vs_model")
    {
        if (estimation is null) throw new ArgumentNullException(nameof(estimation));
        if (double.IsNaN(toleranceFraction) || toleranceFraction < 0d || toleranceFraction > 1d)
            throw new DomainValidationException("A comparison tolerance must be within [0, 1].", nameof(toleranceFraction));

        var difference = estimation.MeasuredVersusModelGrams;
        if (difference is null) return null;

        var fraction = estimation.MeasuredVersusModelFraction ?? 0d;
        var magnitude = Math.Abs(fraction);
        var measurement = ValidationMeasurement.Against(
            "Measured minus model mass", difference.Value,
            -estimation.ModelMetalGrams * toleranceFraction, estimation.ModelMetalGrams * toleranceFraction, "g");

        if (magnitude <= toleranceFraction)
        {
            return new ValidationFinding(
                ruleId, 1, ValidationSeverity.Passed, ValidationCategory.WeightProduction,
                "Measured weight agrees with the model",
                $"The measured weight differs from the model estimate by {difference.Value:+0.###;-0.###;0} g " +
                $"({magnitude:P1}), inside the {toleranceFraction:P1} tolerance.",
                measurement: measurement,
                ruleSource: "User-supplied tolerance");
        }

        return new ValidationFinding(
            ruleId, 1, ValidationSeverity.Warning, ValidationCategory.WeightProduction,
            "Measured weight differs from the model",
            $"The measured weight differs from the model estimate by {difference.Value:+0.###;-0.###;0} g ({magnitude:P1}), " +
            $"outside the {toleranceFraction:P1} tolerance.",
            correctiveGuidance:
            "A discrepancy can come from a casting defect, a material that is not the one specified, a hollow that did not " +
            "fill, or an inspection that measured a different body. Identify the cause before adjusting the design; a model " +
            "figure is not the authority and neither is a single weighing.",
            measurement: measurement,
            ruleSource: "User-supplied tolerance");
    }
}
