using JJ.JewelCad.Customer;
using JJ.JewelCad.Presentation;
using Xunit;

namespace JJ.JewelCad.Customer.Tests;

public sealed class ToolCategoryViewModelTests
{
    [Fact]
    public void SearchFiltersToolsAndExpandsMatchingCategory()
    {
        var point = new ToolItemViewModel("Draft point brief", "Prefill a point plan brief.", "origin reference", new RelayCommand(() => { }));
        var sphere = new ToolItemViewModel("Draft sphere brief", "Prefill a sphere plan brief.", "marker radius", new RelayCommand(() => { }));
        var category = new ToolCategoryViewModel("Plan templates", "Jewellery CAD templates", new[] { point, sphere });

        category.ApplyFilter("sphere");

        Assert.True(category.IsVisible);
        Assert.True(category.IsExpanded);
        Assert.False(point.IsVisible);
        Assert.True(sphere.IsVisible);
    }

    [Fact]
    public void UnimplementedToolHasNoExecutableCommand()
    {
        var unavailable = new ToolItemViewModel(
            "Pavé layout",
            "Repeated stone placement is not implemented.",
            "stones",
            unavailableReason: "Not implemented — no executable command is available.");

        Assert.False(unavailable.IsImplemented);
        Assert.False(unavailable.IsEnabled);
        Assert.True(unavailable.AvailabilityText.Contains("Not implemented", StringComparison.Ordinal));
    }
}
