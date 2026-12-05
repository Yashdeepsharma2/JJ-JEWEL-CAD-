using JJ.JewelCad.Contracts;
using JJ.JewelCad.Customer;
using JJ.JewelCad.Domain.Materials;
using Xunit;

namespace JJ.JewelCad.Customer.Tests;

/// <summary>
/// Tests for the Material Editor.
///
/// The two things under test are the ones that would be wrong in a way a user could not see: that no material reaches the
/// document without approval, and that the editor never displays a parameter the renderer did not receive.
/// </summary>
public sealed class MaterialWorkspaceTests
{
    private static MaterialAppearanceCatalogue Catalogue() => MaterialAppearanceCatalogue.CreateDefault();

    // ------------------------------------------------------------------ the approval gate

    [Fact]
    public void PreparingAnAssignmentDoesNotApplyAnything()
    {
        var sent = 0;
        var workspace = new MaterialWorkspaceViewModel(Catalogue(),
            (_, _) => { sent++; return Task.FromResult<RhinoMaterialResult?>(null); });

        workspace.SelectById(MetalAppearances.YellowGoldPolishedId);
        workspace.TargetObjectIds.Add("a1b2c3d4e5f60718293a4b5c6d7e8f90");
        workspace.AssignCommand.Execute(null);

        Assert.NotNull(workspace.PendingApplication);
        Assert.Equal(0, sent);
    }

    [Fact]
    public async Task ApprovingSendsThePendingApplication()
    {
        RhinoMaterialRequest? captured = null;
        var workspace = new MaterialWorkspaceViewModel(Catalogue(),
            (request, _) =>
            {
                captured = request;
                return Task.FromResult<RhinoMaterialResult?>(Applied(request));
            });

        workspace.SelectById(MetalAppearances.YellowGoldPolishedId);
        workspace.TargetObjectIds.Add("a1b2c3d4e5f60718293a4b5c6d7e8f90");
        workspace.AssignCommand.Execute(null);

        await workspace.ApprovePendingCommand.ExecuteAsync(CancellationToken.None);

        Assert.NotNull(captured);
        Assert.Equal(RhinoMaterialOperationKind.Apply, captured!.Operation);
        Assert.Equal(MetalAppearances.YellowGoldPolishedId, captured.Application!.AppearanceId);

        // A confirmed change clears the proposal; otherwise the user could approve the same thing twice.
        Assert.Null(workspace.PendingApplication);
    }

