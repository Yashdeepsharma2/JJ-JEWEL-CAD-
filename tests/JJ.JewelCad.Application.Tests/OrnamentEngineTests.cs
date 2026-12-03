using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Ornament engine tests: earrings, pairs, pendants and lockets, chains, clasps, the repetition engine, the template
/// library and the typed-command compiler. Every assertion is about geometry the engine actually computes — closed
/// manifolds, positive volume, a real locket cavity, preserved identifiers — not about the existence of a file.
///
/// These tests have NOT been executed: this sandbox has no .NET SDK. They are authored against the real signatures in
/// the domain and are part of the deliverable that must run on a machine with the toolchain.
/// </summary>
public sealed class OrnamentEngineTests
{
    private static readonly OrnamentEngine Engine = OrnamentEngine.CreateDefault();

    private static bool Closed(SettingMesh mesh) =>
        mesh.IsClosedManifold() && mesh.VolumeCubicMillimeters() > 0d;

    private static OrnamentComponent Component(OrnamentCategory category, IOrnamentConfiguration configuration,
        OrnamentSide side = OrnamentSide.Centre, OrnamentComponentRole role = OrnamentComponentRole.Body) =>
        new(Guid.NewGuid().ToString("N"), category.ToString(), role, side, configuration);

    // ---------------------------------------------------------------- earrings

    [Theory]
    [InlineData(EarringStyle.Stud)]
    [InlineData(EarringStyle.Drop)]
    [InlineData(EarringStyle.Dangle)]
    [InlineData(EarringStyle.Hoop)]
    [InlineData(EarringStyle.Huggie)]
    [InlineData(EarringStyle.Jhumka)]
    [InlineData(EarringStyle.Chandelier)]
    [InlineData(EarringStyle.Cluster)]
    [InlineData(EarringStyle.EarCuff)]
    [InlineData(EarringStyle.Custom)]
    public void EveryEarringStyle_ProducesClosedPositiveSolids(EarringStyle style)
    {
        var component = Component(OrnamentCategory.Earring, EarringConfiguration.Default(style), OrnamentSide.Left);

        var generated = Engine.Generate(component);

        Assert.True(generated.Succeeded, generated.Result.Summary);
        Assert.True(generated.Result.IsValid);
        Assert.NotEmpty(generated.Result.Parts);
        Assert.All(generated.Result.Parts, part => Assert.True(Closed(part.Mesh), part.Label));
    }

    [Fact]
    public void EarringStyles_AreGenuinelyDifferentConstructions()
    {
        // A jhumka is a domed cap over hanging bells, a hoop is a swept ring, a stud is a plate. If two styles produced
        // the same metal volume, at least one of them would be a rename.
        var volumes = new List<double>();
        foreach (var style in new[] { EarringStyle.Stud, EarringStyle.Hoop, EarringStyle.Jhumka })
        {
            var component = Component(OrnamentCategory.Earring, EarringConfiguration.Default(style), OrnamentSide.Left);
            volumes.Add(Engine.Generate(component).Result.MetalVolumeCubicMillimeters);
        }

        Assert.Equal(volumes.Count, volumes.Distinct().Count());
    }

    [Fact]
    public void EveryEarringBack_IsModelledOrExplicitlyAbsent()
    {
        foreach (var back in Enum.GetValues<EarringBackStyle>())
        {
            var configuration = EarringConfiguration.Default(EarringStyle.Stud) with { BackStyle = back };
            var component = Component(OrnamentCategory.Earring, configuration, OrnamentSide.Left);

            var generated = Engine.Generate(component);

            Assert.True(generated.Result.IsValid, back.ToString());
            if (back == EarringBackStyle.None)
                Assert.DoesNotContain(generated.Result.OfKind(OrnamentPartKind.Back), part => part.Label.Contains("back", StringComparison.OrdinalIgnoreCase));
            else
                Assert.NotEmpty(generated.Result.OfKind(OrnamentPartKind.Back));
        }
    }

    // ---------------------------------------------------------------- pairs

