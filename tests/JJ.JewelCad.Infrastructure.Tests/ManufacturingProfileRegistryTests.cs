using JJ.JewelCad.Domain.Manufacturing;
using JJ.JewelCad.Infrastructure.Manufacturing;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>
/// Tests for the registry that makes an imported profile actually usable.
///
/// An export function nothing can load, and a loader nothing consults, are not a feature. These tests are about the seam: that
/// a profile a workshop imports can be resolved by id and by name, that it cannot impersonate a shipped one, and that revising
/// it is possible without a reinstall.
/// </summary>
public sealed class ManufacturingProfileRegistryTests
{
    private static readonly DateTimeOffset Moment = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static ManufacturingProfile Profile(
        string id = "workshop.ring", int version = 1, string? name = null, double wall = 0.8) => new(
        id,
        name ?? "Workshop ring rules",
        version,
        ProfileAuthority.OrganizationApproved,
        ManufacturingWorkflow.Casting,
        "ring",
        new[]
        {
            new ManufacturingRule(
                "wall.minimum", 1, "Minimum wall", "wall.minimumMillimeters", wall, null,
                ValidationSeverity.Error, ValidationCategory.WallThickness, "Thicken the wall.")
        },
        "The workshop",
        Moment);

    [Fact]
    public void An_imported_profile_can_be_resolved_by_id()
    {
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(), out var refusal), refusal);

        Assert.NotNull(registry.Resolve("workshop.ring"));
        Assert.Equal(0.8, registry.Resolve("workshop.ring")!.Rules[0].Minimum!.Value, 12);
    }

    [Fact]
    public void An_imported_profile_can_be_resolved_by_name_like_the_host_does()
    {
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(name: "Hallmarked 18k ring rules"), out _));

        Assert.NotNull(registry.Resolve("hallmarked 18k ring rules"));
    }

    [Fact]
    public void Resolution_is_not_fuzzy()
    {
        // A near miss must fail rather than select a profile the caller did not name. Selecting a close match would apply
        // rules the report then misattributes.
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(name: "Hallmarked 18k ring rules"), out _));

        Assert.Null(registry.Resolve("Hallmarked 18k ring rule"));
        Assert.Null(registry.Resolve("hallmarked"));
        Assert.Null(registry.Resolve(null));
        Assert.Null(registry.Resolve("   "));
    }

    [Fact]
    public void An_imported_profile_cannot_take_over_a_shipped_id()
    {
        var registry = new ManufacturingProfileRegistry();
        var shipped = StandardProfiles.CastingRing;

        Assert.False(registry.TryAdd(Profile(id: shipped.Id, name: "Not the real one"), out var refusal));
        Assert.NotNull(refusal);
        Assert.Contains("built-in profile", refusal);
        Assert.Empty(registry.Imported);

        // The shipped profile is still what resolves: the impostor is not merely refused admission, it cannot shadow.
        Assert.Equal(shipped.Name, registry.Resolve(shipped.Id)!.Name);
    }

    [Fact]
    public void Importing_the_same_version_twice_is_refused()
    {
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(version: 2), out _));

        Assert.False(registry.TryAdd(Profile(version: 2, wall: 0.4), out var refusal));
        Assert.Contains("already loaded at version 2", refusal);

        // The first import is untouched: a refused import must not half-apply.
        Assert.Equal(0.8, registry.Resolve("workshop.ring")!.Rules[0].Minimum!.Value, 12);
    }

    [Fact]
    public void A_higher_version_replaces_the_loaded_one()
    {
        // Revising a rule set is the normal case: refusing would leave a workshop stuck with a mistake it cannot correct.
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(version: 1), out _));
        Assert.True(registry.TryAdd(Profile(version: 2, wall: 1.0), out var refusal), refusal);

        Assert.Single(registry.Imported);
        Assert.Equal(2, registry.Imported[0].Version);
        Assert.Equal(1.0, registry.Resolve("workshop.ring")!.Rules[0].Minimum!.Value, 12);
    }

    [Fact]
    public void A_lower_version_is_refused()
    {
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(version: 5), out _));

        Assert.False(registry.TryAdd(Profile(version: 4), out var refusal));
        Assert.Contains("version 5", refusal);
    }

    [Fact]
    public void Every_shipped_profile_is_still_available_alongside_imported_ones()
    {
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(), out _));

        Assert.Equal(StandardProfiles.All.Count + 1, registry.All.Count());
        foreach (var shipped in StandardProfiles.All)
            Assert.Same(shipped, registry.Resolve(shipped.Id));
    }

    [Fact]
    public void A_file_can_be_imported_and_registered_in_one_step()
    {
        var registry = new ManufacturingProfileRegistry();
        var json = ManufacturingProfileFile.Export(Profile(version: 3, name: "One-step rules"), Moment);

        Assert.True(registry.TryImport(json, out var imported, out var problems), string.Join("; ", problems));
        Assert.NotNull(imported);
        Assert.Same(imported, registry.Resolve("One-step rules"));
    }

    [Fact]
    public void A_bad_file_reports_the_file_problems_and_registers_nothing()
    {
        var registry = new ManufacturingProfileRegistry();

        Assert.False(registry.TryImport("{\"kind\":\"nope\"}", out var imported, out var problems));
        Assert.Null(imported);
        Assert.NotEmpty(problems);
        Assert.Empty(registry.Imported);
    }

    [Fact]
    public void A_well_formed_file_that_collides_with_a_shipped_id_is_refused_at_import()
    {
        var registry = new ManufacturingProfileRegistry();
        var json = ManufacturingProfileFile.Export(Profile(id: StandardProfiles.CastingRing.Id), Moment);

        Assert.False(registry.TryImport(json, out var imported, out var problems));
        Assert.Null(imported);
        Assert.Contains(problems, problem => problem.Contains("built-in profile"));
        Assert.Empty(registry.Imported);
    }

    [Fact]
    public void An_import_is_not_persisted_by_merely_being_registered()
    {
        // Persistence is the user's decision. If importing wrote to disk, a half-finished edit would become the shop's rules
        // the moment it was opened to look at.
        var registry = new ManufacturingProfileRegistry();
        Assert.True(registry.TryAdd(Profile(), out _));

        Assert.Single(registry.Imported);
        // The registry exposes no save operation; Imported is in-memory state and the type has no file writer.
        Assert.DoesNotContain(
            typeof(ManufacturingProfileRegistry).GetMethods(),
            method => method.Name.Contains("Save", StringComparison.OrdinalIgnoreCase));
    }
}
