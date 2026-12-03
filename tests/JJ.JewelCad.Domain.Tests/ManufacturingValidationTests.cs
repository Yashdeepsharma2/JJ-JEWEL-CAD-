using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Manufacturing;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

/// <summary>
/// Tests for the Phase 15 manufacturing validation engine.
///
/// These exercise the claims the phase makes rather than the plumbing: that a check which could not run never reads as a pass,
/// that geometry validity and rule compliance stay separate, that every shipped profile is guidance, and that a mass figure
/// names its basis.
/// </summary>
public sealed class ManufacturingValidationTests
{
    private static readonly DateTimeOffset Moment = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static ManufacturingRule WallRule(double minimum) => new(
        "wall.minimum", 1, "Minimum wall thickness", "wall.minimumMillimeters", minimum, null,
        ValidationSeverity.Error, ValidationCategory.WallThickness,
        "Thicken the wall.", source: "test");

    private static ManufacturingProfile Profile(params ManufacturingRule[] rules) => new(
        "test.profile", "Test profile", 1, ProfileAuthority.ApplicationDefault,
        ManufacturingWorkflow.Casting, "ring", rules, "test", Moment);

    // ---------------------------------------------------------------- severity and measurement

    [Fact]
    public void Severity_ascends_from_passed_to_error()
    {
        // "No errors" is computed by comparison in some callers and by filtering in others. A Passed that ranked highest would
        // make an error list look empty in one of them.
        Assert.True(ValidationSeverity.Passed < ValidationSeverity.Information);
        Assert.True(ValidationSeverity.Information < ValidationSeverity.Warning);
        Assert.True(ValidationSeverity.Warning < ValidationSeverity.Error);
    }

    [Theory]
    [InlineData(0.8, 0.5, null, true)]     // at the minimum is inside
    [InlineData(0.8, 0.8, null, true)]
    [InlineData(0.79, 0.5, null, false)]
    [InlineData(1.2, null, 1.0, false)]
    [InlineData(1.0, null, 1.0, true)]
    public void Measurement_is_within_range(double measured, double? minimum, double? maximum, bool expected)
    {
        var measurement = ValidationMeasurement.Against("wall", measured, minimum, maximum, "mm");
        Assert.Equal(expected, measurement.IsWithinRange);
    }

    [Fact]
    public void Measurement_excess_names_how_far_outside_the_limit()
    {
        var measurement = ValidationMeasurement.Against("wall", 0.18, 0.30, null, "mm");
        Assert.False(measurement.IsWithinRange);
        Assert.Equal(0.12, measurement.Excess, 6);
    }

    [Fact]
    public void Measurement_describe_includes_the_expected_range()
    {
        var text = ValidationMeasurement.Against("Wall thickness", 0.18, 0.30, null, "mm").Describe();
        Assert.Contains("0.18", text);
        Assert.Contains("minimum 0.3", text);
    }

    // ---------------------------------------------------------------- a rule that cannot run is never a pass

    [Fact]
    public void Rule_with_no_measurement_reports_a_coverage_gap_not_a_pass()
    {
        var subject = new InspectionSubject("ring-1", "ring");
        var finding = WallRule(0.8).Evaluate(subject);

        Assert.Equal(ValidationSeverity.Information, finding.Severity);
        Assert.Equal(ValidationCategory.AnalysisCoverage, finding.Category);
        Assert.Contains("not a pass", finding.Message);
        // The coverage rule id must be distinguishable from the rule's own id, or a report cannot tell them apart.
        Assert.NotEqual(finding.RuleId, "wall.minimum");
        Assert.StartsWith("coverage.", finding.RuleId);
    }

    [Fact]
    public void Rule_passes_when_the_measurement_is_inside_the_range()
    {
        var subject = new InspectionSubject("ring-1", "ring").Measure("wall.minimumMillimeters", 1.1);
        var finding = WallRule(0.8).Evaluate(subject);

        Assert.Equal(ValidationSeverity.Passed, finding.Severity);
        Assert.Equal("wall.minimum", finding.RuleId);
    }

