namespace JJ.JewelCad.Domain;

/// <summary>How a carat/weight value was obtained.</summary>
public enum CaratEstimateMethod
{
    /// <summary>Net solid volume from the generated Rhino geometry, times density. Highest confidence.</summary>
    GeometryVolume = 0,

    /// <summary>Shape-specific dimension formula (GIA-style length × width × depth × shape coefficient).</summary>
    DimensionFormula = 1,

    /// <summary>Weight known from a certificate/scale and stored by the user; shown as recorded, not estimated.</summary>
    RecordedWeight = 2
}

/// <summary>
/// Result of a carat-weight calculation. Estimates are never presented as gemological certification:
/// every result carries its method, density provenance, and approximation flags.
/// </summary>
public sealed record GemstoneCaratEstimate(
    CaratEstimateMethod Method,
    double EstimatedVolumeCubicMillimeters,
    double DensityGramsPerCubicCentimeter,
    string DensitySource,
    bool IsDensityEstimate,
    double WeightGrams,
    double WeightCarats,
    double LengthToWidthRatio,
    bool IsApproximation,
    string MethodDescription,
    IReadOnlyList<string> Warnings)
{
    public const double GramsPerCarat = 0.2d; // 1 metric carat = 0.2 g exactly (CGPM definition).

    public string FormattedWeight => $"{WeightCarats:0.000} ct ({WeightGrams:0.000} g)";
}