    [Fact]
    public void EarringPair_LeftAndRight_MirrorExactly()
    {
        var manager = new OrnamentComponentManager(Engine);
        manager.NewDesign("Pair", OrnamentCategory.Earring);
        var left = Component(OrnamentCategory.Earring, EarringConfiguration.Default(EarringStyle.Drop), OrnamentSide.Left);

        var (leftCreated, right, issues) = manager.CreatePair(left);

        Assert.Empty(issues.Where(issue => issue.Severity == GeometryValidationSeverity.Error));
        Assert.Equal(OrnamentSide.Left, leftCreated.Side);
        Assert.Equal(OrnamentSide.Right, right.Side);
        Assert.NotEqual(leftCreated.ComponentId, right.ComponentId);

        // A pair is two independently editable components whose metal must measure the same.
        var leftVolume = Engine.Generate(leftCreated).Result.MetalVolumeCubicMillimeters;
        var rightVolume = Engine.Generate(right).Result.MetalVolumeCubicMillimeters;
        Assert.Equal(leftVolume, rightVolume, 6);
    }

    [Fact]
    public void RightEarring_IsWoundOutward_NotInsideOut()
    {
        // Mirroring reverses handedness, so the triangle order must be reversed too. Without that the right earring has
        // a negative volume and Rhino rejects the Brep. This is the regression guard for that.
        var right = Component(OrnamentCategory.Earring, EarringConfiguration.Default(EarringStyle.Drop), OrnamentSide.Right);

        var generated = Engine.Generate(right);

        Assert.True(generated.Result.IsValid);
        Assert.All(generated.Result.Parts, part => Assert.True(part.Mesh.VolumeCubicMillimeters() > 0d, part.Label));
    }

    [Fact]
    public void Pair_IsSymmetricButIndependentlyEditable()
    {
        var manager = new OrnamentComponentManager(Engine);
        manager.NewDesign("Pair", OrnamentCategory.Earring);
        var left = Component(OrnamentCategory.Earring, EarringConfiguration.Default(EarringStyle.Drop), OrnamentSide.Left);
        var (_, right, _) = manager.CreatePair(left);
        manager.Add(right);

        // Editing one half must not silently rewrite the other: they are separate components with a relationship, so
        // a stone-count change on the right earring leaves the left one alone.
        var edited = manager.Edit(right.ComponentId,
            EarringConfiguration.Default(EarringStyle.Drop) with { StoneCount = 5 });

        Assert.True(edited.Succeeded, edited.FailureCode);
        var stored = manager.Design.Find(right.ComponentId)!;
        var partner = manager.Design.Find(left.ComponentId)!;
        Assert.NotEqual(stored.Configuration, partner.Configuration);
        Assert.Equal(5, Assert.IsType<EarringConfiguration>(stored.Configuration).StoneCount);
        Assert.Equal(1, Assert.IsType<EarringConfiguration>(partner.Configuration).StoneCount);
    }

    // ---------------------------------------------------------------- pendants

    [Theory]
    [InlineData(PendantStyle.Solitaire)]
    [InlineData(PendantStyle.Halo)]
    [InlineData(PendantStyle.Initial)]
    [InlineData(PendantStyle.Geometric)]
    [InlineData(PendantStyle.Floral)]
    [InlineData(PendantStyle.PhotoLocket)]
    [InlineData(PendantStyle.HeartLocket)]
    public void EveryPendantStyle_ProducesAClosedPendantWithABail(PendantStyle style)
    {
        var component = Component(OrnamentCategory.Pendant, PendantConfiguration.Default(style));

        var generated = Engine.Generate(component);

        Assert.True(generated.Result.IsValid, generated.Result.Summary);
        Assert.All(generated.Result.Parts, part => Assert.True(Closed(part.Mesh), part.Label));
        // A pendant without a bail cannot be worn, so the bail is not optional.
        Assert.NotEmpty(generated.Result.OfKind(OrnamentPartKind.Bail));
    }

    [Fact]
    public void HollowLocket_IsBuiltFromSeparateFaces_NotOneThickSlab()
    {
        var configuration = PendantConfiguration.Default(PendantStyle.HeartLocket);
        Assert.True(configuration.HollowConstruction, "a locket must be hollow or the cavity is a dent");

        var component = Component(OrnamentCategory.Pendant, configuration);
        var generated = Engine.Generate(component);

        Assert.True(generated.Result.IsValid);
        // Front plate, back plate and hinge at minimum; a single slab would mean the cavity was never cut.
        Assert.True(generated.Result.Parts.Count >= 3,
            $"expected a hollow construction, got {generated.Result.Parts.Count} part(s)");
        Assert.All(generated.Result.Parts, part => Assert.True(part.Mesh.IsClosedManifold(), part.Label));
        Assert.NotEmpty(generated.Result.OfKind(OrnamentPartKind.Hinge));
    }