    [Fact]
    public void Rule_fails_at_the_configured_severity()
    {
        var subject = new InspectionSubject("ring-1", "ring").Measure("wall.minimumMillimeters", 0.4);
        var finding = WallRule(0.8).Evaluate(subject);

        Assert.Equal(ValidationSeverity.Error, finding.Severity);
        Assert.Equal(0.4, finding.Measurement!.Measured);
        Assert.Equal(0.8, finding.Measurement.Minimum);
        Assert.Equal("Thicken the wall.", finding.CorrectiveGuidance);
    }

    [Fact]
    public void A_violated_rule_cannot_be_declared_passed()
    {
        Assert.Throws<DomainValidationException>(() => new ManufacturingRule(
            "bad", 1, "Bad", "x", 0.5, null, ValidationSeverity.Passed,
            ValidationCategory.WallThickness, "guidance"));
    }

    [Fact]
    public void A_rule_needs_at_least_one_bound()
    {
        Assert.Throws<DomainValidationException>(() => new ManufacturingRule(
            "bad", 1, "Bad", "x", null, null, ValidationSeverity.Error,
            ValidationCategory.WallThickness, "guidance"));
    }

    [Fact]
    public void A_rule_range_must_admit_something()
    {
        Assert.Throws<DomainValidationException>(() => new ManufacturingRule(
            "bad", 1, "Bad", "x", 1.0, 1.0, ValidationSeverity.Error,
            ValidationCategory.WallThickness, "guidance"));
    }

    [Fact]
    public void A_rule_cannot_be_version_zero()
    {
        // Version 0 would mean "unversioned", and an unversioned rule cannot be reproduced from a report.
        Assert.Throws<DomainValidationException>(() => new ManufacturingRule(
            "bad", 0, "Bad", "x", 0.5, null, ValidationSeverity.Error,
            ValidationCategory.WallThickness, "guidance"));
    }

    [Fact]
    public void A_rule_cannot_apply_to_a_misspelt_category()
    {
        // A misspelt category would make the rule apply to nothing, which reads as a passing check.
        Assert.Throws<DomainValidationException>(() => new ManufacturingRule(
            "bad", 1, "Bad", "x", 0.5, null, ValidationSeverity.Error,
            ValidationCategory.WallThickness, "guidance", appliesTo: new[] { "rng" }));
    }

    [Fact]
    public void Rule_category_matching_is_case_insensitive_and_honours_any()
    {
        var ringRule = new ManufacturingRule("a", 1, "A", "x", 0.5, null, ValidationSeverity.Error,
            ValidationCategory.WallThickness, "g", appliesTo: new[] { "Ring" });
        Assert.True(ringRule.AppliesToCategory("ring"));
        Assert.True(ringRule.AppliesToCategory("RING"));
        Assert.False(ringRule.AppliesToCategory("pendant"));

        var anyRule = new ManufacturingRule("b", 1, "B", "x", 0.5, null, ValidationSeverity.Error,
            ValidationCategory.WallThickness, "g");
        Assert.True(anyRule.AppliesToCategory("pendant"));
        Assert.True(anyRule.AppliesToCategory("bangle"));
    }

    // ---------------------------------------------------------------- the verdict distinguishes four claims

    [Fact]
    public void Invalid_geometry_forces_not_manufacturable_even_when_every_rule_passes()
    {
        var subject = new InspectionSubject("bad", "ring").Measure("wall.minimumMillimeters", 2.0);
        subject.MarkInvalid(new ValidationFinding(
            "geometry.open_edges", 1, ValidationSeverity.Error, ValidationCategory.GeometryIntegrity,
            "Open edges", "The body is open.", target: null, ruleSource: "test"));

        var report = ManufacturingValidationEngine.Validate(subject, Profile(WallRule(0.8)), Moment, "test");

        Assert.Equal(ManufacturingVerdict.NotManufacturable, report.Verdict);
        Assert.False(report.GeometryIsValid);
    }

    [Fact]
    public void A_rule_violation_on_valid_geometry_is_reported_as_rules_violated()
    {
        var subject = new InspectionSubject("thin", "ring").Measure("wall.minimumMillimeters", 0.3);
        var report = ManufacturingValidationEngine.Validate(subject, Profile(WallRule(0.8)), Moment, "test");

        Assert.True(report.GeometryIsValid);
        Assert.Equal(ManufacturingVerdict.GeometricallyValidRulesViolated, report.Verdict);
        Assert.Equal(1, report.ErrorCount);
    }

