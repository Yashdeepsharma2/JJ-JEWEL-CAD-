using JJ.JewelCad.Application.Cad;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

public sealed class NativeCadCommandCatalogTests
{
    [Fact] public void ExecutableSubsetHasUniqueDiscoverableIds()
    {
        Assert.Equal(28, NativeCadCommandCatalog.Commands.Count);
        Assert.Equal(28, NativeCadCommandCatalog.Commands.Select(c => c.Id).Distinct().Count());
        Assert.All(NativeCadCommandCatalog.Commands, c => { Assert.Same(c, NativeCadCommandCatalog.Get(c.Id)); Assert.False(string.IsNullOrWhiteSpace(c.InputSchema)); });
    }
    [Fact] public void UnknownIdFailsClosed() => Assert.Throws<ArgumentException>(() => NativeCadCommandCatalog.Get((NativeCadCommandId)999));
    [Fact] public void NoDocumentDisablesEveryTool() => Assert.All(NativeCadCommandCatalog.Commands,
        c => Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(c.Id, false, "AdvancedGemstone", true)));
    [Theory] [InlineData(NativeCadCommandId.CreateProngSetting)] [InlineData(NativeCadCommandId.CreateFullBezel)]
    public void SettingToolsRequireManagedStoneAndMillimetres(NativeCadCommandId id)
    {
        Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(id, true, null, true));
        Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(id, true, "RingBand", true));
        Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(id, true, "AdvancedGemstone", false));
        Assert.Null(NativeCadCommandCatalog.UnavailableReason(id, true, "AdvancedGemstone", true));
    }
    [Fact] public void RingEditingRequiresRingSelection()
    {
        Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(NativeCadCommandId.EditRingDimensions, true, "AdvancedGemstone", true));
        Assert.Null(NativeCadCommandCatalog.UnavailableReason(NativeCadCommandId.EditRingDimensions, true, "RingBand", true));
    }
    [Fact] public void EveryDefinedNativeCommandHasOneRegistryRow()
    {
        Assert.Equal(Enum.GetValues<NativeCadCommandId>().OrderBy(id=>id),NativeCadCommandCatalog.Commands.Select(c=>c.Id).OrderBy(id=>id));
    }
    [Fact] public void AllUnitRestrictedCommandsRefuseNonMillimetres()
    {
        Assert.All(NativeCadCommandCatalog.Commands.Where(c=>c.MillimetresOnly),c=>Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(c.Id,true,c.SelectedCategory,false)));
    }
    [Fact] public void AllSelectionRestrictedCommandsRefuseMissingCategory()
    {
        Assert.All(NativeCadCommandCatalog.Commands.Where(c=>c.SelectedCategory is not null),c=>Assert.NotNull(NativeCadCommandCatalog.UnavailableReason(c.Id,true,null,true)));
    }
    [Fact] public void RegistryEntriesHaveNamesCategoriesAndSchemas()
    {
        Assert.All(NativeCadCommandCatalog.Commands,c=>{Assert.False(string.IsNullOrWhiteSpace(c.Name));Assert.False(string.IsNullOrWhiteSpace(c.Category));Assert.False(string.IsNullOrWhiteSpace(c.InputSchema));});
    }
}