    [Fact]
    public void LocketCavityDeeperThanThePendant_IsRefused()
    {
        var dimensions = OrnamentDimensions.Default(OrnamentCategory.Pendant);
        var configuration = PendantConfiguration.Default(PendantStyle.HeartLocket) with
        {
            CavityDepthMillimeters = dimensions.ThicknessMillimeters + 1d
        };

        Assert.Contains(configuration.Validate(), issue => issue.Code == "ornament.pendant.cavity_through");
    }

    [Fact]
    public void SolidPendant_IgnoresACavityAndSaysSo()
    {
        var configuration = PendantConfiguration.Default(PendantStyle.Solitaire) with { CavityDepthMillimeters = 1.2d };

        Assert.Contains(configuration.Validate(), issue => issue.Code == "ornament.pendant.cavity_ignored");
    }

    [Fact]
    public void OvalStoneSeat_IsRealEllipticalGeometry()
    {
        var round = PendantConfiguration.Default(PendantStyle.Solitaire) with { StoneSeat = StoneSeatShape.Round };
        var oval = round with { StoneSeat = StoneSeatShape.Oval };

        Assert.Equal(1d, new EarringConfiguration(EarringStyle.Stud, round.Dimensions, EarringBackStyle.PushBack,
            OrnamentSide.Left, 1, 5d, false, false, 10.5d, 22d, StoneSeatShape.Round).StoneAspectRatio);
        Assert.True(new EarringConfiguration(EarringStyle.Stud, round.Dimensions, EarringBackStyle.PushBack,
            OrnamentSide.Left, 1, 5d, false, false, 10.5d, 22d, StoneSeatShape.Oval).StoneAspectRatio < 1d);

        var roundComponent = Component(OrnamentCategory.Pendant, round);
        var ovalComponent = Component(OrnamentCategory.Pendant, oval);
        var roundSeat = Engine.Generate(roundComponent).Result.OfKind(OrnamentPartKind.Setting).Single();
        var ovalSeat = Engine.Generate(ovalComponent).Result.OfKind(OrnamentPartKind.Setting).Single();

        // The requested outline must change the metal, not just a label.
        Assert.NotEqual(roundSeat.Mesh.VolumeCubicMillimeters(), ovalSeat.Mesh.VolumeCubicMillimeters());
        Assert.True(ovalSeat.Mesh.VolumeCubicMillimeters() < roundSeat.Mesh.VolumeCubicMillimeters());
        Assert.True(ovalSeat.Mesh.IsClosedManifold());
    }

    // ---------------------------------------------------------------- necklaces

    [Theory]
    [InlineData(NecklaceStyle.Cable)]
    [InlineData(NecklaceStyle.Box)]
    [InlineData(NecklaceStyle.Rope)]
    [InlineData(NecklaceStyle.Snake)]
    [InlineData(NecklaceStyle.Curb)]
    [InlineData(NecklaceStyle.Figaro)]
    [InlineData(NecklaceStyle.Ball)]
    [InlineData(NecklaceStyle.LinkChain)]
    [InlineData(NecklaceStyle.BeadNecklace)]
    public void EveryChainStyle_ProducesClosedLinks(NecklaceStyle style)
    {
        var component = Component(OrnamentCategory.Necklace, NecklaceConfiguration.Default(style),
            role: OrnamentComponentRole.Link);

        var generated = Engine.Generate(component);

        Assert.True(generated.Result.IsValid, generated.Result.Summary);
        Assert.NotEmpty(generated.Result.Parts);
        Assert.All(generated.Result.Parts, part => Assert.True(Closed(part.Mesh), part.Label));
    }

    [Fact]
    public void NecklaceLinkCount_IsDerivedFromLengthAndPitch()
    {
        var configuration = NecklaceConfiguration.Default(NecklaceStyle.Cable);

        Assert.Equal(150, configuration.ResolvedLinkCount());
    }

    [Fact]
    public void InstancedNecklace_KeepsOneSourcePartAndAPlacementTable()
    {
        var component = Component(OrnamentCategory.Necklace, NecklaceConfiguration.Default(NecklaceStyle.Cable),
            role: OrnamentComponentRole.Link);
        var generator = Engine.Generators.OfType<NecklaceGenerator>().Single();

        var instanced = generator.GenerateInstanced(component);

        Assert.True(instanced.Succeeded);
        Assert.Equal(150, instanced.Placements.Count);
        // One source mesh plus 150 transforms, not 150 duplicated meshes.
        Assert.True(instanced.SourceParts.Count < instanced.Placements.Count);
        Assert.True(instanced.SourceTriangleCount < instanced.MaterialisedTriangleCount);
        Assert.True((double)instanced.SourceTriangleCount / instanced.MaterialisedTriangleCount < 0.05d);
    }