    [Fact]
    public void A_clean_run_with_a_coverage_gap_is_not_reported_as_fully_satisfying()
    {
        // The rule reads a measurement the subject does not have, so it becomes a coverage gap while nothing fails.
        var subject = new InspectionSubject("partial", "ring");
        var report = ManufacturingValidationEngine.Validate(subject, Profile(WallRule(0.8)), Moment, "test");

        Assert.Equal(1, report.CoverageGapCount);
        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(ManufacturingVerdict.SatisfiesProfiledRulesWithGaps, report.Verdict);
        Assert.Contains("incomplete", report.VerdictExplanation);
    }

    [Fact]
    public void A_fully_evaluated_clean_run_satisfies_the_profiled_rules()
    {
        var subject = new InspectionSubject("ok", "ring").Measure("wall.minimumMillimeters", 1.4);
        var report = ManufacturingValidationEngine.Validate(subject, Profile(WallRule(0.8)), Moment, "test");

        Assert.Equal(ManufacturingVerdict.SatisfiesProfiledRules, report.Verdict);
        Assert.Equal(0, report.CoverageGapCount);
        // Even the cleanest verdict must say what it is not.
        Assert.Contains("not a casting", report.VerdictExplanation);
    }

    [Fact]
    public void No_profile_is_reported_as_no_profile_rather_than_as_a_pass()
    {
        var subject = new InspectionSubject("x", "ring").Measure("wall.minimumMillimeters", 5.0);
        var report = ManufacturingValidationEngine.Validate(subject, profile: null, Moment, "test");

        Assert.Contains(report.Findings, finding => finding.RuleId == "profile.none");
        Assert.Equal(ManufacturingVerdict.SatisfiesProfiledRules, report.Verdict);
    }

    [Fact]
    public void A_profile_with_no_rules_for_the_category_is_a_coverage_warning()
    {
        // An "any" rule runs regardless of category, so a pendant against a ring profile is not the case that matters.
        // The case that matters is a rule set written only for rings being applied to a pendant: nothing was checked.
        var ringOnly = new ManufacturingRule(
            "wall.minimum", 1, "Minimum wall", "wall.minimumMillimeters", 0.8, null,
            ValidationSeverity.Error, ValidationCategory.WallThickness, "Thicken the wall.",
            source: "test", appliesTo: new[] { "ring" });

        var report = ManufacturingValidationEngine.Validate(
            new InspectionSubject("pendant-1", "pendant"), Profile(ringOnly), Moment, "test");

        Assert.Contains(report.Findings, finding => finding.RuleId == "profile.no_rules");
        // And crucially, no wall rule was evaluated, so there is no Passed finding pretending it was.
        Assert.DoesNotContain(report.Findings, finding => finding.RuleId == "wall.minimum");
    }

    [Fact]
    public void An_any_category_rule_runs_for_every_category()
    {
        var report = ManufacturingValidationEngine.Validate(
            new InspectionSubject("pendant-1", "pendant").Measure("wall.minimumMillimeters", 1.0),
            Profile(WallRule(0.8)), Moment, "test");

        Assert.DoesNotContain(report.Findings, finding => finding.RuleId == "profile.no_rules");
        Assert.Contains(report.Findings, finding => finding.RuleId == "wall.minimum");
    }

    [Fact]
    public void An_out_of_date_profile_is_still_applied_but_says_so()
    {
        var profile = new ManufacturingProfile(
            "old", "Old profile", 1, ProfileAuthority.ApplicationDefault, ManufacturingWorkflow.Casting, "ring",
            new[] { WallRule(0.8) }, "test", new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero));

