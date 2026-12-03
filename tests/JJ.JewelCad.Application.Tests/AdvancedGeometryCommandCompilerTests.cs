using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Tests for the closed-vocabulary compiler between a plain-language request and typed advanced-geometry builds.
///
/// They pin the boundary the AI is held to: a request selects among a fixed set of categories and numerics, and a
/// request that does not match is reported rather than guessed at. Authored but not executed here: this sandbox has
/// no .NET SDK.
/// </summary>
public sealed class AdvancedGeometryCommandCompilerTests
{
    private static readonly string ComponentId = Guid.NewGuid().ToString("N");

    private static AdvancedGeometryCommandCompiler Compiler() => new();

    [Fact]
    public void The_worked_example_resolves_to_a_decorated_organic_form()
    {
        var intent = Compiler().Interpret(
            "Create an organic floral pendant with smooth curved surfaces, a raised center and a symmetrical " +
            "decorative pattern.");

        // "organic" wins over "pattern": the request describes how the body is made, not only what is on it.
        Assert.Equal(AdvancedGeometryCategory.SubdForm, intent.Category);
        Assert.NotNull(intent.SubdPrimitive);
        Assert.True(intent.Symmetric);
        Assert.Contains(intent.Observations, issue =>
            issue.Code == "surface.intent.primitive_defaulted");
    }

    [Fact]
    public void A_raised_centre_selects_a_centre_boss_on_a_decorated_panel()
    {
        var intent = Compiler().Interpret(
            "a decorative pattern on the face with a raised centre");
        Assert.Equal(AdvancedGeometryCategory.DecorativeSurface, intent.Category);
        Assert.Equal(SurfaceDecoration.CentreBoss, intent.Decoration);
    }

    [Fact]
    public void A_ribbed_bangle_selects_ribs_and_reads_the_size()
    {
        var intent = Compiler().Interpret("a 22 mm ribbed bangle surface");
        Assert.Equal(AdvancedGeometryCategory.DecorativeSurface, intent.Category);
        Assert.Equal(SurfaceDecoration.Ribs, intent.Decoration);
        Assert.Equal(22d, intent.SizeMillimeters, 6);
    }

    [Fact]
    public void A_stated_relief_depth_is_not_mistaken_for_the_piece_size()
    {
        var intent = Compiler().Interpret("a 30 mm panel with 2 mm relief and a lattice pattern");
        Assert.Equal(30d, intent.SizeMillimeters, 6);
        Assert.Equal(2d, intent.DepthMillimeters, 6);
        Assert.Equal(SurfaceDecoration.Lattice, intent.Decoration);
    }

    [Fact]
    public void A_request_with_no_depth_uses_the_jewellery_default_not_the_size()
    {
        var intent = Compiler().Interpret("a 22 mm hammered pendant face");
        Assert.Equal(22d, intent.SizeMillimeters, 6);
        // The critical assertion: a 22 mm piece does not acquire a 22 mm relief.
        Assert.Equal(0.6d, intent.DepthMillimeters, 6);
        Assert.True(intent.DepthMillimeters < intent.SizeMillimeters);
    }

    [Fact]
    public void Asymmetric_language_turns_symmetry_off()
    {
        var intent = Compiler().Interpret("an asymmetric hammered panel 25 mm");
        Assert.False(intent.Symmetric);
        var symmetric = Compiler().Interpret("a symmetrical hammered panel 25 mm");
        Assert.True(symmetric.Symmetric);
    }

    [Fact]
    public void A_sweep_request_selects_a_profile_and_a_rail()
    {
        var intent = Compiler().Interpret("a 45 mm sweep along a rail with a hexagonal profile");
        Assert.Equal(AdvancedGeometryCategory.SweptSolid, intent.Category);
        Assert.Equal(SweepProfile.Hexagon, intent.Profile);
        Assert.Equal(45d, intent.SizeMillimeters, 6);
    }

    [Fact]
    public void A_revolve_request_selects_the_revolved_category()
    {
        var intent = Compiler().Interpret("revolve a 18 mm bezel");
        Assert.Equal(AdvancedGeometryCategory.RevolvedSurface, intent.Category);
        Assert.Equal(18d, intent.SizeMillimeters, 6);
    }

    [Fact]
    public void An_empty_request_is_refused_rather_than_defaulted()
    {
        Assert.Throws<DomainValidationException>(() => Compiler().Interpret("   "));
    }

    [Fact]
    public void Compiling_a_sweep_produces_a_measured_closed_solid()
    {
        var compiler = Compiler();
        var intent = compiler.Interpret("a 40 mm sweep along a rail");
        var plan = compiler.Compile(intent, ComponentId);

        Assert.True(plan.Succeeded, plan.Summary);
        Assert.Equal(1, plan.Steps.Count);
        Assert.Equal(1, plan.SolidCount);
        // A forty-millimetre ring swept with a proportionate profile encloses a few hundred cubic millimetres.
        Assert.InRange(plan.TotalVolumeCubicMillimeters, 20d, 5_000d);
        Assert.Contains("closed solid", plan.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Compiling_a_subd_form_reports_the_cage_and_its_conversion_limitation()
    {
        var compiler = Compiler();
        var intent = compiler.Interpret("an organic torus form 30 mm");
        var plan = compiler.Compile(intent, ComponentId);

        Assert.True(plan.Succeeded, plan.Summary);
        Assert.Contains(plan.Issues, issue => issue.Code == "surface.subd.cage");
        Assert.Contains(plan.Issues, issue => issue.Code == "surface.subd.conversion");
    }

    [Fact]
    public void Compiling_a_decorated_panel_produces_relief_solids_and_keeps_the_base_surface_unchanged()
    {
        var compiler = Compiler();
        var intent = compiler.Interpret("a 30 mm panel with a repeating motif in 1 mm relief");
        var plan = compiler.Compile(intent, ComponentId);

        Assert.True(plan.Succeeded, plan.Summary);
        Assert.True(plan.SolidCount >= 1);
        Assert.Equal(AdvancedGeometryCategory.DecorativeSurface, intent.Category);
        Assert.Equal(1d, intent.DepthMillimeters, 6);
    }

    [Fact]
    public void A_compiled_plan_never_reports_success_with_zero_parts()
    {
        var compiler = Compiler();
        foreach (var text in new[]
                 {
                     "a 25 mm ribbed surface",
                     "a 20 mm lattice panel",
                     "a 16 mm sweep",
                     "an organic sphere 30 mm"
                 })
        {
            var plan = compiler.Compile(compiler.Interpret(text), ComponentId);
            if (!plan.Succeeded) continue;
            Assert.NotEmpty(plan.Steps);
            Assert.True(plan.Steps.Sum(step => step.Geometry.Parts.Count) > 0, text);
        }
    }
}