    [Fact]
    public void ChainLongerThanTheLinkCap_IsRefused_NotSilentlyTruncated()
    {
        var configuration = NecklaceConfiguration.Default(NecklaceStyle.Cable) with { LengthMillimeters = 2000d };

        // 2000 mm at 3.0 mm pitch is 666 links; the hard cap is 600 and the configuration must report the overrun.
        Assert.True(configuration.ResolvedLinkCount() > NecklaceConfiguration.MaximumLinks);
        Assert.Contains(configuration.Validate(), issue => issue.Severity == GeometryValidationSeverity.Error);
    }

    // ---------------------------------------------------------------- clasps

    [Theory]
    [InlineData(ClaspStyle.SpringRing)]
    [InlineData(ClaspStyle.Lobster)]
    [InlineData(ClaspStyle.Toggle)]
    [InlineData(ClaspStyle.Magnetic)]
    [InlineData(ClaspStyle.Box)]
    [InlineData(ClaspStyle.Hook)]
    [InlineData(ClaspStyle.JumpRing)]
    [InlineData(ClaspStyle.Bail)]
    [InlineData(ClaspStyle.EndCap)]
    public void EveryClasp_IsAClosedSolid_AndDeclaresThatItIsNotAStrengthTest(ClaspStyle style)
    {
        var configuration = ConnectorConfiguration.Default(style);

        var mesh = OrnamentClaspBuilder.Build(configuration, out var diagnostics);

        Assert.True(mesh.IsClosedManifold(), style.ToString());
        Assert.True(mesh.VolumeCubicMillimeters() > 0d, style.ToString());
        // Geometric connection checks are not a mechanical strength certification, and the builder must say so.
        Assert.Contains(diagnostics, issue => issue.Code == "ornament.clasp.geometric_only");
    }

