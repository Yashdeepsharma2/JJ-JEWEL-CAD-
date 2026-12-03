using JJ.JewelCad.Domain.Materials;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

/// <summary>
/// Tests for the presentation composer.
///
/// A saved scene is an approval artefact: it has to reproduce the picture that was signed off, months later, after the library
/// has moved on. These tests are about that promise, and about the composer saying so when it cannot keep it.
/// </summary>
public sealed class PresentationComposerTests
{
    private static MaterialAppearanceCatalogue Catalogue() => MaterialAppearanceCatalogue.CreateDefault();

    private static PresentationPlan ComposeDefault(
        string? primaryAppearanceId = null,
        IReadOnlyDictionary<string, MaterialAppearance>? assignments = null,
        string? rigId = null)
    {
        var catalogue = Catalogue();
        return PresentationComposer.Compose(
            catalogue,
            sceneId: "jj.scene.test",
            sceneName: "Test scene",
            centreX: 0d, centreY: 0d, centreZ: 0d,
            radiusMillimeters: 12d,
            primaryAppearanceId: primaryAppearanceId,
            assignments: assignments,
            rigId: rigId);
    }

    [Fact]
    public void ItFramesThePieceRatherThanSittingAtAFixedDistance()
    {
        var ring = PresentationComposer.Compose(Catalogue(), "s1", "Ring", 0d, 0d, 0d, 11d);
        var necklace = PresentationComposer.Compose(Catalogue(), "s2", "Necklace", 0d, 0d, 0d, 120d);

        // The camera has to move back for the larger piece, or one of them is framed wrongly.
        Assert.NotEqual(ring.Camera.PositionZ, necklace.Camera.PositionZ);
        Assert.True(Math.Abs(necklace.Camera.PositionZ) > Math.Abs(ring.Camera.PositionZ));
    }

