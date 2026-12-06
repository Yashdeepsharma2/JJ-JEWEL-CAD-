using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Inventory;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class InventoryTests
{
    private static StockItem Gold() => new(Guid.NewGuid(), Guid.NewGuid(), "TEST 18K gold",
        StockCategory.Metal, StockUnit.Gram, 3, "TEST safe", DateTimeOffset.UtcNow);

    [Fact]
    public void HistoricalCostDoesNotFollowMarketEstimate()
    {
        var id = Guid.NewGuid();
        var acquired = new StockValuation(id, 10m, StockUnit.Gram, 100m, "INR",
            StockValueBasis.HistoricalAcquisition, DateTimeOffset.UtcNow, "TEST invoice");
        var market = new StockValuation(id, 10m, StockUnit.Gram, 120m, "INR",
            StockValueBasis.RecordedMarketEstimate, DateTimeOffset.UtcNow, "TEST estimate");
        Assert.Equal(1000m, acquired.Total);
        Assert.Equal(1200m, market.Total);
        Assert.NotEqual(acquired.Basis, market.Basis);
    }

    [Theory]
    [InlineData(24, 1)]
    [InlineData(18, 0.75)]
    [InlineData(14, 0.5833333333333333)]
    public void KaratConversionUsesMassFraction(int karat, double expected) =>
        Assert.InRange((double)MetalComposition.GoldKaratFraction(karat), expected - 1e-12, expected + 1e-12);

    [Fact]
    public void FineWeightUsesNetNotGross()
    {
        var composition = new MetalComposition("TEST gold", 110m, 100m, 0.75m, "TEST supplied alloy statement");
        Assert.Equal(75m, composition.FineMetalGrams);
        Assert.Equal(1m, StockUnits.Grams(1000m, StockUnit.Milligram));
        Assert.Equal(1m, StockUnits.Grams(5m, StockUnit.Carat));
        Assert.Throws<DomainValidationException>(() => StockUnits.Grams(1m, StockUnit.Piece));
    }

    [Fact]
    public void PartialDeliveryReservationAndConsumptionArithmetic()
    {
        var purchase = new PurchaseReceiptBalance(100m, 0m).Receive(60m);
        Assert.Equal(40m, purchase.Backordered);
        var item = Gold();
        var balance = new StockBalance(0, 0).Apply(item, StockMovementKind.Receive, purchase.Received);
        balance = balance.Apply(item, StockMovementKind.Reserve, 20m);
        Assert.Equal(40m, balance.Available);
        Assert.Equal(20m, balance.Reserved);
        balance = balance.Apply(item, StockMovementKind.ConsumeReserved, 15m);
        Assert.Equal(45m, balance.OnHand);
        Assert.Equal(5m, balance.Reserved);
        Assert.Equal(40m, balance.Available);
        balance = balance.Apply(item, StockMovementKind.Release, 5m);
        Assert.Equal(45m, balance.Available);
        Assert.Throws<DomainValidationException>(() => purchase.Receive(41m));
    }

    [Fact]
    public void CannotSpendReservedStockOrReleaseAnotherQuantity()
    {
        var balance = new StockBalance(10m, 8m);
        Assert.Throws<DomainValidationException>(() => balance.Apply(Gold(), StockMovementKind.Issue, 3m));
        Assert.Throws<DomainValidationException>(() => balance.Apply(Gold(), StockMovementKind.Release, 9m));
        Assert.Throws<DomainValidationException>(() => balance.Apply(Gold(), StockMovementKind.Receive, 0.0001m));
    }

    [Fact]
    public void PhysicalComponentHasNoStockUntilReceived()
    {
        var item = new StockItem(Guid.NewGuid(), Guid.NewGuid(), "TEST clasp", StockCategory.PhysicalComponent,
            StockUnit.Piece, 0, "TEST drawer", DateTimeOffset.UtcNow, digitalComponentId: "standard:clasp");
        Assert.Throws<DomainValidationException>(() => item.ValidateQuantity(0.5m));
        Assert.Equal(0m, new StockBalance(0, 0).Available);
    }
}