    [Fact]
    public void MagneticClasp_ModelsItsShellOnly_AndSaysSo()
    {
        var configuration = ConnectorConfiguration.Default(ClaspStyle.Magnetic);

        _ = OrnamentClaspBuilder.Build(configuration, out var diagnostics);

        Assert.Contains(diagnostics, issue => issue.Code.StartsWith("ornament.clasp.magnetic", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- repetition

    [Fact]
    public void Repetition_LinearPattern_PlacesEveryInstanceAtADistinctPosition()
    {
        var placements = OrnamentRepetition.Linear("component", 6, 3d);

        Assert.Equal(6, placements.Count);
        Assert.Equal(6, placements.Select(placement => placement.XMillimeters).Distinct().Count());
        Assert.Equal(6, placements.Select(placement => placement.InstanceIndex).Distinct().Count());
    }

    [Fact]
    public void Repetition_CircularPattern_DistributesAroundTheRing()
    {
        var placements = OrnamentRepetition.Circular("component", 8, 10d);

        Assert.Equal(8, placements.Count);
        Assert.Equal(8, placements.Select(placement => placement.RotationRadians).Distinct().Count());
    }

    [Fact]
    public void Repetition_DetectsInstancesPlacedTooCloseTogether()
    {
        var placements = OrnamentRepetition.Linear("component", 4, 0.2d);

        var issues = OrnamentRepetition.FindCollisions(placements, 1.5d);

        Assert.NotEmpty(issues);
        Assert.Contains(issues, issue => issue.Severity == GeometryValidationSeverity.Warning);
    }

    [Fact]
    public void Repetition_DetectsInstancesCorrectlySpaced()
    {
        var placements = OrnamentRepetition.Linear("component", 4, 5d);

        Assert.Empty(OrnamentRepetition.FindCollisions(placements, 1.5d));
    }

    [Fact]
    public void Repetition_AlongPath_SpacesByArcLength_NotByPointIndex()
    {
        // An L-shaped path: a naive walk over the point list bunches every instance at the corner.
        var path = new[]
        {
            new OutlinePoint(0d, 0d), new OutlinePoint(50d, 0d), new OutlinePoint(50d, 50d)
        };

        var placements = OrnamentRepetition.AlongPath("component", path, 10);

        Assert.Equal(10, placements.Count);
        // Ten instances over 100 mm of path are 10 mm apart, including across the corner.
        for (var index = 1; index < placements.Count; index++)
        {
            var dx = placements[index].XMillimeters - placements[index - 1].XMillimeters;
            var dy = placements[index].YMillimeters - placements[index - 1].YMillimeters;
            Assert.Equal(10d, Math.Sqrt(dx * dx + dy * dy), 6);
        }
        // No instance may overshoot the path.
        Assert.All(placements, placement =>
        {
            Assert.InRange(placement.XMillimeters, 0d, 50d);
            Assert.InRange(placement.YMillimeters, 0d, 50d);
        });
    }

    [Fact]
    public void Repetition_AlongPath_OnAClosedLoop_DoesNotDuplicateTheFirstInstance()
    {
        const double radius = 30d;
        var loop = Enumerable.Range(0, 65)
            .Select(index => new OutlinePoint(
                radius * Math.Cos(2d * Math.PI * index / 64d),
                radius * Math.Sin(2d * Math.PI * index / 64d)))
            .ToArray();

        var placements = OrnamentRepetition.AlongPath("component", loop, 24);

        // 24 instances on a closed path: the last must be one step short of the first, not on top of it.
        var dx = placements[0].XMillimeters - placements[^1].XMillimeters;
        var dy = placements[0].YMillimeters - placements[^1].YMillimeters;
        Assert.True(Math.Sqrt(dx * dx + dy * dy) > 1d);
    }

    [Fact]
    public void Repetition_AlongPath_RefusesADegeneratePath()
    {
        Assert.Throws<DomainValidationException>(() => OrnamentRepetition.AlongPath("component",
            new[] { new OutlinePoint(5d, 5d), new OutlinePoint(5d, 5d) }, 4));
        Assert.Throws<DomainValidationException>(() => OrnamentRepetition.AlongPath("component",
            new[] { new OutlinePoint(0d, 0d) }, 4));
    }

    [Fact]
    public void Repetition_OnSurface_FollowsTheRealSurfaceHeight()
    {
        // A spherical cap: every instance must sit on it, not on a flat plate.
        static double Dome(double x, double y) => Math.Sqrt(Math.Max(0d, 900d - x * x - y * y));

        var placements = OrnamentRepetition.OnSurface("component", 7, 7, 4d, heightAt: Dome);

        Assert.Equal(49, placements.Count);
        Assert.All(placements, placement =>
            Assert.Equal(Dome(placement.XMillimeters, placement.YMillimeters), placement.ZMillimeters, 9));
        Assert.True(placements.Max(p => p.ZMillimeters) - placements.Min(p => p.ZMillimeters) > 1d);
    }

    [Fact]
    public void Repetition_OnSurface_BrickOffsetsAlternateRows()
    {
        var placements = OrnamentRepetition.OnSurface("component", 4, 2, 5d);

        var firstRow = placements.Take(4).Select(p => p.XMillimeters).ToArray();
        var secondRow = placements.Skip(4).Select(p => p.XMillimeters).ToArray();
        // Half a 5 mm spacing between the rows so the field never lines up into visible grooves.
        Assert.Equal(2.5d, secondRow[0] - firstRow[0], 9);
    }

    [Fact]
    public void Repetition_OnSurface_RefusesAZeroSpacing()
    {
        Assert.Throws<DomainValidationException>(() => OrnamentRepetition.OnSurface("component", 4, 4, 0d));
    }

    [Fact]
    public void Repetition_OverTheInstanceCap_IsRefused()
    {
        Assert.Throws<DomainValidationException>(() => OrnamentRepetition.Linear("component", 5000, 3d));
    }

    [Fact]
    public void MirrorMeshX_FlipsHandednessAndReversesWinding()
    {
        var source = OrnamentMeshPrimitives.Torus(2d, 0.4d, 32, 10);

        var mirrored = OrnamentRepetition.MirrorMeshX(source);

        Assert.True(mirrored.IsClosedManifold());
        Assert.True(mirrored.VolumeCubicMillimeters() > 0d);
        Assert.Equal(source.VolumeCubicMillimeters(), mirrored.VolumeCubicMillimeters(), 6);
    }

    [Fact]
    public void InvalidPlacement_IsDetectedForAnUnrotatableInstance()
    {
        var placements = new[] { new OrnamentPlacement("component", 0, 0d, 0d, 0d, double.NaN, false) };

        Assert.NotEmpty(OrnamentRepetition.FindCollisions(placements, 1.5d));
    }

    // ---------------------------------------------------------------- templates

    [Fact]
    public void TemplateLibrary_OffersBuiltInsForEveryCategory()
    {
        var library = new OrnamentTemplateLibrary();

        Assert.NotEmpty(library.List(category: OrnamentCategory.Earring));
        Assert.NotEmpty(library.List(category: OrnamentCategory.Pendant));
        Assert.NotEmpty(library.List(category: OrnamentCategory.Necklace));
        Assert.All(library.List(), template => Assert.True(template.IsBuiltIn));
    }

    [Fact]
    public void TemplateRoundTrip_ReinstantiatesGenuineGeometry()
    {
        var library = new OrnamentTemplateLibrary();
        var summary = library.List(category: OrnamentCategory.Earring).First();
        var template = library.Get(summary.TemplateId);

        var component = template.Components[0].Instantiate(template.TemplateId);
        var generated = Engine.Generate(component);

        Assert.True(generated.Result.IsValid);
        Assert.All(generated.Result.Parts, part => Assert.True(Closed(part.Mesh), part.Label));
    }

    [Fact]
    public void TemplateDuplicate_IsDetected()
    {
        var library = new OrnamentTemplateLibrary();
        var template = library.Get(library.List(category: OrnamentCategory.Pendant).First().TemplateId);

        Assert.True(library.IsDuplicate(template));
    }

    [Fact]
    public void CorruptTemplateData_ReturnsNullInsteadOfThrowing()
    {
        Assert.Null(OrnamentPersistence.Deserialize("{ not valid json "));
    }

    [Fact]
    public void UserTemplates_AreSeparatedFromBuiltIns()
    {
        var library = new OrnamentTemplateLibrary();
        var source = library.Get(library.List(category: OrnamentCategory.Earring).First().TemplateId);
        var saved = library.SaveNew(OrnamentTemplate.FromDesign(
            OrnamentDesign.Create("User", OrnamentCategory.Earring)
                .Add(new OrnamentComponent(Guid.NewGuid().ToString("N"), "Mine", OrnamentComponentRole.Body,
                    OrnamentSide.Left, EarringConfiguration.Default(EarringStyle.Hoop))),
            "My hoop", "Earrings"));

        Assert.DoesNotContain(library.List(builtInOnly: true), template => template.TemplateId == saved.TemplateId);
        Assert.Contains(library.List(), template => template.TemplateId == saved.TemplateId);
        Assert.True(library.Remove(saved.TemplateId));
        // A built-in template cannot be removed by the user.
        Assert.False(library.Remove(source.TemplateId));
    }

    // ---------------------------------------------------------------- resilience

    [Fact]
    public void FailedEdit_KeepsTheLastValidGeometry()
    {
        var manager = new OrnamentComponentManager(Engine);
        manager.NewDesign("Resilience", OrnamentCategory.Earring);
        var component = Component(OrnamentCategory.Earring, EarringConfiguration.Default(EarringStyle.Drop),
            OrnamentSide.Left);
        var added = manager.Add(component);
        Assert.True(added.Succeeded);
        var validVolume = manager.Geometry(component.ComponentId)!.MetalVolumeCubicMillimeters;
        Assert.True(validVolume > 0d);

        // A post 500 mm long is outside the (0, 30] mm limit and cannot generate.
        var outcome = manager.Edit(component.ComponentId, EarringConfiguration.Default(EarringStyle.Drop) with
        {
            PostLengthMillimeters = 500d
        });

        Assert.False(outcome.Succeeded);
        Assert.True(outcome.PreviousModelPreserved);
        Assert.Equal(validVolume, manager.Geometry(component.ComponentId)!.MetalVolumeCubicMillimeters, 6);
    }

    [Fact]
    public void Undo_RestoresThePreviousValidComponent()
    {
        var manager = new OrnamentComponentManager(Engine);
        manager.NewDesign("Undo", OrnamentCategory.Earring);
        var original = Component(OrnamentCategory.Earring, EarringConfiguration.Default(EarringStyle.Stud),
            OrnamentSide.Left);
        manager.Add(original);
        manager.Edit(original.ComponentId, EarringConfiguration.Default(EarringStyle.Hoop) with
        {
            HoopDiameterMillimeters = 40d
        });
        var hoopVolume = manager.Geometry(original.ComponentId)!.MetalVolumeCubicMillimeters;

        Assert.True(manager.Undo());

        var restored = manager.Geometry(original.ComponentId)!.MetalVolumeCubicMillimeters;
        Assert.NotEqual(hoopVolume, restored, 6);
    }

    // ---------------------------------------------------------------- typed commands

    [Fact]
    public void Compiler_CompilesTheAcceptanceRequestExactly()
    {
        var compiler = new OrnamentCommandCompiler(Engine);

        var plan = compiler.Interpret(
            "18 mm drop earrings with oval gemstones, decorative connectors, push-back fittings",
            Guid.NewGuid().ToString("N"), "test");
        var result = compiler.Compile(plan);

        Assert.True(result.Succeeded, result.Summary);
        var step = Assert.Single(result.Steps);
        var earring = Assert.IsType<EarringConfiguration>(step.Component.Configuration);
        Assert.Equal(EarringStyle.Drop, earring.Style);
        Assert.Equal(EarringBackStyle.PushBack, earring.BackStyle);
        Assert.Equal(18d, earring.Dimensions.HeightMillimeters, 3);
        // A single measurement controls height; the category's own proportion sets width.
        Assert.Equal(12d, earring.Dimensions.WidthMillimeters, 3);
        Assert.Equal(StoneSeatShape.Oval, earring.StoneSeat);
        Assert.True(earring.AddDropConnector);
        Assert.NotNull(result.Design);
    }

    [Fact]
    public void Compiler_RefusesARequestItCannotClassify()
    {
        var compiler = new OrnamentCommandCompiler(Engine);

        Assert.Throws<DomainValidationException>(() =>
            compiler.Interpret("a plain gold ring", Guid.NewGuid().ToString("N"), "test"));
    }

    [Fact]
    public void Compiler_RefusesARequestForTheWrongWorkspace()
    {
        var compiler = new OrnamentCommandCompiler(Engine);

        Assert.Throws<DomainValidationException>(() => compiler.Interpret(
            "18 mm drop earrings", Guid.NewGuid().ToString("N"), "test", OrnamentCategory.Pendant));
    }

    [Fact]
    public void Compiler_RejectsAPlanWhoseGeometryIsInvalid()
    {
        var compiler = new OrnamentCommandCompiler(Engine);
        var command = new OrnamentCommand(OrnamentCommandKind.CreateEarring, Guid.NewGuid().ToString("N"),
            new Dictionary<string, string> { ["height"] = "900" });
        var plan = new OrnamentCommandPlan(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"),
            OrnamentCategory.Earring, new[] { command }, "test");

        var result = compiler.Compile(plan);

        Assert.False(result.Succeeded);
        Assert.Null(result.Design);
        Assert.Contains(result.Issues, issue => issue.Severity == GeometryValidationSeverity.Error);
    }

    [Fact]
    public void Command_RejectsANonNumericParameter()
    {
        Assert.Throws<DomainValidationException>(() =>
            new OrnamentCommand(OrnamentCommandKind.CreateEarring, Guid.NewGuid().ToString("N"),
                new Dictionary<string, string> { ["height"] = "eighteen" }));
    }

    [Fact]
    public void Command_RejectsAFreeFormIdentifier()
    {
        Assert.Throws<DomainValidationException>(() =>
            new OrnamentCommand(OrnamentCommandKind.CreateEarring, "not-an-id"));
    }

    [Fact]
    public void Plan_RejectsTwoCommandsOnTheSameComponent()
    {
        var id = Guid.NewGuid().ToString("N");

        Assert.Throws<DomainValidationException>(() => new OrnamentCommandPlan(
            Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), OrnamentCategory.Earring,
            new[]
            {
                new OrnamentCommand(OrnamentCommandKind.CreateEarring, id),
                new OrnamentCommand(OrnamentCommandKind.CreatePendant, id)
            }, "test"));
    }

    [Fact]
    public void Plan_RejectsMoreThanTheStepCap()
    {
        var commands = Enumerable.Range(0, OrnamentCommandPlan.MaximumSteps + 1)
            .Select(_ => new OrnamentCommand(OrnamentCommandKind.CreateEarring, Guid.NewGuid().ToString("N")))
            .ToArray();

        Assert.Throws<DomainValidationException>(() => new OrnamentCommandPlan(
            Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), OrnamentCategory.Earring, commands, "test"));
    }
}
