using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class StoneLayoutTests
{
    [Fact]
    public void RowPlacements_AreSymmetricAroundAzimuthZero()
    {
        var placements = StoneLayout.ComputeRowPlacements(2.0d, 5, 120d, 9.0d, 0.5d);

        Assert.Equal(5, placements.Count);
        Assert.Equal(0d, placements[2].AngleRadians, 10);
        Assert.Equal(-placements[0].AngleRadians, placements[4].AngleRadians, 10);
        Assert.Equal(-placements[1].AngleRadians, placements[3].AngleRadians, 10);
        // All stones sit on the seat circle.
        foreach (var placement in placements)
        {
            Assert.Equal(9.0d, Math.Sqrt((placement.X * placement.X) + (placement.Y * placement.Y)), 10);
            Assert.Equal(0.5d, placement.Z, 10);
        }
    }

    [Fact]
    public void RowPlacements_RejectDegenerateInput()
    {
        Assert.Empty(StoneLayout.ComputeRowPlacements(2.0d, 0, 120d, 9.0d, 0d));
        Assert.Empty(StoneLayout.ComputeRowPlacements(2.0d, 5, 0d, 9.0d, 0d));
        Assert.Empty(StoneLayout.ComputeRowPlacements(2.0d, 5, 120d, 0d, 0d));
    }

    [Fact]
    public void FullEternity_CountIsFeasibleAndSeamsDoNotDouble()
    {
        var placements = StoneLayout.ComputeFullEternityPlacements(2.2d, 0.6d, 8.5d, 0.9d);
        var expected = StoneLayout.ComputeEternityCount(2.2d, 0.6d, 8.5d, Math.PI * 2d);

        Assert.Equal(expected, placements.Count);
        Assert.True(placements.Count >= 3);
        // Even spacing; no stone duplicated at the 0/360 seam.
        Assert.Single(placements.Where(placement => Math.Abs(placement.AngleRadians) < 1e-12d));
        foreach (var placement in placements)
            Assert.Equal(8.5d, Math.Sqrt((placement.X * placement.X) + (placement.Y * placement.Y)), 10);
    }

    [Fact]
    public void HalfEternity_StaysInsideHalfArc()
    {
        var placements = StoneLayout.ComputeHalfEternityPlacements(2.0d, 0.6d, 180d, 8.5d, 0d);

        Assert.NotEmpty(placements);
        var halfArc = Math.PI; // inclusive bounds
        foreach (var placement in placements)
            Assert.InRange(Math.Abs(placement.AngleRadians), 0d, halfArc / 2d + 1e-9d);
    }

    [Fact]
    public void EternityCount_NeverYieldsZeroPitch()
    {
        Assert.Equal(0, StoneLayout.ComputeEternityCount(0d, 0.5d, 8d, Math.PI));
        Assert.Equal(0, StoneLayout.ComputeEternityCount(-1d, 0.5d, 8d, Math.PI));
        Assert.Equal(0, StoneLayout.ComputeEternityCount(2d, -0.5d, 8d, Math.PI));
        Assert.True(StoneLayout.ComputeEternityCount(2d, 0.5d, 8d, Math.PI) >= 1);
    }

    [Fact]
    public void HaloPlacements_SitOnCircumscribedCircle()
    {
        var placements = StoneLayout.ComputeHaloPlacements(1.6d, 12, 0.5d, 3.25d, 0.4d);

        Assert.Equal(12, placements.Count);
        var expectedRadius = 3.25d + 0.5d + 0.8d; // centre radius + gap + halo radius
        foreach (var placement in placements)
            Assert.Equal(expectedRadius, Math.Sqrt((placement.X * placement.X) + (placement.Y * placement.Y)), 10);
    }

    [Fact]
    public void MaxHaloCount_IsConsistentWithArcFeasibility()
    {
        var max = StoneLayout.MaxHaloCount(6.5d, 1.6d, 0.5d);

        Assert.True(max >= 3);
        var fits = placementsFit(max);
        var over = !placementsFit(max + 1);
        Assert.True(fits, "MaxHaloCount should fit at least its own stone count.");
        Assert.True(over, "MaxHaloCount + 1 should not fit the halo circle.");

        static bool placementsFit(int count)
        {
            var radius = StoneLayout.HaloRadiusMillimeters(6.5d, 1.6d, 0.5d);
            var arc = 2d * Math.Asin(Math.Min(1d, (1.6d + 0.5d) / (2d * radius)));
            return count * arc <= 2d * Math.PI + 1e-9d;
        }
    }

    [Fact]
    public void HaloPlacements_RejectDegenerateInput()
    {
        Assert.Empty(StoneLayout.ComputeHaloPlacements(1.6d, 2, 0.5d, 3.25d, 0.4d));
        Assert.Empty(StoneLayout.ComputeHaloPlacements(0d, 12, 0.5d, 3.25d, 0.4d));
    }

    [Fact]
    public void SeatRadius_AddsThicknessToInnerRadius() =>
        Assert.Equal(10.0d, StoneLayout.SeatRadiusMillimeters(8.5d, 1.5d), 10);
}
