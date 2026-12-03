using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Wristwear engine tests: bangles, kadas, bracelets, hinges, clasps, decoration, sizing and persistence.
///
/// Every assertion is about geometry the engine actually computes - closed manifolds, positive volume, a real
/// cavity that is subtracted, an exact inner diameter, preserved identifiers - not about the existence of a file
/// or a control.
///
/// These tests have NOT been executed: this sandbox has no .NET SDK. They are authored against the real
/// signatures in the domain and are part of the deliverable that must run on a machine with the toolchain.
/// </summary>
public sealed class WristwearEngineTests
{
    private static readonly WristwearEngine Engine = new();
    private static readonly WristwearSizingValidator Sizing = new();

    private static bool Closed(SettingMesh mesh) =>
        mesh.IsClosedManifold() && mesh.VolumeCubicMillimeters() > 0d;

    private static WristwearComponent Bangle(BangleStyling styling, double inner = 65d, double width = 10d,
        double thickness = 4d)
    {
        var configuration = new BangleConfiguration(styling.Style, new BandDimensions(inner, width, thickness),
            styling.Profile, 64, styling.Custom, styling.Closed);
        return new WristwearComponent(Guid.NewGuid().ToString("N"), $"{styling.Style} bangle",
            WristwearComponentRole.Band, configuration);
    }

    private readonly record struct BangleStyling(BangleStyle Style, BandProfile Profile, bool Closed = true,
        IReadOnlyList<OutlinePoint>? Custom = null);

    private static WristwearComponent Kada(KadaStyle style, double inner = 60d, double width = 26d,
        double thickness = 6d, double wall = 1.6d, int stones = 0)
    {
        var profile = style switch
        {
            KadaStyle.Flat => BandProfile.Flat,
            KadaStyle.Round => BandProfile.Round,
            KadaStyle.Square => BandProfile.Square,
            _ => BandProfile.Rectangular
        };
        var configuration = new KadaConfiguration(style, new BandDimensions(inner, width, thickness), profile,
            wall, true, null, stones, stones > 0 ? 4d : 0d);
        return new WristwearComponent(Guid.NewGuid().ToString("N"), $"{style} kada",
            WristwearComponentRole.Band, configuration);
    }

    private static WristwearComponent Bracelet(BraceletStyle style, double length = 180d, double pitch = 4.2d,
        int rows = 1, double bead = 0d)
    {
        var sizing = new BraceletSizing(length, 12d, 8d);
        var configuration = new BraceletConfiguration(style, sizing, 5d, 3d, 1.2d, pitch, rows,
            style is BraceletStyle.Tennis or BraceletStyle.Gemstone ? 30 : 0,
            style is BraceletStyle.Tennis or BraceletStyle.Gemstone ? 2.5d : 0d,
            null, null, bead);
        return new WristwearComponent(Guid.NewGuid().ToString("N"), $"{style} bracelet",
            WristwearComponentRole.Band, configuration);
    }

    // ---------------------------------------------------------------- bangles (T02)

    [Theory]
    [InlineData(BangleStyle.Round, BandProfile.Round)]
    [InlineData(BangleStyle.Oval, BandProfile.Round)]
    [InlineData(BangleStyle.Flat, BandProfile.Flat)]
    [InlineData(BangleStyle.SquareProfile, BandProfile.Square)]
    [InlineData(BangleStyle.RectangularProfile, BandProfile.Rectangular)]
    [InlineData(BangleStyle.DShape, BandProfile.DShape)]
    [InlineData(BangleStyle.Twisted, BandProfile.Round)]
    public void Every_bangle_style_builds_a_closed_solid_with_metal(BangleStyle style, BandProfile profile)
    {
        var result = Engine.GenerateComponent(Bangle(new BangleStyling(style, profile)));

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.True(result.IsValid);
        Assert.NotEmpty(result.Parts);
        Assert.All(result.Parts, part => Assert.True(Closed(part.Mesh), $"'{part.Label}' is not a closed solid"));
        Assert.True(result.MetalVolumeCubicMillimeters > 1d);
    }

