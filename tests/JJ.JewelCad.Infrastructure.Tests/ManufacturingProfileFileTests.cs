using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Manufacturing;
using JJ.JewelCad.Infrastructure.Manufacturing;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>
/// Round-trip and refusal tests for the profile file.
///
/// The rule this suite enforces: an exported profile must import back to an equivalent profile, and anything that cannot be
/// imported must say which field was wrong. A file format that silently accepts a wrong limit is worse than no file format,
/// because it lets someone share a rule set that means something different from what its author intended.
/// </summary>
public sealed class ManufacturingProfileFileTests
{
    private static readonly DateTimeOffset Moment = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static ManufacturingProfile Profile(params ManufacturingRule[] rules) => new(
        "workshop.ring.guidance",
        "Workshop ring guidance",
        3,
        ProfileAuthority.OrganizationApproved,
        ManufacturingWorkflow.Casting,
        "ring",
        rules.Length == 0 ? new[] { WallRule() } : rules,
        "A. Jeweller",
        Moment);

    private static ManufacturingRule WallRule(double minimum = 0.8) => new(
        "wall.minimum", 2, "Minimum wall thickness", "wall.minimumMillimeters", minimum, null,
        ValidationSeverity.Error, ValidationCategory.WallThickness,
        "Thicken the wall to at least the configured minimum.", unit: "mm", source: "workshop handbook");

    // ---------------------------------------------------------------- round trip

    [Fact]
    public void An_exported_profile_imports_back_to_an_equivalent_profile()
    {
        var original = Profile();
        var json = ManufacturingProfileFile.Export(original, Moment);

        Assert.True(ManufacturingProfileFile.TryImport(json, out var imported, out var problems), string.Join("; ", problems));
        Assert.NotNull(imported);

        Assert.Equal(original.Id, imported!.Id);
        Assert.Equal(original.Name, imported.Name);
        Assert.Equal(original.Version, imported.Version);
        Assert.Equal(original.Authority, imported.Authority);
        Assert.Equal(original.Workflow, imported.Workflow);
        Assert.Equal(original.Category, imported.Category);
        Assert.Equal(original.Author, imported.Author);
        Assert.Equal(original.EffectiveFrom, imported.EffectiveFrom);
        Assert.Single(imported.Rules);

        var rule = imported.Rules[0];
        Assert.Equal("wall.minimum", rule.Id);
        Assert.Equal(2, rule.Version);
        Assert.Equal(0.8d, rule.Minimum!.Value, 12);
        Assert.Equal(ValidationSeverity.Error, rule.SeverityWhenViolated);
        Assert.Equal(ValidationCategory.WallThickness, rule.Category);
        Assert.Equal("mm", rule.Unit);
        Assert.Equal("workshop handbook", rule.Source);
    }

    [Fact]
    public void The_round_trip_preserves_the_provenance_key()
    {
        // The provenance key is what makes a stored report reproducible against the profile it was run with. If an export
        // changed it, a report and the profile it cites would no longer agree.
        var original = Profile();
        var json = ManufacturingProfileFile.Export(original, Moment);
        Assert.True(ManufacturingProfileFile.TryImport(json, out var imported, out _));

        Assert.Equal(original.ProvenanceKey, imported!.ProvenanceKey);
    }

    [Fact]
    public void Rule_order_survives_the_round_trip()
    {
        var original = Profile(WallRule(), new ManufacturingRule(
            "clearance.stone", 1, "Stone clearance", "clearance.stoneMillimeters", 0.15, null,
            ValidationSeverity.Error, ValidationCategory.Clearance, "Increase the clearance."));

        var json = ManufacturingProfileFile.Export(original, Moment);
        Assert.True(ManufacturingProfileFile.TryImport(json, out var imported, out _));

        Assert.Equal(new[] { "wall.minimum", "clearance.stone" }, imported!.Rules.Select(rule => rule.Id));
    }

    [Fact]
    public void A_guidance_only_profile_stays_guidance_only_after_a_round_trip()
    {
        // This is the one property that must never be lost in serialisation: a profile that came back as authoritative
        // would let its limits be presented as a standard.
        var json = ManufacturingProfileFile.Export(Profile(), Moment);
        Assert.True(ManufacturingProfileFile.TryImport(json, out var imported, out _));
        Assert.True(imported!.PassesAsGuidanceOnly);
    }

    // ---------------------------------------------------------------- refusals name the field

    [Fact]
    public void A_newer_format_version_is_refused_rather_than_guessed_at()
    {
        var json = ManufacturingProfileFile.Export(Profile(), Moment)
            .Replace("\"formatVersion\": 1", "\"formatVersion\": 99");

        Assert.False(ManufacturingProfileFile.TryImport(json, out var imported, out var problems));
        Assert.Null(imported);
        Assert.Contains(problems, problem => problem.Contains("99"));
        Assert.Contains(problems, problem => problem.Contains("could apply the wrong limits"));
    }

    [Fact]
    public void A_file_of_another_kind_is_named_as_the_wrong_file()
    {
        var json = "{\"kind\":\"some-other-app.settings\",\"formatVersion\":1,\"profile\":{}}";

        Assert.False(ManufacturingProfileFile.TryImport(json, out _, out var problems));
        Assert.Contains(problems, problem => problem.Contains("not a JJ-JEWEL-CAD manufacturing profile"));
    }

    [Fact]
    public void Invalid_json_is_reported_as_such()
    {
        Assert.False(ManufacturingProfileFile.TryImport("{ not json", out _, out var problems));
        Assert.Contains(problems, problem => problem.Contains("not valid JSON"));
    }