/// <summary>
/// The complete, user-editable parametric definition of one gemstone: catalogue classification,
/// shape, cut, physical dimensions, cut parameters, and (for Custom shapes) the outline points.
/// Immutable — WPF edits produce new instances, mirroring the ring-design panel pattern.
/// </summary>
public sealed record GemstoneDefinition(
    string Id,
    string Name,
    GemstoneCategory Category,
    GemstoneShape Shape,
    GemstoneCut Cut,
    GemstoneDimensions Dimensions,
    GemstoneCutParameters CutParameters,
    string? MaterialPresetId,
    IReadOnlyList<OutlinePoint>? CustomOutline,
    string? Notes)
{
    public static GemstoneDefinition Create(
        string name,
        GemstoneCategory category,
        GemstoneShape shape,
        GemstoneCut cut,
        GemstoneDimensions dimensions,
        GemstoneCutParameters? cutParameters = null,
        string? materialPresetId = null,
        IReadOnlyList<OutlinePoint>? customOutline = null,
        string? notes = null)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException("A gemstone requires a name.", nameof(name));
        if (name.Length > 120)
            throw new DomainValidationException("A gemstone name may not exceed 120 characters.", nameof(name));
        if (!Enum.IsDefined(typeof(GemstoneCategory), category))
            throw new DomainValidationException("The gemstone category is unsupported.", nameof(category));
        if (!Enum.IsDefined(typeof(GemstoneShape), shape))
            throw new DomainValidationException("The gemstone shape is unsupported.", nameof(shape));
        if (!Enum.IsDefined(typeof(GemstoneCut), cut))
            throw new DomainValidationException("The gemstone cut is unsupported.", nameof(cut));

        if (dimensions is null) throw new DomainValidationException("Gemstone dimensions are required.", nameof(dimensions));
        _ = GemstoneDimensions.FromMillimeters(dimensions.LengthMillimeters, dimensions.WidthMillimeters, dimensions.HeightMillimeters);
        var outline = customOutline;
        if (shape == GemstoneShape.Custom)
        {
            if (outline is null)
                throw new DomainValidationException("A custom outline is required for the Custom shape.", nameof(customOutline));
            outline = Array.AsReadOnly(GemstoneOutline.ValidateCustom(outline).ToArray());
        }
        else if (outline is not null)
        {
            outline = null; // built-in shapes are always generated; a stray outline is not persisted
        }

        return new GemstoneDefinition(
            Guid.NewGuid().ToString("N"),
            name.Trim(),
            category,
            shape,
            cut,
            dimensions,
            cutParameters ?? GemstoneCutProfiles.For(cut).CreateDefaults(),
            (materialPresetId is null || string.IsNullOrWhiteSpace(materialPresetId)) ? null : materialPresetId.Trim(),
            outline,
            (notes is null || string.IsNullOrWhiteSpace(notes)) ? null : notes.Trim());
    }

    /// <summary>Full structural + envelope validation. Returns issues; geometry-dependent checks happen in the Rhino engine.</summary>
    public GeometryValidationResult Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        // Positional records and deserialization can bypass Create; validate before dereferencing.
        void Invalid(string field) => issues.Add(new GeometryValidationIssue("gemstone.structure.invalid",
            "Gemstone definition contains a missing, unsupported or out-of-range field.", GeometryValidationSeverity.Error, field));
        if (string.IsNullOrWhiteSpace(Id) || Id.Length > 160) Invalid(nameof(Id));
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 120 || Name.Any(char.IsControl)) Invalid(nameof(Name));
        if (!Enum.IsDefined(typeof(GemstoneCategory), Category)) Invalid(nameof(Category));
        if (!Enum.IsDefined(typeof(GemstoneShape), Shape)) Invalid(nameof(Shape));
        if (!Enum.IsDefined(typeof(GemstoneCut), Cut)) Invalid(nameof(Cut));
        if (Notes is { Length: > 4000 } || MaterialPresetId is { Length: > 160 }) Invalid(nameof(Notes));
        if (Dimensions is null || CutParameters is null || CutParameters.Facets is null)
        {
            Invalid(nameof(Dimensions));
            return new GeometryValidationResult(issues);
        }
        try { _ = GemstoneDimensions.FromMillimeters(Dimensions.LengthMillimeters, Dimensions.WidthMillimeters, Dimensions.HeightMillimeters); }
        catch (DomainValidationException) { Invalid(nameof(Dimensions)); }
        if (issues.Count != 0) return new GeometryValidationResult(issues);
        var profile = GemstoneCutProfiles.For(Cut);

        void Range(double value, double min, double max, string field, string code)
        {
            if (!Guard.IsFiniteValue(value) || value < min || value > max)
                issues.Add(new GeometryValidationIssue(code,
                    $"{field} must be within [{min}, {max}] for a {Cut} cut.", GeometryValidationSeverity.Error, field));
        }

        Range(CutParameters.TablePercentage, profile.TablePercentageMin, profile.TablePercentageMax, nameof(CutParameters.TablePercentage), "gemstone.cut.table_out_of_range");
        Range(CutParameters.CrownHeightPercentage, profile.CrownHeightPercentageMin, profile.CrownHeightPercentageMax, nameof(CutParameters.CrownHeightPercentage), "gemstone.cut.crown_height_out_of_range");
        Range(CutParameters.CrownAngleDegrees, profile.CrownAngleDegreesMin, profile.CrownAngleDegreesMax, nameof(CutParameters.CrownAngleDegrees), "gemstone.cut.crown_angle_out_of_range");
        Range(CutParameters.PavilionDepthPercentage, profile.PavilionDepthPercentageMin, profile.PavilionDepthPercentageMax, nameof(CutParameters.PavilionDepthPercentage), "gemstone.cut.pavilion_depth_out_of_range");
        Range(CutParameters.PavilionAngleDegrees, profile.PavilionAngleDegreesMin, profile.PavilionAngleDegreesMax, nameof(CutParameters.PavilionAngleDegrees), "gemstone.cut.pavilion_angle_out_of_range");
        Range(CutParameters.GirdleThicknessPercentage, profile.GirdleThicknessPercentageMin, profile.GirdleThicknessPercentageMax, nameof(CutParameters.GirdleThicknessPercentage), "gemstone.cut.girdle_out_of_range");
        Range(CutParameters.CuletPercentage, profile.CuletPercentageMin, profile.CuletPercentageMax, nameof(CutParameters.CuletPercentage), "gemstone.cut.culet_out_of_range");

        if (!Guard.IsFiniteValue(CutParameters.TotalDepthPercentage) || CutParameters.TotalDepthPercentage < profile.TotalDepthPercentageMin || CutParameters.TotalDepthPercentage > profile.TotalDepthPercentageMax)
            issues.Add(new GeometryValidationIssue("gemstone.cut.total_depth_out_of_range",
                $"Overall depth ({CutParameters.TotalDepthPercentage:0.#}%) must be within [{profile.TotalDepthPercentageMin}, {profile.TotalDepthPercentageMax}] for a {Cut} cut.",
                GeometryValidationSeverity.Error, nameof(CutParameters.TotalDepthPercentage)));

        // Round stones are circles — L/W must be 1 within tolerance.
        if (Shape == GemstoneShape.Round && Math.Abs(Dimensions.LengthMillimeters - Dimensions.WidthMillimeters) > Dimensions.LengthMillimeters * 0.001d)
            issues.Add(new GeometryValidationIssue("gemstone.shape.round_not_square",
                "A round gemstone requires equal length and width.", GeometryValidationSeverity.Error, nameof(Dimensions)));

        // Square preferred shapes clamped at creation, but validation must catch hostile inputs too.
        if (Shape is GemstoneShape.Princess or GemstoneShape.Asscher && Math.Abs(Dimensions.LengthMillimeters - Dimensions.WidthMillimeters) > Dimensions.LengthMillimeters * 0.05d)
            issues.Add(new GeometryValidationIssue("gemstone.shape.square_expected",
                "Princess and Asscher stones are expected to be square (within 5%).", GeometryValidationSeverity.Warning, nameof(Dimensions)));

        if (Dimensions.LengthToWidthRatio > profile.LengthToWidthRatioMax || Dimensions.LengthToWidthRatio < profile.LengthToWidthRatioMin)
            issues.Add(new GeometryValidationIssue("gemstone.shape.ratio_out_of_range",
                $"Length-to-width ratio ({Dimensions.LengthToWidthRatio:0.##}) must be within [{profile.LengthToWidthRatioMin}, {profile.LengthToWidthRatioMax}] for a {Cut} cut.",
                GeometryValidationSeverity.Error, nameof(Dimensions)));

        // Height must roughly match the declared cut envelope vs girdle size — catches absurd H values.
        var girdle = Dimensions.AverageGirdleDiameterMillimeters;
        var expectedHeight = girdle * CutParameters.TotalDepthPercentage / 100d;
        if (Math.Abs(Dimensions.HeightMillimeters - expectedHeight) > girdle * 0.35d)
            issues.Add(new GeometryValidationIssue("gemstone.dimensions.height_mismatch",
                $"Height ({Dimensions.HeightMillimeters:0.###} mm) diverges from the depth implied by the cut parameters ({expectedHeight:0.###} mm). The height will be derived from the cut during geometry generation; edit cut parameters instead of the height field.",
                GeometryValidationSeverity.Warning, nameof(Dimensions.HeightMillimeters)));

        // Facet-count relationships for the brilliant families.
        var f = CutParameters.Facets;
        if (Cut is GemstoneCut.RoundBrilliant or GemstoneCut.MixedCut)
        {
            if (f.MainFacetCount <= 0 || f.MainFacetCount > 32 || f.MainFacetCount % 4 != 0)
                issues.Add(new GeometryValidationIssue("gemstone.facets.main_invalid",
                    "Brilliant main-facet count must be a multiple of 4 within (0, 32].", GeometryValidationSeverity.Error, nameof(f.MainFacetCount)));
            if (f.StarFacetCount != 0 && f.StarFacetCount != f.MainFacetCount)
                issues.Add(new GeometryValidationIssue("gemstone.facets.star_mismatch",
                    "Star facets must equal the main-facet count (or 0).", GeometryValidationSeverity.Error, nameof(f.StarFacetCount)));
            if (f.BezelFacetCount != 0 && f.BezelFacetCount != f.MainFacetCount)
                issues.Add(new GeometryValidationIssue("gemstone.facets.bezel_mismatch",
                    "Bezel facets must equal the main-facet count (or 0).", GeometryValidationSeverity.Error, nameof(f.BezelFacetCount)));
            if (f.UpperGirdleFacetCount != 0 && f.UpperGirdleFacetCount != 2 * f.MainFacetCount)
                issues.Add(new GeometryValidationIssue("gemstone.facets.upper_girdle_mismatch",
                    "Upper-girdle facets must equal twice the main-facet count (or 0).", GeometryValidationSeverity.Error, nameof(f.UpperGirdleFacetCount)));
            if (f.LowerGirdleFacetCount != 0 && f.LowerGirdleFacetCount != 2 * f.MainFacetCount)
                issues.Add(new GeometryValidationIssue("gemstone.facets.lower_girdle_mismatch",
                    "Lower-girdle facets must equal twice the main-facet count (or 0).", GeometryValidationSeverity.Error, nameof(f.LowerGirdleFacetCount)));
        }
        foreach (var (count, label) in new[]
        {
            (f.MainFacetCount, "Main"), (f.StarFacetCount, "Star"), (f.BezelFacetCount, "Bezel"),
            (f.UpperGirdleFacetCount, "Upper-girdle"), (f.LowerGirdleFacetCount, "Lower-girdle"), (f.CuletFacetCount, "Culet")
        })
        {
            if (count < 0 || count > 48)
                issues.Add(new GeometryValidationIssue("gemstone.facets.count_out_of_range",
                    $"{label} facet count must be within [0, 48].", GeometryValidationSeverity.Error, label));
        }

        // Custom outline structural checks (geometry regenerates per cut — outline itself stays user-controlled).
        if (Shape == GemstoneShape.Custom)
        {
            if (CustomOutline is null || CustomOutline.Count < 3)
                issues.Add(new GeometryValidationIssue("gemstone.custom.outline_missing",
                    "The Custom shape requires an outline with at least three points.", GeometryValidationSeverity.Error, nameof(CustomOutline)));
            else
            {
                try { _ = GemstoneOutline.ValidateCustom(CustomOutline); }
                catch (DomainValidationException ex)
                {
                    issues.Add(new GeometryValidationIssue("gemstone.custom.outline_invalid", ex.Message, GeometryValidationSeverity.Error, nameof(CustomOutline)));
                }
            }
        }

        // Physically impossible combination sweep (belt & braces on top of the envelopes).
        if (CutParameters.PavilionDepthPercentage + CutParameters.CrownHeightPercentage + CutParameters.GirdleThicknessPercentage >= 100d - 1e-6d)
            issues.Add(new GeometryValidationIssue("gemstone.cut.impossible_depth",
                "Pavilion depth + crown height + girdle thickness must be strictly below 100% of the girdle diameter.", GeometryValidationSeverity.Error, nameof(CutParameters)));

        return new GeometryValidationResult(issues);
    }

    /// <summary>Total depth (crown + girdle + pavilion) derived from the cut envelope — this is the generation height.</summary>
    public double DerivedHeightMillimeters => Dimensions.AverageGirdleDiameterMillimeters * CutParameters.TotalDepthPercentage / 100d;

    public GemstoneDefinition With(GemstoneCutParameters cutParameters) =>
        this with { CutParameters = cutParameters };

    public GemstoneDefinition With(GemstoneDimensions dimensions) =>
        this with { Dimensions = dimensions };
}