        var subject = new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.0);
        var report = ManufacturingValidationEngine.Validate(subject, profile, Moment, "test");

        Assert.Contains(report.Findings, finding => finding.RuleId == "profile.not_current");
        Assert.Contains(report.Findings, finding => finding.RuleId == "wall.minimum");
    }

    // ---------------------------------------------------------------- reproducibility

    [Fact]
    public void Two_runs_of_the_same_input_produce_the_same_reproducibility_key()
    {
        var profile = Profile(WallRule(0.8));
        var first = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.1), profile, Moment, "test");
        var second = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.1), profile, Moment, "test");

        Assert.Equal(first.ReproducibilityKey, second.ReproducibilityKey);
        Assert.Equal(first.ReproducibilityDigest, second.ReproducibilityDigest);
    }

    [Fact]
    public void A_changed_measurement_changes_the_reproducibility_key()
    {
        var profile = Profile(WallRule(0.8));
        var first = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.1), profile, Moment, "test");
        var second = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.2), profile, Moment, "test");

        Assert.NotEqual(first.ReproducibilityKey, second.ReproducibilityKey);
    }

    [Fact]
    public void A_changed_rule_version_changes_the_profile_provenance_key()
    {
        var v1 = Profile(new ManufacturingRule("wall.minimum", 1, "Wall", "wall.minimumMillimeters", 0.8, null,
            ValidationSeverity.Error, ValidationCategory.WallThickness, "g"));
        var v2 = Profile(new ManufacturingRule("wall.minimum", 2, "Wall", "wall.minimumMillimeters", 0.8, null,
            ValidationSeverity.Error, ValidationCategory.WallThickness, "g"));

        Assert.NotEqual(v1.ProvenanceKey, v2.ProvenanceKey);
    }

    [Fact]
    public void Profile_provenance_key_does_not_depend_on_rule_declaration_order()
    {
        var a = Profile(WallRule(0.8), new ManufacturingRule("clearance.stone", 1, "Clearance", "clearance.stoneMillimeters",
            0.15, null, ValidationSeverity.Error, ValidationCategory.Clearance, "g"));
        var b = Profile(
            new ManufacturingRule("clearance.stone", 1, "Clearance", "clearance.stoneMillimeters",
                0.15, null, ValidationSeverity.Error, ValidationCategory.Clearance, "g"),
            WallRule(0.8));

        Assert.Equal(a.ProvenanceKey, b.ProvenanceKey);
    }

    [Fact]
    public void A_duplicate_rule_id_is_refused()
    {
        // Two limits under one identity would make a finding citing that id ambiguous about which limit applied.
        Assert.Throws<DomainValidationException>(() => Profile(WallRule(0.8), WallRule(0.5)));
    }

    [Fact]
    public void The_report_records_the_parameters_used()
    {
        var subject = new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.1);
        var report = ManufacturingValidationEngine.Validate(subject, Profile(WallRule(0.8)), Moment, "test");

        Assert.Equal("1.1", report.Parameters["measured:wall.minimumMillimeters"]);
        Assert.Equal("test.profile", report.Parameters["profile.id"]);
        Assert.Contains("v1", report.Parameters["rule:wall.minimum"]);
    }

    // ---------------------------------------------------------------- comparison

    [Fact]
    public void A_correction_that_fixes_a_violation_is_reported_as_improved()
    {
        var profile = Profile(WallRule(0.8));
        var before = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 0.4), profile, Moment, "test");
        var after = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.1), profile, Moment, "test");

        var comparison = ManufacturingValidationEngine.Compare(before, after);
        Assert.True(comparison.Improved);
        Assert.False(comparison.Regressed);
        Assert.Single(comparison.Resolved);
    }

    [Fact]
    public void A_correction_that_breaks_a_rule_is_reported_as_regressed()
    {
        var profile = Profile(WallRule(0.8));
        var before = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.1), profile, Moment, "test");
        var after = ManufacturingValidationEngine.Validate(
            new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 0.4), profile, Moment, "test");

        var comparison = ManufacturingValidationEngine.Compare(before, after);
        Assert.True(comparison.Regressed);
        Assert.Single(comparison.Introduced);
    }

    [Fact]
    public void Two_identical_runs_compare_as_unchanged()
    {
        var profile = Profile(WallRule(0.8));
        var subject = new InspectionSubject("ring", "ring").Measure("wall.minimumMillimeters", 1.1);
        var before = ManufacturingValidationEngine.Validate(subject, profile, Moment, "test");
        var after = ManufacturingValidationEngine.Validate(subject, profile, Moment, "test");

        Assert.True(ManufacturingValidationEngine.Compare(before, after).IsUnchanged);
    }

    // ---------------------------------------------------------------- the disclaimer is not optional

    [Fact]
    public void Every_report_carries_a_disclaimer_that_disclaims_manufacturing_certification()
    {
        Assert.Contains("not a manufacturing certification", ManufacturingReport.Disclaimer);
        Assert.Contains("does not guarantee", ManufacturingReport.Disclaimer);
        Assert.Contains("qualified jeweller", ManufacturingReport.Disclaimer);
    }

    // ---------------------------------------------------------------- shipped profiles are guidance

    [Fact]
    public void Every_shipped_profile_is_application_default_and_guidance_only()
    {
        Assert.NotEmpty(StandardProfiles.All);
        foreach (var profile in StandardProfiles.All)
        {
            Assert.Equal(ProfileAuthority.ApplicationDefault, profile.Authority);
            Assert.True(profile.PassesAsGuidanceOnly);
            Assert.Contains("not", profile.AuthorityStatement);
            Assert.Contains("standard", profile.AuthorityStatement);
        }
    }

    [Fact]
    public void A_default_profile_cannot_be_told_it_is_not_guidance()
    {
        var profile = new ManufacturingProfile(
            "x", "X", 1, ProfileAuthority.ApplicationDefault, ManufacturingWorkflow.Casting, "ring",
            new[] { WallRule(0.8) }, "test", Moment, passesAsGuidanceOnly: false);

        Assert.True(profile.PassesAsGuidanceOnly);
    }

    [Fact]
    public void Every_shipped_profile_checks_geometry_integrity()
    {
        // A profile without integrity rules could return a clean result for a body that is not even closed.
        foreach (var profile in StandardProfiles.All)
        {
            Assert.Contains(profile.Rules, rule => rule.Category == ValidationCategory.GeometryIntegrity);
        }
    }

    [Fact]
    public void Shipped_profiles_use_stable_rule_identifiers()
    {
        var identifiers = StandardProfiles.All
            .SelectMany(profile => profile.Rules)
            .Select(rule => rule.Id)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.Contains("wall.minimum", identifiers);
        Assert.Contains("geometry.open_edges", identifiers);
        Assert.Contains("clearance.stone", identifiers);
    }

    // ---------------------------------------------------------------- materials

    [Fact]
    public void Every_shipped_material_is_a_nominal_reference()
    {
        // No supplier data was supplied to this repository, so claiming a certificate would invent one.
        foreach (var material in StandardMaterials.All)
        {
            Assert.Equal(MaterialValueConfidence.NominalReference, material.Confidence);
        }
    }

    [Fact]
    public void A_certified_density_must_name_its_source()
    {
        Assert.Throws<DomainValidationException>(() => new JewelleryMaterial(
            "x", "X", PreciousMetalFamily.Gold, 15.5d, MaterialValueConfidence.SupplierCertified,
            source: null, karat: 18, colourVariant: "yellow"));
    }

    [Fact]
    public void A_gold_alloy_must_state_karat_and_colour()
    {
        Assert.Throws<DomainValidationException>(() => new JewelleryMaterial(
            "x", "X", PreciousMetalFamily.Gold, 15.5d, MaterialValueConfidence.NominalReference,
            source: "test", karat: 0, colourVariant: "yellow"));
        Assert.Throws<DomainValidationException>(() => new JewelleryMaterial(
            "x", "X", PreciousMetalFamily.Gold, 15.5d, MaterialValueConfidence.NominalReference,
            source: "test", karat: 18, colourVariant: null));
    }

    [Fact]
    public void Only_gold_carries_a_karat()
    {
        Assert.Throws<DomainValidationException>(() => new JewelleryMaterial(
            "x", "X", PreciousMetalFamily.Silver, 10.36d, MaterialValueConfidence.NominalReference,
            source: "test", karat: 14));
    }

    [Theory]
    [InlineData(0.01932)]  // a decimal slip: g/mm3 entered as g/cm3
    [InlineData(193.2)]
    [InlineData(0)]
    public void An_implausible_density_is_refused(double density)
    {
        Assert.Throws<DomainValidationException>(() => new JewelleryMaterial(
            "x", "X", PreciousMetalFamily.Gold, density, MaterialValueConfidence.NominalReference,
            source: "test", karat: 18, colourVariant: "yellow"));
    }

    [Fact]
    public void Mass_uses_the_documented_unit_conversion()
    {
        var material = StandardMaterials.All.First(m => m.Id == StandardMaterials.YellowGold18Id);
        // 1000 mm3 = 1 cm3, so the mass is exactly the density in grams.
        Assert.Equal(material.DensityGramsPerCubicCentimeter, material.MassGramsForVolumeCubicMillimeters(1000d), 9);
        Assert.Equal(material.DensityGramsPerCubicCentimeter / 2d,
            material.MassGramsForVolumeCubicMillimeters(500d), 9);
    }

    [Fact]
    public void A_missing_material_is_refused_rather_than_substituted()
    {
        var catalogue = StandardMaterials.CreateCatalogue();
        Assert.False(catalogue.TryResolve("jj.metal.unobtainium", out var material, out var error));
        Assert.Null(material);
        Assert.Contains("not in this catalogue", error);
    }

    [Fact]
    public void White_gold_is_less_dense_than_yellow_gold_of_the_same_karat()
    {
        // The fact most often got wrong: white gold is alloyed with lighter metals.
        var yellow = StandardMaterials.All.First(m => m.Id == StandardMaterials.YellowGold18Id);
        var white = StandardMaterials.All.First(m => m.Id == StandardMaterials.WhiteGold18Id);
        Assert.True(white.DensityGramsPerCubicCentimeter < yellow.DensityGramsPerCubicCentimeter);
    }

    // ---------------------------------------------------------------- weight

    [Fact]
    public void A_computed_mass_must_name_its_material()
    {
        Assert.Throws<DomainValidationException>(() => new MassEstimate(
            5d, WeightBasis.ModelGeometry, materialId: null, "mass"));
    }

    [Fact]
    public void A_model_mass_is_labelled_as_an_estimate_rather_than_a_weight()
    {
        var material = StandardMaterials.All.First(m => m.Id == StandardMaterials.Silver925Id);
        var estimate = WeightEstimator.EstimateComponent("shank", 250d, material);
        Assert.Equal(WeightBasis.ModelGeometry, estimate.Basis);
        Assert.Contains("Not a weighed weight", estimate.BasisStatement);
    }

    [Fact]
    public void A_zero_allowance_produces_no_production_estimate()
    {
        // Producing an identical figure would suggest an allowance was applied when none was.
        Assert.Null(WeightEstimator.EstimateProduction(10d, "m", ProductionAllowance.None));
    }

    [Fact]
    public void A_configured_allowance_increases_the_production_figure()
    {
        var allowance = new ProductionAllowance(sprueAndButtonFraction: 0.2d, castingLossFraction: 0.05d);
        var estimate = WeightEstimator.EstimateProduction(10d, "m", allowance);
        Assert.NotNull(estimate);
        Assert.Equal(12.5d, estimate!.Grams, 9);
    }

    [Fact]
    public void An_unknown_gemstone_weight_makes_the_model_total_unknown_rather_than_zero()
    {
        // A total that silently treats a 2 ct stone as weightless under-quotes the piece by the price of the stone.
        var material = StandardMaterials.All.First(m => m.Id == StandardMaterials.YellowGold18Id);
        var estimation = WeightEstimator.Assemble(
            new[] { ("shank", 250d) }, material, gemstone: null, allowance: null);
        Assert.Null(estimation.TotalModelGrams);
        Assert.Null(estimation.GemstoneGrams);
    }

    [Fact]
    public void A_measured_weight_is_compared_against_the_model_estimate()
    {
        var material = StandardMaterials.All.First(m => m.Id == StandardMaterials.YellowGold18Id);
        var model = material.MassGramsForVolumeCubicMillimeters(250d);
        var estimation = WeightEstimator.Assemble(
            new[] { ("shank", 250d) }, material, gemstone: null, allowance: null,
            measured: WeightEstimator.RecordMeasured(model * 1.02d));

        var finding = WeightEstimator.CompareMeasured(estimation, 0.05d);
        Assert.NotNull(finding);
        Assert.Equal(ValidationSeverity.Passed, finding!.Severity);
    }

    [Fact]
    public void A_measured_weight_outside_tolerance_warns_without_diagnosing()
    {
        var material = StandardMaterials.All.First(m => m.Id == StandardMaterials.YellowGold18Id);
        var model = material.MassGramsForVolumeCubicMillimeters(250d);
        var estimation = WeightEstimator.Assemble(
            new[] { ("shank", 250d) }, material, gemstone: null, allowance: null,
            measured: WeightEstimator.RecordMeasured(model * 1.5d));

        var finding = WeightEstimator.CompareMeasured(estimation, 0.05d);
        Assert.NotNull(finding);
        Assert.Equal(ValidationSeverity.Warning, finding!.Severity);
        // It may be a casting defect, a wrong material, or a different body; the engine must not pick one.
        Assert.Contains("Identify the cause", finding.CorrectiveGuidance);
    }

    [Fact]
    public void An_absurd_component_volume_is_refused_as_a_units_error()
    {
        var material = StandardMaterials.All[0];
        Assert.Throws<DomainValidationException>(() =>
            WeightEstimator.EstimateComponent("shank", 5_000_000d, material));
    }

    // ---------------------------------------------------------------- geometry integrity

    [Fact]
    public void A_closed_cube_is_reported_as_sound()
    {
        var integrity = GeometryIntegrityInspector.Inspect(TestMeshes.Cube(10d));
        Assert.True(integrity.IsClosedManifold);
        Assert.True(integrity.IsOutwardWound);
        Assert.Equal(0, integrity.OpenEdgeCount);
        Assert.Equal(0, integrity.NonManifoldEdgeCount);
        Assert.Equal(0, integrity.DegenerateTriangleCount);
        // A 10 mm cube is 1000 mm3.
        Assert.Equal(1000d, integrity.VolumeCubicMillimeters, 6);
    }

    [Fact]
    public void An_open_body_is_reported_and_marked_invalid()
    {
        var integrity = GeometryIntegrityInspector.Inspect(TestMeshes.CubeWithoutOneFace(10d));
        Assert.False(integrity.IsClosedManifold);
        Assert.True(integrity.OpenEdgeCount > 0);

        var subject = new InspectionSubject("open", "ring");
        GeometryIntegrityInspector.Apply(subject, integrity);
        Assert.False(subject.GeometryIsValid);
    }

    [Fact]
    public void An_inward_wound_body_is_reported()
    {
        var integrity = GeometryIntegrityInspector.Inspect(TestMeshes.InvertedCube(10d));
        Assert.False(integrity.IsOutwardWound);
        Assert.True(integrity.VolumeCubicMillimeters < 0d);

        var findings = GeometryIntegrityInspector.ToFindings(integrity);
        Assert.Contains(findings, finding => finding.RuleId == "geometry.inward_wound");
    }

    [Fact]
    public void Adjacent_faces_are_not_counted_as_self_intersections()
    {
        // Every face of a closed cube touches four neighbours. Counting those would fail every valid body.
        var integrity = GeometryIntegrityInspector.Inspect(TestMeshes.Cube(10d));
        Assert.Equal(0, integrity.SelfIntersectionCount);
    }

    [Fact]
    public void A_degenerate_face_is_counted()
    {
        var mesh = TestMeshes.CubeWithDegenerateFace(10d);
        var integrity = GeometryIntegrityInspector.Inspect(mesh);
        Assert.Equal(1, integrity.DegenerateTriangleCount);
    }

    // ---------------------------------------------------------------- walls

    [Fact]
    public void A_cylinder_shell_wall_is_measured_to_the_known_thickness()
    {
        // A ring band is a cylinder shell, and its wall is (outer - inner) exactly. If the analyser cannot recover that from a
        // tessellated shell, it cannot be trusted on a real ring.
        var mesh = TestMeshes.CylinderShell(outerRadius: 10d, innerRadius: 8.5d, height: 4d, segments: 96);
        var analysis = WallThicknessAnalyser.Analyse(mesh, thresholdMillimeters: 2d, samplesPerSquareMillimeter: 0.15d);

        Assert.True(analysis.Samples.Count > 0);

        // The measured minimum is 1.499196 on this body, and it must never exceed 1.5. An over-read is the dangerous
        // direction: it lets a wall measure thicker than it is and pass a minimum-thickness rule it should fail. The
        // shortfall of 0.0008 mm is the inscribed inner polygon - the tessellated wall is genuinely that thin at the
        // facet mid-points - so the tolerance is one-sided: 2 % below is a real failure, above is not allowed at all.
        Assert.True(
            analysis.MinimumMillimeters >= 1.5d * 0.98d,
            $"recovered {analysis.MinimumMillimeters:0.000000} mm, under-read below 98 % of the 1.5 mm wall");
        Assert.True(
            analysis.MinimumMillimeters <= 1.5d + 1e-6d,
            $"recovered {analysis.MinimumMillimeters:0.000000} mm, which exceeds the true 1.5 mm wall: an over-read " +
            "would let a thin wall pass");
    }

    [Fact]
    public void A_wall_measurement_does_not_depend_on_the_body_height()
    {
        // Regression guard for a real defect. Samples were once cast along a blend of the face normal and the smoothed
        // vertex normal; on a flat cap that tilts the ray down the body, and the perpendicular correction against the
        // opposite flat face turned the long path into a small number. The reported wall then tracked the shell's HEIGHT:
        // 2 mm tall read 1.499196 mm while 4 mm tall read 0.999364 mm, with a 1.500 mm wall in both.
        //
        // Casting along the face's own normal gives the same figure at every height. If this test fails, the blend is back.
        var shortShell = WallThicknessAnalyser.Analyse(
            TestMeshes.CylinderShell(10d, 8.5d, height: 2d, segments: 96), 2d, 0.5d);
        var tallShell = WallThicknessAnalyser.Analyse(
            TestMeshes.CylinderShell(10d, 8.5d, height: 16d, segments: 96), 2d, 0.5d);

        Assert.Equal(shortShell.MinimumMillimeters, tallShell.MinimumMillimeters, 6);
    }

    [Fact]
    public void A_thinner_shell_measures_thinner()
    {
        var thick = WallThicknessAnalyser.Analyse(
            TestMeshes.CylinderShell(10d, 8.5d, 4d, 96), 2d, 0.15d);
        var thin = WallThicknessAnalyser.Analyse(
            TestMeshes.CylinderShell(10d, 9.7d, 4d, 96), 2d, 0.15d);

        Assert.True(thin.MinimumMillimeters < thick.MinimumMillimeters);
    }

    [Fact]
    public void Thickness_is_refused_on_an_open_body()
    {
        var mesh = TestMeshes.CubeWithoutOneFace(10d);
        var analysis = WallThicknessAnalyser.Analyse(mesh, 0.5d);

        Assert.False(analysis.IsReliable);
        Assert.Empty(analysis.Samples);
        Assert.Contains("not a closed manifold", analysis.ReliabilityNote);
        // The rules must not see a number they could pass on.
        Assert.Null(analysis.ReliableMinimum);
    }

    [Fact]
    public void A_coarse_analysis_hides_its_minimum_from_the_rules()
    {
        var analysis = new ThicknessAnalysis(
            ThicknessMethod.RayCastAlongInwardNormal,
            Array.Empty<ThicknessSample>(),
            Array.Empty<ThinRegion>(),
            minimumMillimeters: 0.2d, maximumMillimeters: 2d, thresholdMillimeters: 0.5d,
            isReliable: false, reliabilityNote: "too coarse");

        Assert.Null(analysis.ReliableMinimum);
        Assert.Equal(0.2d, analysis.MinimumMillimeters);
    }

    [Fact]
    public void Sampling_is_deterministic()
    {
        // Two runs must sample identically or the reproducibility digest is meaningless.
        var mesh = TestMeshes.CylinderShell(10d, 9d, 3d, 64);
        var first = WallThicknessAnalyser.Analyse(mesh, 1d);
        var second = WallThicknessAnalyser.Analyse(mesh, 1d);

        Assert.Equal(first.MinimumMillimeters, second.MinimumMillimeters, 12);
        Assert.Equal(first.SampleCount, second.SampleCount);
    }
}
