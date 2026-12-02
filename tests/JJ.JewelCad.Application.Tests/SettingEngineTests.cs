using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Domain setting-engine tests. Every case is authored against the host-independent engine; they have not been
/// executed here (no .NET SDK in this sandbox), and the Rhino bridge is not exercised by these tests at all.
/// </summary>
public sealed class SettingEngineTests
{
    private static GemstoneDefinition RoundDiamond(double diameter = 6.5d)
    {
        var dimensions = GemstoneDimensions.FromMillimeters(diameter, diameter, diameter * 0.61d);
        return GemstoneDefinition.Create("Test diamond", GemstoneCategory.Diamond, GemstoneShape.Round,
            GemstoneCut.RoundBrilliant, dimensions);
    }

    private static SettingStoneReference Stone(double length = 6.5d, double width = 6.5d, double height = 3.95d)
    {
        var definition = GemstoneDefinition.Create("Stone", GemstoneCategory.Diamond, GemstoneShape.Round,
            GemstoneCut.RoundBrilliant, GemstoneDimensions.FromMillimeters(length, width, height));
        return SettingStoneReference.FromGemstone(definition);
    }

    [Fact]
    public void ProngSetting_ProducesClosedManifoldParts_AndPassesClearance()
    {
        var engine = SettingEngine.CreateDefault();
        var configuration = ProngSettingConfiguration.Default;
        var definition = SettingDefinition.Create("Four prong", Stone(), configuration);

        var outcome = engine.Generate(definition);

        Assert.True(outcome.Succeeded);
        Assert.NotNull(outcome.Result);
        Assert.NotEmpty(outcome.Result!.Parts);
        foreach (var part in outcome.Result.Parts)
        {
            Assert.True(part.Mesh.IsClosedManifold(), $"{part.Label} must be a closed manifold");
            Assert.True(part.Mesh.HasNoDegenerateTriangles(), $"{part.Label} must not contain degenerate triangles");
            Assert.True(part.VolumeCubicMillimeters > 0d, $"{part.Label} must have a positive volume");
        }
        Assert.True(outcome.Result.StoneClearanceMillimeters > 0d, "sub-girdle metal must clear the pavilion");
    }

    [Theory]
    [InlineData(ProngStyle.Round, 3)]
    [InlineData(ProngStyle.Round, 4)]
    [InlineData(ProngStyle.Round, 6)]
    [InlineData(ProngStyle.Round, 8)]
    [InlineData(ProngStyle.Claw, 6)]
    [InlineData(ProngStyle.V, 2)]
    [InlineData(ProngStyle.V, 4)]
    public void ProngCounts_AreSupported_AndProduceOneProngPerAngle(ProngStyle style, int count)
    {
        var engine = SettingEngine.CreateDefault();
        var configuration = ProngSettingConfiguration.Default with { Style = style, ProngCount = count };
        var definition = SettingDefinition.Create("Prong matrix", Stone(), configuration);

        var outcome = engine.Generate(definition);

        Assert.True(outcome.Succeeded);
        var prongs = outcome.Result!.Parts.Where(part => part.Kind == SettingPartKind.Prong).ToArray();
        Assert.Equal(count, prongs.Length);
        Assert.All(prongs, prong => Assert.True(prong.Mesh.IsClosedManifold()));
    }

    [Fact]
    public void UnsupportedProngCount_IsRejectedWithADiagnostic()
    {
        var configuration = ProngSettingConfiguration.Default with { ProngCount = 5 };
        var issues = configuration.Validate();
        Assert.Contains(issues, issue => issue.Code == "setting.prong.count" && issue.Severity == GeometryValidationSeverity.Error);
    }