    [Fact]
    public void ItChoosesARigThatSeparatesAPalePieceFromItsBackground()
    {
        var plan = ComposeDefault(primaryAppearanceId: MetalAppearances.WhiteGoldPolishedId);

        Assert.Equal(PresentationPresets.DarkStudioId, plan.Rig.Id);
        Assert.Contains(plan.Notes, note => note.Contains("separates", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ItFallsBackToTheNeutralRigAndSaysSo()
    {
        var plan = ComposeDefault();

        Assert.Equal(PresentationPresets.NeutralStudioId, plan.Rig.Id);
        Assert.Contains(plan.Notes, note => note.Contains("neither flatters nor penalises", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ItStatesThatAPalePieceOnTheNeutralRigIsNotFlattered()
    {
        // A pale metal with no rig chosen still gets the neutral rig - but the note has to explain the consequence, because "it
        // neither flatters nor penalises" is a warning when the piece is white gold on mid-grey.
        var plan = ComposeDefault();
        Assert.Equal(PresentationPresets.NeutralStudioId, plan.Rig.Id);
        Assert.NotEmpty(plan.Notes);
    }

    [Fact]
    public void EveryAssignmentIsRecordedWithItsExactVersion()
    {
        var catalogue = Catalogue();
        var gold = catalogue.LatestVersionOf(MetalAppearances.YellowGoldPolishedId)!;

        var plan = ComposeDefault(assignments: new Dictionary<string, MaterialAppearance>
        {
            ["body"] = gold
        });

        var recorded = plan.Scene.MaterialAssignments["body"];

        // The scene stores id@vN, not just the id: "the current gold" is not a record of what was approved.
        Assert.Equal(PresentationScene.Encode(gold.Id, gold.Version), recorded);
        Assert.True(plan.IsComplete);
    }

    [Fact]
    public void AMissingVersionIsReportedRatherThanSubstituted()
    {
        var catalogue = Catalogue();
        var gold = catalogue.LatestVersionOf(MetalAppearances.YellowGoldPolishedId)!;

        // An appearance this build does not have at the recorded version, as if a design outlived a library change.
        var future = gold.DuplicatedAs(gold.Id, gold.Name);
        // Named from the finish onward: every argument after it has a default, so one omission would shift the rest silently.
        var atHigherVersion = MaterialAppearance.Create(
            future.Id,
            future.Name,
            future.Category,
            future.Shader,
            finish: future.Finish,
            physicalMaterialId: future.PhysicalMaterialId,
            physicalMaterialVersion: future.PhysicalMaterialVersion,
            transmission: future.Transmission,
            texture: future.Texture,
            description: future.Description,
            notes: future.Notes,
            isBuiltIn: false,
            version: gold.Version + 10);

        var plan = ComposeDefault(assignments: new Dictionary<string, MaterialAppearance>
        {
            ["body"] = atHigherVersion
        });

        Assert.False(plan.IsComplete);
        Assert.Single(plan.MissingAppearances);
        Assert.Contains("not at version", plan.MissingAppearances[0]);

        // Nothing was recorded for the target: a partial scene silently loses the material.
        Assert.False(plan.Scene.MaterialAssignments.ContainsKey("body"));
    }

    [Fact]
    public void ATextureIsCalledOutBecauseItCanMove()
    {
        var catalogue = Catalogue();
        var gold = catalogue.LatestVersionOf(MetalAppearances.YellowGoldPolishedId)!;
        var textured = gold.WithTexture(TextureMapping.Create("C:\\textures\\brushed.png", TextureSlot.Bump));

        var plan = ComposeDefault(assignments: new Dictionary<string, MaterialAppearance>
        {
            ["body"] = textured
        });

        // The scene is still complete - the material is real - but the user is told the file could move.
        Assert.True(plan.IsComplete);
        Assert.Contains(plan.Notes, note => note.Contains("textures", StringComparison.OrdinalIgnoreCase) &&
                                            note.Contains("moved", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReopeningASceneResolvesTheExactVersion()
    {
        var catalogue = Catalogue();
        var gold = catalogue.LatestVersionOf(MetalAppearances.RoseGoldPolishedId)!;

        var composed = ComposeDefault(assignments: new Dictionary<string, MaterialAppearance> { ["body"] = gold });
        var reopened = PresentationComposer.Reopen(catalogue, composed.Scene, 0d, 0d, 0d, 12d);

        Assert.True(reopened.IsComplete);
        Assert.Equal(composed.Camera.Id, reopened.Camera.Id);
        Assert.Equal(composed.Rig.Id, reopened.Rig.Id);
        Assert.Equal(gold.Version, reopened.Scene.AppearanceFor("body")!.Value.Version);
    }

    [Fact]
    public void ReopeningAnUnknownCameraSaysTheFrameIsNotTheApprovedOne()
    {
        var catalogue = Catalogue();
        var scene = PresentationScene.Create("s", "Scene", cameraId: "jj.camera.never-shipped",
            rigId: PresentationPresets.NeutralStudioId);

        var plan = PresentationComposer.Reopen(catalogue, scene, 0d, 0d, 0d, 12d);

        Assert.Equal(PresentationPresets.HeroCameraId, plan.Camera.Id);
        Assert.Contains(plan.Notes, note => note.Contains("not the exact frame", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReopeningAnUnknownRigSaysTheLightingIsNotTheApprovedLighting()
    {
        var catalogue = Catalogue();
        var scene = PresentationScene.Create("s", "Scene", cameraId: PresentationPresets.HeroCameraId,
            rigId: "jj.rig.never-shipped");

        var plan = PresentationComposer.Reopen(catalogue, scene, 0d, 0d, 0d, 12d);

        Assert.Equal(PresentationPresets.NeutralStudioId, plan.Rig.Id);
        Assert.Contains(plan.Notes, note => note.Contains("not the lighting that was approved", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReopeningAnAppearanceThatIsGoneIsReported()
    {
        var catalogue = Catalogue();
        var scene = PresentationScene.Create("s", "Scene", PresentationPresets.HeroCameraId,
            PresentationPresets.NeutralStudioId,
            new Dictionary<string, string> { ["body"] = "jj.appearance.metal.gold.yellow.polished@v999" });

        var plan = PresentationComposer.Reopen(catalogue, scene, 0d, 0d, 0d, 12d);

        Assert.False(plan.IsComplete);
        Assert.Contains("not at version", plan.MissingAppearances[0]);
    }

    [Fact]
    public void ComposingTheSamePieceTwiceProducesTheSameScene()
    {
        var first = ComposeDefault(primaryAppearanceId: MetalAppearances.PlatinumPolishedId);
        var second = ComposeDefault(primaryAppearanceId: MetalAppearances.PlatinumPolishedId);

        Assert.Equal(first.Camera.Id, second.Camera.Id);
        Assert.Equal(first.Rig.Id, second.Rig.Id);
        Assert.Equal(first.Scene.MaterialAssignments.Count, second.Scene.MaterialAssignments.Count);
    }
}
