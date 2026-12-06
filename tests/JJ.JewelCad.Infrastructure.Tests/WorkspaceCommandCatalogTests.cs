using JJ.JewelCad.RhinoPlugin.Workspace;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class WorkspaceCommandCatalogTests
{
    [Fact]
    public void EveryEntryHasAnExplicitAvailabilityMessage()
    {
        Assert.All(WorkspaceCommandCatalog.Items, item => Assert.False(string.IsNullOrWhiteSpace(item.Availability)));
        Assert.Equal(WorkspaceCommandCatalog.Items.Count,
            WorkspaceCommandCatalog.Items.Select(c => c.Category + "/" + c.Name).Distinct().Count());
    }
    [Fact]
    public void OnlyThreeTypedNonGeometryActionsAreEnabled()
    {
        var enabled = WorkspaceCommandCatalog.Items.Where(c => c.Action is not null).ToArray();
        Assert.Equal(3, enabled.Length);
        Assert.All(enabled, item => Assert.True(item.Action is WorkspaceAction.Redraw or WorkspaceAction.ZoomExtents or WorkspaceAction.Deselect));
    }
    [Fact]
    public void UnfinishedJewelleryToolsAreExplicitlyUnavailable()
    {
        Assert.All(WorkspaceCommandCatalog.Items.Where(c => c.Action is null), item =>
            Assert.True(item.Availability.Contains("Unavailable", StringComparison.OrdinalIgnoreCase) ||
                        item.Availability.StartsWith("Use Rhino", StringComparison.Ordinal)));
    }
}