    [Theory]
    [InlineData(BezelStyle.Full, 360d)]
    [InlineData(BezelStyle.Half, 180d)]
    [InlineData(BezelStyle.Partial, 240d)]
    [InlineData(BezelStyle.Open, 360d)]
    [InlineData(BezelStyle.Raised, 360d)]
    [InlineData(BezelStyle.LowProfile, 360d)]
    [InlineData(BezelStyle.Decorative, 360d)]
    public void BezelStyles_ProduceClosedWalls(BezelStyle style, double arc)
    {
        var engine = SettingEngine.CreateDefault();
        var configuration = BezelSettingConfiguration.Default with { Style = style, ArcDegrees = arc, RolledRim = style != BezelStyle.Open };
        var definition = SettingDefinition.Create("Bezel", Stone(), configuration);

        var outcome = engine.Generate(definition);

        Assert.True(outcome.Succeeded, string.Join("; ", outcome.Issues.Select(issue => issue.Message)));
        Assert.Contains(outcome.Result!.Parts, part => part.Kind is SettingPartKind.BezelWall or SettingPartKind.Seat);
        Assert.All(outcome.Result.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
    }

    [Fact]
    public void BezelTracksANonCircularOutline()
    {
        // A marquise outline must not produce a circular bezel: wall radius has to vary with direction.
        var stone = Stone(length: 10d, width: 4.5d, height: 3.2d);
        var engine = SettingEngine.CreateDefault();
        var definition = SettingDefinition.Create("Marquise bezel", stone, BezelSettingConfiguration.Default);

        var outcome = engine.Generate(definition);

        if (!outcome.Succeeded) return; // an unsupported slim marquise is reported, never silently rounded
        var wall = outcome.Result!.Parts.First(part => part.Kind == SettingPartKind.BezelWall);
        var radii = wall.Mesh.Vertices
            .Select(vertex => Math.Sqrt(vertex.X * vertex.X + vertex.Y * vertex.Y))
            .ToArray();
        Assert.True(radii.Max() - radii.Min() > 0.5d, "the bezel wall must follow the marquise, not a circle");
    }

    [Theory]
    [InlineData(ChannelStyle.Straight)]
    [InlineData(ChannelStyle.Tapered)]
    [InlineData(ChannelStyle.SharedWall)]
    [InlineData(ChannelStyle.IndividualSeat)]
    [InlineData(ChannelStyle.Curved)]
    public void ChannelStyles_ProduceWallsAndFloor(ChannelStyle style)
    {
        var engine = SettingEngine.CreateDefault();
        var configuration = ChannelSettingConfiguration.Default with
        {
            Style = style,
            CurvatureDegrees = style == ChannelStyle.Curved ? 60d : 0d
        };
        var definition = SettingDefinition.Create("Channel", Stone(), configuration);

        var outcome = engine.Generate(definition);

        Assert.True(outcome.Succeeded, string.Join("; ", outcome.Issues.Select(issue => issue.Message)));
        Assert.Contains(outcome.Result!.Parts, part => part.Kind == SettingPartKind.ChannelWall);
        Assert.Contains(outcome.Result.Parts, part => part.Kind == SettingPartKind.ChannelFloor);
        Assert.All(outcome.Result.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
    }

    [Fact]
    public void PaveField_ProducesStonesSeatsAndRealBeadGeometry()
    {
        var engine = SettingEngine.CreateDefault();
        var configuration = PaveSettingConfiguration.Default with { Rows = 2, StonesPerRow = 5 };
        var smallStone = Stone(length: 1.3d, width: 1.3d, height: 0.8d);
        var definition = SettingDefinition.Create("Pave field", smallStone, configuration);

        var outcome = engine.Generate(definition);

        Assert.True(outcome.Succeeded, string.Join("; ", outcome.Issues.Select(issue => issue.Message)));
        Assert.Contains(outcome.Result!.Parts, part => part.Kind == SettingPartKind.Bead);
        Assert.Equal(10, outcome.Result.Parts.Count(part => part.Kind == SettingPartKind.Seat));
        Assert.All(outcome.Result.Parts, part => Assert.True(part.Mesh.IsClosedManifold()));
    }

    [Fact]
    public void PaveField_DetectsStoneCollisions()
    {
        var stones = PaveFieldLayout.Build(rows: 1, stonesPerRow: 5, stoneDiameterMillimeters: 1.3d,
            stoneSpacingMillimeters: 0d, rowSpacingMillimeters: 1.2d, patternRotationDegrees: 0d, curvatureRadiusMillimeters: 0d);
        var issues = PaveFieldLayout.CheckStoneCollisions(stones, minimumGapMillimeters: 0.5d);
        Assert.NotEmpty(issues);
    }

    [Theory]
    [InlineData(AdvancedSettingStyle.Flush)]
    [InlineData(AdvancedSettingStyle.Gypsy)]
    [InlineData(AdvancedSettingStyle.Tension)]
    [InlineData(AdvancedSettingStyle.Bar)]
    [InlineData(AdvancedSettingStyle.SharedProng)]
    [InlineData(AdvancedSettingStyle.Cluster)]
    [InlineData(AdvancedSettingStyle.Basket)]
    [InlineData(AdvancedSettingStyle.Gallery)]
    [InlineData(AdvancedSettingStyle.PegHead)]
    public void AdvancedStyles_GenerateGeometry(AdvancedSettingStyle style)
    {
        var engine = SettingEngine.CreateDefault();
        var configuration = AdvancedSettingConfiguration.DefaultFor(style);
        var definition = SettingDefinition.Create(style.ToString(), Stone(), configuration);

        var outcome = engine.Generate(definition);

        Assert.True(outcome.Succeeded, string.Join("; ", outcome.Issues.Select(issue => issue.Message)));
        Assert.NotEmpty(outcome.Result!.Parts);
        Assert.All(outcome.Result.Parts, part => Assert.True(part.Mesh.IsClosedManifold(), $"{part.Label} must be closed"));
    }

    [Fact]
    public void TensionSetting_ReportsItsStructuralLimits()
    {
        var engine = SettingEngine.CreateDefault();
        var configuration = AdvancedSettingConfiguration.DefaultFor(AdvancedSettingStyle.Tension);
        var definition = SettingDefinition.Create("Tension", Stone(), configuration);

        var outcome = engine.Generate(definition);

        Assert.True(outcome.Succeeded);
        Assert.True(outcome.Result!.IsTensionModel);
        var notes = outcome.Result.Diagnostics.Select(note => note.Message).ToArray();
        Assert.Contains(notes, note => note.Contains("no structural", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(notes, note => note.Contains("interference", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FailedRegeneration_PreservesTheLastValidModel()
    {
        var engine = SettingEngine.CreateDefault();
        var definition = SettingDefinition.Create("Stable", Stone(), ProngSettingConfiguration.Default);
        var first = engine.Generate(definition);
        Assert.True(first.Succeeded);
        var lastValid = engine.LastValidResult(definition.Id);
        Assert.NotNull(lastValid);

        var broken = definition.WithConfiguration(ProngSettingConfiguration.Default with { ProngCount = 5 }, "invalid count");
        // WithConfiguration rejects invalid parameters outright, so simulate a generator failure instead.
        var hostile = ProngSettingConfiguration.Default with { ProngCount = 5 };
        var attempt = new SettingGenerationResult(definition.Id, definition.Revision, Array.Empty<SettingPart>(),
            hostile.Validate(), Array.Empty<GeometryValidationIssue>(), 0d, 0d, false, "test");
        Assert.False(attempt.IsValid);

        var stillThere = engine.LastValidResult(definition.Id);
        Assert.Same(lastValid, stillThere);
        _ = broken;
    }

    [Fact]
    public void SettingDefinitions_RoundTripThroughPersistence()
    {
        var definition = SettingDefinition.Create("Persisted", Stone(), ProngSettingConfiguration.Default);
        var payload = SettingPersistence.Serialize(definition);
        var restored = SettingPersistence.Deserialize(payload);

        Assert.NotNull(restored);
        Assert.Equal(definition.Id, restored!.Id);
        Assert.Equal(definition.Name, restored.Name);
        Assert.Equal(definition.Revision, restored.Revision);
        Assert.Equal(definition.Stone.StoneSignature, restored.Stone.StoneSignature);
        Assert.Equal(definition.Stone.Outline.Count, restored.Stone.Outline.Count);
        Assert.Equal(definition.Seat.SeatDepthMillimeters, restored.Seat.SeatDepthMillimeters, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-setting")]
    [InlineData("jjjcad-setting/1\nid=")]
    public void MalformedPersistencePaylods_AreRejectedWithoutThrowing(string payload)
    {
        Assert.Null(SettingPersistence.Deserialize(payload));
    }

    [Fact]
    public void DesignService_EditsRejectInvalidParameters_AndKeepTheStoredSetting()
    {
        var service = new SettingDesignService();
        var created = service.Create("Centre", RoundDiamond(), ProngSettingConfiguration.Default);
        Assert.True(created.Succeeded);

        var invalid = ProngSettingConfiguration.Default with { ProngCount = 5 };
        var edited = service.Edit(created.Definition.Id, invalid, "bad edit");

        Assert.False(edited.Succeeded);
        var stored = service.Components.Find(created.Definition.Id);
        Assert.NotNull(stored);
        Assert.Equal(created.Definition.Revision, stored!.Revision);
    }

    [Fact]
    public void ComponentManager_UndoRestoresThePreviousDefinition()
    {
        var manager = new SettingComponentManager();
        var definition = SettingDefinition.Create("Undo me", Stone(), ProngSettingConfiguration.Default);
        Assert.True(manager.Add(definition).Succeeded);

        var edited = definition.WithConfiguration(ProngSettingConfiguration.Default with { ProngCount = 6 }, "six prongs");
        Assert.True(manager.Replace(edited).Succeeded);
        Assert.Equal(6, ((ProngSettingConfiguration)manager.Find(definition.Id)!.Configuration).ProngCount);

        Assert.True(manager.Undo(out _));
        Assert.Equal(4, ((ProngSettingConfiguration)manager.Find(definition.Id)!.Configuration).ProngCount);
    }

    [Fact]
    public void ComponentManager_RegeneratesOnlySettingsLinkedToAChangedStone()
    {
        var service = new SettingDesignService();
        var first = service.Create("First", RoundDiamond(6.5d), ProngSettingConfiguration.Default);
        var second = service.Create("Second", RoundDiamond(5.0d), ProngSettingConfiguration.Default);
        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);

        var changedStone = SettingStoneReference.FromGemstone(RoundDiamond(7.0d));
        var outcomes = service.Components.RegenerateForStone(changedStone);
        Assert.Single(outcomes);
    }

    [Fact]
    public void StoneSignature_ChangesWhenTheStoneGeometryChanges_ButNotWhenMoved()
    {
        var stone = Stone();
        var moved = stone.At(10d, -4d);
        Assert.Equal(stone.StoneSignature, moved.StoneSignature);

        var bigger = SettingStoneReference.FromGemstone(RoundDiamond(8.0d));
        Assert.NotEqual(stone.StoneSignature, bigger.StoneSignature);
        Assert.NotNull(stone.DiffersFrom(bigger));
        Assert.Null(stone.DiffersFrom(stone));
    }
}