    [Fact]
    public void An_empty_file_is_refused()
    {
        Assert.False(ManufacturingProfileFile.TryImport("   ", out _, out var problems));
        Assert.Contains(problems, problem => problem.Contains("empty"));
    }

    [Fact]
    public void A_rule_that_declares_itself_passed_when_violated_is_refused_with_the_field_named()
    {
        var json = ManufacturingProfileFile.Export(Profile(), Moment)
            .Replace("\"severityWhenViolated\": \"Error\"", "\"severityWhenViolated\": \"Passed\"");

        Assert.False(ManufacturingProfileFile.TryImport(json, out _, out var problems));
        Assert.Contains(problems, problem => problem.Contains("rules[0]") && problem.Contains("Passed"));
    }

    [Fact]
    public void An_unknown_enum_value_lists_what_was_accepted()
    {
        var json = ManufacturingProfileFile.Export(Profile(), Moment)
            .Replace("\"workflow\": \"Casting\"", "\"workflow\": \"Teleportation\"");

        Assert.False(ManufacturingProfileFile.TryImport(json, out _, out var problems));
        var problem = problems.FirstOrDefault(p => p.Contains("profile.workflow"));
        Assert.NotNull(problem);
        // A user who mistyped needs to know what to type instead.
        Assert.Contains("Casting", problem);
        Assert.Contains("AdditiveMetal", problem);
    }

    [Fact]
    public void An_unknown_enum_value_may_be_given_in_any_case()
    {
        var json = ManufacturingProfileFile.Export(Profile(), Moment)
            .Replace("\"workflow\": \"Casting\"", "\"workflow\": \"casting\"");

        Assert.True(ManufacturingProfileFile.TryImport(json, out var imported, out var problems),
            string.Join("; ", problems));
        Assert.Equal(ManufacturingWorkflow.Casting, imported!.Workflow);
    }

    [Fact]
    public void A_profile_with_no_rules_is_refused()
    {
        // Built directly rather than by string surgery on a valid document: there is no valid document with zero rules
        // to start from, which is the point of the test.
        var noRules = "{\"kind\":\"jj-jewel-cad.manufacturing-profile\",\"formatVersion\":1,\"profile\":{" +
                      "\"id\":\"p\",\"name\":\"P\",\"version\":1,\"authority\":\"ApplicationDefault\"," +
                      "\"workflow\":\"Casting\",\"category\":\"ring\",\"author\":\"t\"," +
                      "\"effectiveFrom\":\"2026-01-01T00:00:00+00:00\",\"rules\":[]}}";

        Assert.False(ManufacturingProfileFile.TryImport(noRules, out _, out var problems));
        Assert.Contains(problems, problem => problem.Contains("at least one rule"));
    }

    // ---------------------------------------------------------------- consistency checks

    [Fact]
    public void An_inverted_rule_range_is_caught_by_consistency()
    {
        var inverted = Profile(new ManufacturingRule(
            "wall.minimum", 1, "Wall", "wall.minimumMillimeters", 1.2, 0.8,
            ValidationSeverity.Error, ValidationCategory.WallThickness, "g"));

        var problems = ProfileConsistency.CheckConsistency(inverted);
        Assert.Contains(problems, problem => problem.Contains("not below the maximum"));
    }

    [Fact]
    public void A_rule_in_an_unsupported_unit_is_caught()
    {
        var inches = Profile(new ManufacturingRule(
            "wall.minimum", 1, "Wall", "wall.minimumMillimeters", 0.03, null,
            ValidationSeverity.Error, ValidationCategory.WallThickness, "g", unit: "inch"));

        var problems = ProfileConsistency.CheckConsistency(inches);
        Assert.Contains(problems, problem => problem.Contains("inch"));
    }

    [Fact]
    public void A_wall_rule_measured_in_grams_is_caught()
    {
        var nonsense = Profile(new ManufacturingRule(
            "wall.minimum", 1, "Wall", "wall.minimumMillimeters", 0.8, null,
            ValidationSeverity.Error, ValidationCategory.WallThickness, "g", unit: "g"));

        var problems = ProfileConsistency.CheckConsistency(nonsense);
        Assert.Contains(problems, problem => problem.Contains("cannot be compared to a wall"));
    }

    [Fact]
    public void A_window_that_ends_before_it_starts_is_caught()
    {
        var backwards = new ManufacturingProfile(
            "p", "P", 1, ProfileAuthority.ApplicationDefault, ManufacturingWorkflow.Casting, "ring",
            new[] { WallRule() }, "t", Moment, Moment.AddDays(-1));

        var problems = ProfileConsistency.CheckConsistency(backwards);
        Assert.Contains(problems, problem => problem.Contains("never be in force"));
    }

    [Fact]
    public void A_well_formed_profile_has_no_consistency_problems()
    {
        Assert.Empty(ProfileConsistency.CheckConsistency(Profile()));
    }

    [Fact]
    public void An_invalid_profile_cannot_be_imported_even_when_every_field_is_present()
    {
        // A structurally complete file whose numbers mean nothing must still be refused, or import becomes a way to load a
        // rule set that can never be satisfied.
        var json = ManufacturingProfileFile.Export(
            Profile(new ManufacturingRule(
                "wall.minimum", 1, "Wall", "wall.minimumMillimeters", 1.2, 0.8,
                ValidationSeverity.Error, ValidationCategory.WallThickness, "g")), Moment);

        Assert.False(ManufacturingProfileFile.TryImport(json, out var imported, out var problems));
        Assert.Null(imported);
        Assert.Contains(problems, problem => problem.Contains("not below the maximum"));
    }
}