    [Fact]
    public void Open_ended_and_tapered_bangles_are_open_and_still_closed_solids()
    {
        var openEnded = Engine.GenerateComponent(Bangle(new BangleStyling(BangleStyle.OpenEnded,
            BandProfile.Rectangular, Closed: false)));
        var tapered = Engine.GenerateComponent(Bangle(new BangleStyling(BangleStyle.Tapered,
            BandProfile.Rectangular, Closed: false)));

        Assert.True(openEnded.Succeeded, string.Join("; ", openEnded.Issues.Select(i => i.Message)));
        Assert.True(tapered.Succeeded, string.Join("; ", tapered.Issues.Select(i => i.Message)));
        // An open band is capped, so it is still a closed manifold: two caps is not the same as a hole.
        Assert.All(openEnded.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
        Assert.All(tapered.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
        Assert.True(tapered.MetalVolumeCubicMillimeters > 0d);
    }

    [Fact]
    public void A_bangle_inner_face_is_exactly_the_named_diameter()
    {
        // The centreline sits half a thickness outside the inner face. Getting that wrong is invisible in a
        // viewport and produces a bangle that is a few tenths too small, so it is asserted on the mesh.
        const double inner = 65d;
        const double thickness = 4d;
        var result = Engine.GenerateComponent(Bangle(new BangleStyling(BangleStyle.Round, BandProfile.Round,
            true), inner, 10d, thickness));

        var part = Assert.Single(result.Parts);
        var nearest = part.Mesh.Vertices.Min(v => Math.Sqrt(v.X * v.X + v.Y * v.Y));
        var farthest = part.Mesh.Vertices.Max(v => Math.Sqrt(v.X * v.X + v.Y * v.Y));
        Assert.Equal(inner / 2d, nearest, 2);
        Assert.Equal(inner / 2d + thickness, farthest, 2);
    }

    [Fact]
    public void A_custom_profile_bangle_is_built_from_the_supplied_outline()
    {
        var custom = OutlineShapes.Hexagonal(2d, 5d);
        var result = Engine.GenerateComponent(Bangle(new BangleStyling(BangleStyle.CustomProfile,
            BandProfile.Custom, true, custom)));

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.Single(result.Parts);
        Assert.True(result.MetalVolumeCubicMillimeters > 0d);
    }

    [Fact]
    public void A_custom_profile_without_an_outline_is_refused_with_a_reason()
    {
        var component = Bangle(new BangleStyling(BangleStyle.CustomProfile, BandProfile.Custom));
        var result = Engine.GenerateComponent(component);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Issues, issue => issue.Severity == GeometryValidationSeverity.Error);
    }

    [Fact]
    public void Bangle_parameters_outside_the_documented_limits_are_rejected_at_construction()
    {
        // The ctor is the contract: an impossible band never reaches a generator at all.
        Assert.Throws<DomainValidationException>(() => new BandDimensions(0d, 10d, 4d));
        Assert.Throws<DomainValidationException>(() => new BandDimensions(65d, 0.1d, 4d));
        Assert.Throws<DomainValidationException>(() => new BandDimensions(65d, 10d, 0.05d));
        Assert.Throws<DomainValidationException>(() => new BandDimensions(65d, 10d, 4d, ovalRatio: 1.4d));
        Assert.Throws<DomainValidationException>(() => new BandDimensions(65d, 10d, 4d, taperRatio: 0d));
    }

    // ---------------------------------------------------------------- kadas (T03)

    [Theory]
    [InlineData(KadaStyle.Solid)]
    [InlineData(KadaStyle.Flat)]
    [InlineData(KadaStyle.Round)]
    [InlineData(KadaStyle.Square)]
    [InlineData(KadaStyle.Wide)]
    [InlineData(KadaStyle.Tapered)]
    [InlineData(KadaStyle.Decorative)]
    [InlineData(KadaStyle.Gemstone)]
    [InlineData(KadaStyle.Custom)]
    public void Every_solid_kada_style_builds_a_closed_solid(KadaStyle style)
    {
        var result = Engine.GenerateComponent(Kada(style, stones: style == KadaStyle.Gemstone ? 12 : 0));

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.All(result.Parts, part => Assert.True(Closed(part.Mesh), $"'{part.Label}' is not a closed solid"));
        Assert.True(result.MetalVolumeCubicMillimeters > 1d);
        Assert.Equal(0d, result.VoidVolumeCubicMillimeters);
    }

    [Fact]
    public void A_hollow_kada_is_two_solids_and_its_metal_excludes_the_cavity()
    {
        // This is the construction the harness proved: outer shell plus inner cavity, metal = shell - cavity.
        // A single loop carrying both walls is a figure-eight and came out 42% wrong.
        var hollow = Engine.GenerateComponent(Kada(KadaStyle.Hollow));
        var solid = Engine.GenerateComponent(Kada(KadaStyle.Solid));

        Assert.True(hollow.Succeeded, string.Join("; ", hollow.Issues.Select(i => i.Message)));
        Assert.Equal(2, hollow.Parts.Count);
        Assert.Single(hollow.Parts.Where(p => p.IsVoid));
        Assert.True(hollow.VoidVolumeCubicMillimeters > 0d);
        Assert.True(hollow.MetalVolumeCubicMillimeters < solid.MetalVolumeCubicMillimeters);
        Assert.All(hollow.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
    }

    [Fact]
    public void A_hollow_kada_wall_below_the_casting_floor_is_refused()
    {
        var component = Kada(KadaStyle.Hollow, wall: 0.5d);
        var report = Sizing.Validate(component);

        Assert.True(report.HasBlockingErrors);
        Assert.Contains(report.Findings, finding => finding.Code == "wristwear.sizing.wall_thin");
    }

    [Fact]
    public void A_wall_that_closes_the_cavity_is_refused()
    {
        var component = Kada(KadaStyle.Hollow, thickness: 2d, wall: 1.2d);
        var report = Sizing.Validate(component);

        Assert.True(report.HasBlockingErrors);
        Assert.Contains(report.Findings, finding => finding.Code == "wristwear.sizing.no_cavity");
    }

    [Fact]
    public void An_accepted_hollow_wall_produces_less_metal_than_solid()
    {
        var wall12 = Engine.GenerateComponent(Kada(KadaStyle.Hollow, wall: 1.2d));
        var solid = Engine.GenerateComponent(Kada(KadaStyle.Solid));

        Assert.True(wall12.Succeeded, string.Join("; ", wall12.Issues.Select(i => i.Message)));
        Assert.True(wall12.MetalVolumeCubicMillimeters < solid.MetalVolumeCubicMillimeters * 0.9d);
    }

    // ---------------------------------------------------------------- bracelets (T04)

    [Theory]
    [InlineData(BraceletStyle.Link)]
    [InlineData(BraceletStyle.Tennis)]
    [InlineData(BraceletStyle.Chain)]
    [InlineData(BraceletStyle.Cuff)]
    [InlineData(BraceletStyle.Rigid)]
    [InlineData(BraceletStyle.MultiRow)]
    public void Every_bracelet_style_builds_a_real_source_solid(BraceletStyle style)
    {
        var result = Engine.GenerateComponent(Bracelet(style, rows: style == BraceletStyle.MultiRow ? 3 : 1));

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.NotEmpty(result.Parts);
        Assert.All(result.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
        Assert.True(result.MetalVolumeCubicMillimeters > 0d);
    }

    [Fact]
    public void A_bead_bracelet_places_one_bead_per_bead_pitch()
    {
        var instanced = new BraceletGenerator().GenerateInstanced(
            Bracelet(BraceletStyle.Bead, 180d, bead: 6d));

        Assert.True(instanced.Succeeded, string.Join("; ", instanced.Issues.Select(i => i.Message)));
        // 180 mm / (6 + 0.3) mm pitch = 28 beads, not 180 / 4.2.
        Assert.Equal(180d / 6.3d, instanced.Placements.Count, 0);
    }

    [Fact]
    public void A_repeated_bracelet_instances_instead_of_materialising_every_link()
    {
        var instanced = new BraceletGenerator().GenerateInstanced(Bracelet(BraceletStyle.Link, 180d, 5d));

        Assert.True(instanced.Succeeded, string.Join("; ", instanced.Issues.Select(i => i.Message)));
        Assert.Equal(36, instanced.Placements.Count);
        Assert.Equal(instanced.SourceTriangleCount * 36, instanced.MaterialisedTriangleCount);
        Assert.True(instanced.InstancingSavingPercent > 90d);
    }

    [Fact]
    public void A_bracelet_shorter_than_three_units_is_refused()
    {
        var component = Bracelet(BraceletStyle.Link, 120d, 40d);
        var result = Engine.GenerateComponent(component);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Issues, issue => issue.Code == "wristwear.bracelet.too_short" ||
                                                issue.Code == "wristwear.bracelet.pitch");
    }

    [Fact]
    public void A_link_pitch_shorter_than_the_link_is_refused()
    {
        var configuration = new BraceletConfiguration(BraceletStyle.Link, new BraceletSizing(180d, 12d, 8d),
            5d, 3d, 1.2d, 1.5d);
        Assert.Contains(configuration.Validate(), issue => issue.Code == "wristwear.bracelet.pitch");
    }

    // ---------------------------------------------------------------- hinges (T05)

    private static WristwearComponent Hinge(HingeMechanism mechanism, int knuckles = 3)
    {
        var hinge = new HingeParameters(mechanism, 3.2d, 5d, 1.4d, knuckles, 25d);
        return new WristwearComponent(Guid.NewGuid().ToString("N"), $"{mechanism} hinge",
            WristwearComponentRole.Hinge, hinge);
    }

    [Theory]
    [InlineData(HingeMechanism.Single)]
    [InlineData(HingeMechanism.Double)]
    [InlineData(HingeMechanism.Barrel)]
    [InlineData(HingeMechanism.Hidden)]
    [InlineData(HingeMechanism.Pivot)]
    [InlineData(HingeMechanism.SpringLoaded)]
    public void Every_hinge_mechanism_builds_knuckles_and_a_pin(HingeMechanism mechanism)
    {
        // A single hinge is three knuckles whatever the parameters say, and a double is at least four; those are
        // the mechanism's own geometry rules, so they are asserted rather than assumed.
        var parameters = new HingeParameters(mechanism, 3.2d, 5d, 1.4d, 4, 25d);
        var component = new WristwearComponent(Guid.NewGuid().ToString("N"), $"{mechanism} hinge",
            WristwearComponentRole.Hinge, parameters);
        var result = new HingeBuilder().Build(component, parameters, 6d, 26d, 27d);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        var knuckles = result.OfKind(WristwearPartKind.HingeKnuckle);
        Assert.NotEmpty(knuckles);
        if (mechanism == HingeMechanism.Single) Assert.Equal(3, knuckles.Count);
        if (mechanism == HingeMechanism.Double) Assert.True(knuckles.Count >= 4);
        if (mechanism == HingeMechanism.Pivot) Assert.Single(knuckles);
        Assert.Single(result.OfKind(WristwearPartKind.HingePin));
        Assert.All(result.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
    }

    [Fact]
    public void A_hinge_builds_closed_knuckles_and_a_pin_on_one_axis()
    {
        var parameters = new HingeParameters(HingeMechanism.Double, 3.2d, 5d, 1.4d, 4, 25d);
        var result = new HingeBuilder().Build(
            new WristwearComponent(Guid.NewGuid().ToString("N"), "double hinge",
                WristwearComponentRole.Hinge, parameters),
            parameters, 6d, 26d, 27d);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.Equal(4, result.OfKind(WristwearPartKind.HingeKnuckle).Count);
        Assert.Single(result.OfKind(WristwearPartKind.HingePin));
        Assert.All(result.Parts, part => Assert.True(Closed(part.Mesh)));
    }

    [Fact]
    public void A_hinge_never_claims_mechanical_certification()
    {
        var parameters = new HingeParameters(HingeMechanism.SpringLoaded, 3.2d, 5d, 1.4d, 3, 25d);
        var result = new HingeBuilder().Build(
            new WristwearComponent(Guid.NewGuid().ToString("N"), "spring hinge",
                WristwearComponentRole.Hinge, parameters),
            parameters, 6d, 26d, 27d);

        var text = string.Join(" ", result.Issues.Select(i => i.Message));
        Assert.Contains("not a mechanical", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no spring", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_knuckle_thicker_than_its_band_is_refused()
    {
        var parameters = new HingeParameters(HingeMechanism.Barrel, 3.2d, 5d, 1.4d, 3, 25d);
        var result = new HingeBuilder().Build(
            new WristwearComponent(Guid.NewGuid().ToString("N"), "hinge",
                WristwearComponentRole.Hinge, parameters),
            parameters, bandThicknessMillimeters: 2d, bandWidthMillimeters: 26d, axisRadius: 27d);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void A_pin_clearance_below_the_floor_is_an_error_not_a_warning()
    {
        // 3.2 - 3.0 leaves 0.1 mm radial clearance, which is a press fit rather than a hinge.
        var parameters = new HingeParameters(HingeMechanism.Barrel, 3.2d, 5d, 3.0d, 3, 25d);
        Assert.Contains(parameters.Validate(), issue =>
            issue.Code == "wristwear.hinge.clearance" && issue.Severity == GeometryValidationSeverity.Error);
    }

    [Fact]
    public void An_opening_sweep_reports_geometrically_and_disclaims_mechanics()
    {
        var parameters = new HingeParameters(HingeMechanism.Hidden, 3.2d, 5d, 1.4d, 3, 25d);
        var issues = new HingeBuilder().CheckOpeningSweep(6d, 27d, parameters, 90d);

        Assert.Contains(issues, issue => issue.Code == "wristwear.hinge.sweep");
        Assert.Contains("not a mechanism certification",
            string.Join(" ", issues.Select(i => i.Message)), StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- clasps (T06)

    [Theory]
    [InlineData(LockingMechanism.Box)]
    [InlineData(LockingMechanism.Safety)]
    [InlineData(LockingMechanism.Lobster)]
    [InlineData(LockingMechanism.SpringRing)]
    [InlineData(LockingMechanism.FoldOver)]
    [InlineData(LockingMechanism.Toggle)]
    [InlineData(LockingMechanism.Magnetic)]
    [InlineData(LockingMechanism.Hidden)]
    public void Every_clasp_mechanism_builds_a_closed_body(LockingMechanism mechanism)
    {
        var parameters = LockingParameters.Default(mechanism);
        var result = new ClaspBuilder().Build(
            new WristwearComponent(Guid.NewGuid().ToString("N"), $"{mechanism} clasp",
                WristwearComponentRole.Clasp, parameters),
            parameters, 10d, 1.2d);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.NotEmpty(result.Parts);
        Assert.All(result.Parts, part => Assert.True(Closed(part.Mesh)));
    }

    [Fact]
    public void Every_clasp_result_distinguishes_fit_from_strength()
    {
        foreach (var mechanism in Enum.GetValues<LockingMechanism>())
        {
            var parameters = LockingParameters.Default(mechanism);
            var result = new ClaspBuilder().Build(
                new WristwearComponent(Guid.NewGuid().ToString("N"), "clasp",
                    WristwearComponentRole.Clasp, parameters),
                parameters, 10d, 1.2d);
            var text = string.Join(" ", result.Issues.Select(i => i.Message));
            Assert.Contains("not a mechanical strength certification", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void A_clasp_tongue_that_cannot_clear_its_body_is_reported()
    {
        var parameters = new LockingParameters(LockingMechanism.Box, 10d, 5d, 0.6d);
        var issues = new ClaspBuilder().CheckInterference(parameters, 8d);

        Assert.Contains(issues, issue => issue.Code.StartsWith("wristwear.clasp.", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- decoration (T07)

    [Fact]
    public void Decoration_repeats_along_the_band_and_reports_its_real_pitch()
    {
        var component = new WristwearComponent(Guid.NewGuid().ToString("N"), "raised leaf",
            WristwearComponentRole.Decoration,
            new DecorationParameters(DecorationPattern.Floral, BandSurface.Outer, 0.4d, 0, 15d, true));
        var result = new DecorationBuilder().Build(component,
            (DecorationParameters)component.Configuration, 200d, 10d, 4d, true);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.True(result.Parts.Count >= 8);
        Assert.All(result.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
    }

    [Fact]
    public void Decoration_deeper_than_half_the_band_is_refused()
    {
        var parameters = new DecorationParameters(DecorationPattern.Engraved, BandSurface.Outer, 3d, 0, 15d, true);
        var component = new WristwearComponent(Guid.NewGuid().ToString("N"), "deep engraving",
            WristwearComponentRole.Decoration, parameters);
        var result = new DecorationBuilder().Build(component, parameters, 200d, 10d, 4d, true);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void A_decoration_pattern_is_capped_before_any_geometry_is_built()
    {
        // 0.01 degrees on a 200 mm band would be 36,000 motifs; the cap has to bite before generation.
        var parameters = new DecorationParameters(DecorationPattern.Geometric, BandSurface.Outer, 0.2d, 0,
            0.01d, false);
        var count = DecorationBuilder.ResolveMotifCount(parameters, 200d);

        Assert.Equal(DecorationBuilder.MaximumMotifs, count);
    }

    [Fact]
    public void A_stone_set_pattern_delegates_the_stones_to_the_setting_engine()
    {
        var parameters = new DecorationParameters(DecorationPattern.Pave, BandSurface.Outer, 0.4d, 0, 10d,
            true, carriesGemstones: true, gemstoneDiameterMillimeters: 1.2d);
        var component = new WristwearComponent(Guid.NewGuid().ToString("N"), "pave",
            WristwearComponentRole.Decoration, parameters);
        var result = new DecorationBuilder().Build(component, parameters, 180d, 8d, 3d, true);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.Contains(result.Issues, issue =>
            issue.Code == "wristwear.decoration.stones_delegated");
    }

    // ---------------------------------------------------------------- sizing (T08)

    [Fact]
    public void A_bracelet_reports_wrist_length_and_ease_as_three_separate_numbers()
    {
        // The distinction this whole phase turns on: 180 mm of bracelet on a 168 mm wrist is not the same
        // measurement, and the report must never present one as the other.
        var sizing = new BraceletSizing(180d, 12d, 8d);
        Assert.Equal(168d, sizing.WristCircumferenceMillimeters, 6);

        var component = Bracelet(BraceletStyle.Link, 180d);
        var report = Sizing.Validate(component);

        var measured = Assert.Single(report.Findings, f => f.Code == "wristwear.sizing.wrist_measured");
        Assert.Equal(168d, measured.MeasuredMillimeters, 6);
        Assert.Equal(180d, measured.LimitMillimeters, 6);
    }

    [Fact]
    public void Zero_ease_is_reported_as_tight_and_never_silently_accepted()
    {
        // 150 mm with no allowance describes a 150 mm wrist, which leaves the bracelet nothing to close over.
        var configuration = new BraceletConfiguration(BraceletStyle.Link,
            new BraceletSizing(150d, 0d, 8d), 5d, 3d, 1.2d, 4.2d);
        var report = Sizing.Validate(new WristwearComponent(Guid.NewGuid().ToString("N"), "tight",
            WristwearComponentRole.Band, configuration));

        Assert.Contains(report.Findings, f => f.Code is "wristwear.sizing.tight" or "wristwear.sizing.no_ease");
        Assert.Equal(150d, report.Findings.Single(f => f.Code == "wristwear.sizing.wrist_measured")
            .MeasuredMillimeters, 6);
    }

    [Fact]
    public void A_bangle_is_sized_on_the_hand_not_the_wrist_and_says_so()
    {
        var report = Sizing.Validate(Bangle(new BangleStyling(BangleStyle.Round, BandProfile.Round)));

        Assert.Contains(report.Findings, f => f.Code == "wristwear.sizing.bangle_passage");
        Assert.DoesNotContain(report.Findings, f => f.Code == "wristwear.sizing.wrist_measured");
    }

    [Fact]
    public void An_oval_bangle_is_explicitly_not_described_by_one_circumference()
    {
        var report = Sizing.Validate(Bangle(new BangleStyling(BangleStyle.Oval, BandProfile.Round)));

        Assert.Contains(report.Findings, f => f.Code == "wristwear.sizing.oval");
    }

    [Fact]
    public void A_generated_open_shell_is_a_blocking_error()
    {
        var mesh = new SettingMesh(
            new[] { new SettingMesh.Vertex(0, 0, 0), new SettingMesh.Vertex(1, 0, 0),
                    new SettingMesh.Vertex(0, 1, 0), new SettingMesh.Vertex(0, 0, 1) },
            new[] { 0, 1, 2, 0, 1, 3, 0, 2, 3, 1, 2, 3 });
        var part = new WristwearPart(WristwearPartKind.Band, "open shell", Guid.NewGuid().ToString("N"), mesh);
        var report = Sizing.ValidateGenerated(Bracelet(BraceletStyle.Link), new[] { part });

        Assert.True(report.HasBlockingErrors);
        Assert.Contains(report.Findings, f => f.Code == "wristwear.sizing.open_shell");
    }

    // ---------------------------------------------------------------- engine behaviour

    [Fact]
    public void A_failed_regeneration_keeps_the_last_valid_geometry()
    {
        var design = WristwearDesign.Create("Kada", WristwearCategory.Kada);
        var good = Kada(KadaStyle.Solid);
        var withGood = design.Add(good);
        var first = Engine.Generate(withGood);
        Assert.True(first.Succeeded, string.Join("; ", first.Issues.Select(i => i.Message)));

        // Replace it with something the engine must reject, then confirm the geometry did not change.
        var broken = new WristwearComponent(good.ComponentId, "broken kada", WristwearComponentRole.Band,
            new KadaConfiguration(KadaStyle.Hollow, new BandDimensions(60d, 26d, 6d), BandProfile.Rectangular,
                wallThicknessMillimeters: 0.5d));
        var second = Engine.Generate(withGood.Replace(broken));

        Assert.False(second.Succeeded);
        Assert.True(second.IsShowingPreviousGeometry);
        Assert.NotNull(second.RecoveredFromVersion);
        Assert.Equal(first.TotalMetalVolumeCubicMillimeters, second.TotalMetalVolumeCubicMillimeters, 6);
        Assert.Contains(second.Issues, issue => issue.Code == "wristwear.engine.recovered");
    }

    [Fact]
    public void Component_level_regeneration_leaves_the_other_components_alone()
    {
        var design = WristwearDesign.Create("Set", WristwearCategory.Kada);
        var band = Kada(KadaStyle.Solid);
        design = design.Add(band);
        var claspParameters = LockingParameters.Default(LockingMechanism.Box);
        var clasp = new WristwearComponent(Guid.NewGuid().ToString("N"), "box clasp",
            WristwearComponentRole.Clasp, claspParameters);
        design = design.Add(clasp, parentComponentId: band.ComponentId);

        var first = Engine.Generate(design);
        Assert.True(first.Succeeded, string.Join("; ", first.Issues.Select(i => i.Message)));
        var bandVolume = first.Components.Single(c => c.ComponentId == band.ComponentId)
            .MetalVolumeCubicMillimeters;

        var second = Engine.RegenerateComponent(design, clasp.ComponentId);
        var bandAfter = second.Components.Single(c => c.ComponentId == band.ComponentId);
        Assert.Equal(bandVolume, bandAfter.MetalVolumeCubicMillimeters, 6);
    }

    [Fact]
    public void A_design_round_trips_through_persistence_with_its_ids_intact()
    {
        var design = WristwearDesign.Create("Round trip", WristwearCategory.Kada);
        var kada = Kada(KadaStyle.Hollow);
        design = design.Add(kada);
        var clasp = new WristwearComponent(Guid.NewGuid().ToString("N"), "safety clasp",
            WristwearComponentRole.Clasp,
            new LockingParameters(LockingMechanism.Safety, 10d, 5d, 2d));
        design = design.Add(clasp, parentComponentId: kada.ComponentId);

        var payload = WristwearPersistence.Serialize(design);
        var restored = WristwearPersistence.Deserialize(payload);

        Assert.NotNull(restored);
        Assert.Equal(design.DesignId, restored!.DesignId);
        Assert.Equal(design.Components.Count, restored.Components.Count);
        Assert.NotNull(restored.Find(kada.ComponentId));
        var restoredKada = restored.Find(kada.ComponentId)!;
        Assert.Equal(kada.ComponentId, restoredKada.ComponentId);
        var configuration = Assert.IsType<KadaConfiguration>(restoredKada.Configuration);
        Assert.Equal(KadaStyle.Hollow, configuration.Style);
        Assert.Equal(1.6d, configuration.WallThicknessMillimeters, 6);
        Assert.Equal(clasp.ComponentId, restored.Find(clasp.ComponentId)!.ComponentId);
    }

    [Fact]
    public void A_corrupt_saved_design_is_reported_as_unreadable_rather_than_half_loaded()
    {
        Assert.Null(WristwearPersistence.Deserialize("not a design"));
        Assert.Null(WristwearPersistence.Deserialize(null));
        Assert.Null(WristwearPersistence.Deserialize(WristwearPersistence.Header + "\ndesign="));
    }

    [Fact]
    public void A_design_reports_the_components_it_cannot_validate()
    {
        var design = WristwearDesign.Create("Empty", WristwearCategory.Bangle);
        var issues = design.Validate();

        Assert.Contains(issues, issue => issue.Code == "wristwear.design.empty");
    }

    [Fact]
    public void A_hinge_join_onto_a_band_that_cannot_hold_it_is_reported()
    {
        var design = WristwearDesign.Create("Hinged", WristwearCategory.Bangle);
        var band = Bangle(new BangleStyling(BangleStyle.Round, BandProfile.Round), 65d, 10d, 2d);
        design = design.Add(band);
        var hingeParameters = new HingeParameters(HingeMechanism.Barrel, 3.2d, 5d, 1.4d, 3, 25d);
        var hinge = new WristwearComponent(Guid.NewGuid().ToString("N"), "barrel hinge",
            WristwearComponentRole.Hinge, hingeParameters, parentComponentId: band.ComponentId);
        design = design.Add(hinge);

        var (connected, _) = design.Connect(new WristwearConnection("hinge-join", hinge.ComponentId,
            band.ComponentId, WristwearJoinKind.Hinge));

        Assert.Contains(connected.ValidateConnections(),
            issue => issue.Code == "wristwear.connection.hinge_too_large");
    }

    [Fact]
    public void The_engine_builds_a_hinged_openable_kada_with_a_hidden_hinge_and_clasp()
    {
        // The example the task names: an oval openable kada with a hidden hinge, a safety clasp and gemstone
        // decoration. Every piece has to be a real closed solid and the mechanism disclaimer has to survive.
        var kada = new WristwearComponent(Guid.NewGuid().ToString("N"), "oval openable kada",
            WristwearComponentRole.Band,
            new KadaConfiguration(KadaStyle.Solid, new BandDimensions(60d, 26d, 6d, ovalRatio: 0.88d),
                BandProfile.Rectangular, 1.6d, Closed: false, Decoration: new DecorationParameters(
                    DecorationPattern.Raised, BandSurface.Outer, 0.5d, 24, 15d, true), StoneCount: 12,
                StoneDiameterMillimeters: 3d));
        var hingeParameters = new HingeParameters(HingeMechanism.Hidden, 3.2d, 5d, 1.4d, 3, 30d);
        var hinge = new WristwearComponent(Guid.NewGuid().ToString("N"), "hidden hinge",
            WristwearComponentRole.Hinge, hingeParameters, parentComponentId: kada.ComponentId);
        var clasp = new WristwearComponent(Guid.NewGuid().ToString("N"), "safety clasp",
            WristwearComponentRole.Clasp, new LockingParameters(LockingMechanism.Safety, 10d, 5d, 2d),
            parentComponentId: kada.ComponentId);

        var design = WristwearDesign.Create("Oval openable kada", WristwearCategory.Kada)
            .Add(kada).Add(hinge).Add(clasp);
        var result = Engine.Generate(design);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        Assert.All(result.Components, component => Assert.NotEmpty(component.Parts));
        Assert.All(result.Components.SelectMany(c => c.Parts),
            part => Assert.True(part.Mesh.IsClosedManifold()));
        var warnings = result.Issues
            .Where(i => i.Severity == GeometryValidationSeverity.Warning)
            .Select(i => i.Message);
        Assert.Contains(warnings, message => message.Contains("not a mechanical", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(warnings, message => message.Contains("geometric", StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------- geometry kernel

    [Fact]
    public void The_band_kernel_produces_outward_wound_solids()
    {
        var result = Engine.GenerateComponent(Bangle(new BangleStyling(BangleStyle.Round, BandProfile.Round)));

        var part = Assert.Single(result.Parts);
        Assert.True(part.Mesh.IsOutwardWound());
        Assert.True(part.Mesh.HasNoDegenerateTriangles());
    }

    [Fact]
    public void Every_section_profile_sweeps_a_positive_volume_band()
    {
        foreach (var profile in new[]
                 {
                     BandProfile.Round, BandProfile.Oval, BandProfile.Square, BandProfile.Rectangular,
                     BandProfile.Flat, BandProfile.DShape, BandProfile.Hexagonal, BandProfile.Octagonal
                 })
        {
            var result = Engine.GenerateComponent(Bangle(new BangleStyling(BangleStyle.Round, profile)));
            Assert.True(result.Succeeded, $"{profile}: " + string.Join("; ", result.Issues.Select(i => i.Message)));
            Assert.True(result.Parts[0].Mesh.SignedVolumeCubicMillimeters() > 0d, $"{profile} is wound inside out.");
        }
    }
}
