using JJ.JewelCad.Customer;
using Xunit;

namespace JJ.JewelCad.Customer.Tests;

public sealed class WindowPlacementStateTests
{
    [Fact]
    public void DefaultPlacementIsValid()
    {
        Assert.True(WindowPlacementState.Default.IsValid);
    }

    [Fact]
    public void PlacementRejectsInvalidWindowDimensions()
    {
        Assert.False(WindowPlacementState.Default with { Width = 959 }.IsValid);
        Assert.False(WindowPlacementState.Default with { Width = 8_001 }.IsValid);
        Assert.False(WindowPlacementState.Default with { Height = 649 }.IsValid);
        Assert.False(WindowPlacementState.Default with { Height = 6_001 }.IsValid);
        Assert.False(WindowPlacementState.Default with { Width = double.NaN }.IsValid);
        Assert.False(WindowPlacementState.Default with { Height = double.PositiveInfinity }.IsValid);
    }

    [Fact]
    public void PlacementRejectsInvalidPanelWidthsAndOffRangeCoordinates()
    {
        Assert.False(WindowPlacementState.Default with { ToolsPanelWidth = 209 }.IsValid);
        Assert.False(WindowPlacementState.Default with { ToolsPanelWidth = 481 }.IsValid);
        Assert.False(WindowPlacementState.Default with { AiPanelWidth = 299 }.IsValid);
        Assert.False(WindowPlacementState.Default with { AiPanelWidth = 561 }.IsValid);
        Assert.False(WindowPlacementState.Default with { Left = double.NaN }.IsValid);
        Assert.False(WindowPlacementState.Default with { Top = 100_001 }.IsValid);
    }
}