    [Fact]
    public async Task ANullResultIsNotReportedAsASuccess()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue(),
            (_, _) => Task.FromResult<RhinoMaterialResult?>(null));

        workspace.SelectById(MetalAppearances.YellowGoldPolishedId);
        workspace.TargetObjectIds.Add("a1b2c3d4e5f60718293a4b5c6d7e8f90");
        workspace.AssignCommand.Execute(null);

        await workspace.ApprovePendingCommand.ExecuteAsync(CancellationToken.None);

        Assert.Contains("not confirmed", workspace.StatusMessage, StringComparison.OrdinalIgnoreCase);

        // The proposal must survive, because nothing is known to have changed.
        Assert.NotNull(workspace.PendingApplication);
    }

    [Fact]
    public void AnAssignmentWithoutTargetsIsRefusedBeforeItBecomesPending()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue(),
            (_, _) => Task.FromResult<RhinoMaterialResult?>(null));
        workspace.SelectById(MetalAppearances.YellowGoldPolishedId);

        workspace.AssignCommand.Execute(null);

        Assert.Null(workspace.PendingApplication);
        Assert.Contains("Select at least one object", workspace.StatusMessage);
    }

    [Fact]
    public void TheApprovalPromptSaysNothingHasChangedYet()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue(), (_, _) => Task.FromResult<RhinoMaterialResult?>(null));
        workspace.SelectById(MetalAppearances.PlatinumPolishedId);
        workspace.TargetObjectIds.Add("a1b2c3d4e5f60718293a4b5c6d7e8f90");
        workspace.AssignCommand.Execute(null);

        Assert.Contains("Nothing is changed until you approve", workspace.ApprovalPrompt);
        Assert.False(workspace.PendingApprovalIsAiProposed);
    }

    [Fact]
    public void AnAiProposalIsLabelledAsTheAssistants()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue(), (_, _) => Task.FromResult<RhinoMaterialResult?>(null));
        var appearance = Catalogue().LatestVersionOf(MetalAppearances.RoseGoldPolishedId)!;

        workspace.ProposeAiRecommendation(appearance, new[] { "a1b2c3d4e5f60718293a4b5c6d7e8f90" },
            "the brief mentions rose gold");

        Assert.True(workspace.PendingApprovalIsAiProposed);
        Assert.Contains("The assistant proposes", workspace.ApprovalPrompt);

        // An AI proposal is still only a proposal: nothing has been sent.
        Assert.NotNull(workspace.PendingApplication);
    }

    [Fact]
    public void DiscardingAProposalChangesNothingAndSaysSo()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue(), (_, _) => Task.FromResult<RhinoMaterialResult?>(null));
        workspace.SelectById(MetalAppearances.PalladiumPolishedId);
        workspace.TargetObjectIds.Add("a1b2c3d4e5f60718293a4b5c6d7e8f90");
        workspace.AssignCommand.Execute(null);

        workspace.DiscardPendingCommand.Execute(null);

        Assert.Null(workspace.PendingApplication);
        Assert.Contains("Nothing was changed", workspace.StatusMessage);
    }

    // ------------------------------------------------------------------ no invented parameters

    [Fact]
    public void TheApplicationCarriesTheAppearancesOwnNumbers()
    {
        var catalogue = Catalogue();
        var appearance = catalogue.LatestVersionOf(MetalAppearances.RoseGoldPolishedId)!;

        var application = MaterialWorkspaceViewModel.ToApplication(appearance, new[] { "a1b2c3d4e5f60718293a4b5c6d7e8f90" });

        Assert.Equal(appearance.Shader.Diffuse.Red, application.DiffuseRed);
        Assert.Equal(appearance.Shader.Diffuse.Green, application.DiffuseGreen);
        Assert.Equal(appearance.Shader.Diffuse.Blue, application.DiffuseBlue);
        Assert.Equal(appearance.Shader.Reflectivity, application.Reflectivity);
        Assert.Equal(appearance.Shader.Roughness, application.Roughness);
        Assert.Equal(appearance.Shader.IndexOfRefraction, application.IndexOfRefraction);
        Assert.Equal(appearance.Version, application.AppearanceVersion);
    }

    [Fact]
    public void AMetalAppearanceKeepsAnIndexOfRefractionOfExactlyOne()
    {
        var appearance = Catalogue().LatestVersionOf(MetalAppearances.YellowGoldPolishedId)!;
        var application = MaterialWorkspaceViewModel.ToApplication(appearance, new[] { "a1b2c3d4e5f60718293a4b5c6d7e8f90" });

        // A metal has no meaningful dielectric IOR, and the wire refuses anything else for a metal.
        Assert.Equal(1d, application.IndexOfRefraction, 12);
    }

    [Fact]
    public void ADisclaimerIsAlwaysAvailableForTheSelection()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue());

        Assert.Contains("does and does not claim", workspace.SelectedDisclaimer);

        workspace.SelectById(GemstoneAppearances.DiamondId);

        Assert.NotNull(workspace.Selected);
        Assert.False(string.IsNullOrWhiteSpace(workspace.Selected!.Disclaimer));
        Assert.Contains("does not", workspace.Selected.Disclaimer, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ browsing

    [Fact]
    public void FilteringToMetalsExcludesStones()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue());
        var all = workspace.Presets.Count;

        workspace.Filter = MaterialCategoryFilter.Metal;

        Assert.True(all > workspace.Presets.Count);
        Assert.All(workspace.Presets, row => Assert.Equal("Metal", row.Category));
    }

    [Fact]
    public void FiltersAndSearchCombine()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue());
        workspace.Filter = MaterialCategoryFilter.Metal;
        workspace.SearchText = "rose";

        Assert.NotEmpty(workspace.Presets);
        Assert.All(workspace.Presets, row =>
        {
            Assert.Equal("Metal", row.Category);
            Assert.Contains("rose", row.Name, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void AnEmptySearchResultSaysSoRatherThanLookingLikeAnError()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue());
        workspace.SearchText = "unobtainium";

        Assert.Empty(workspace.Presets);
        Assert.Contains("No material matches", workspace.StatusMessage);
        Assert.Null(workspace.Selected);
    }

    [Fact]
    public void BuiltInPresetsCannotBeDeleted()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue());
        workspace.SelectById(MetalAppearances.YellowGoldPolishedId);

        Assert.False(workspace.Selected!.CanDelete);
    }

    [Fact]
    public void DuplicatingAPresetProducesADeletableUserCopy()
    {
        var workspace = new MaterialWorkspaceViewModel(Catalogue());
        workspace.SelectById(MetalAppearances.YellowGoldPolishedId);
        var originalId = workspace.Selected!.Id;

        workspace.DuplicateCommand.Execute(null);

        Assert.NotNull(workspace.Selected);
        Assert.NotEqual(originalId, workspace.Selected!.Id);
        Assert.True(workspace.Selected.CanDelete);

        // The copy is the same look, so the numbers must match the original.
        var original = Catalogue().LatestVersionOf(originalId)!;
        Assert.Equal(original.Shader.Diffuse.Red, workspace.Selected.Appearance.Shader.Diffuse.Red);
    }

    /// <summary>A result as the host would report one successful application.</summary>
    private static RhinoMaterialResult Applied(RhinoMaterialRequest request)
    {
        var state = new RhinoMaterialState(
            objectId: request.Application!.TargetObjectIds![0],
            materialName: "Yellow gold, polished",
            diffuseRed: request.Application.DiffuseRed,
            diffuseGreen: request.Application.DiffuseGreen,
            diffuseBlue: request.Application.DiffuseBlue,
            reflectivity: request.Application.Reflectivity,
            roughness: request.Application.Roughness,
            transparency: request.Application.Transparency,
            indexOfRefraction: request.Application.IndexOfRefraction,
            appearanceId: request.Application.AppearanceId,
            appearanceVersion: request.Application.AppearanceVersion,
            physicalMaterialId: null,
            physicalMaterialVersion: null,
            bumpTexturePath: null);

        return new RhinoMaterialResult(
            request.Operation,
            documentId: "doc-1",
            states: new[] { state },
            appliedCount: 1);
    }
}
