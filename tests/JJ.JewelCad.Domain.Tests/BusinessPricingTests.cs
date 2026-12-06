using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Business;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class BusinessPricingTests
{
    private static QuotationPricing Policy() => new("INR", 2, MidpointRounding.AwayFromZero,
        "TEST jurisdiction", "TEST configured tax, not legal advice", DateTimeOffset.UtcNow, 3m);

    [Fact]
    public void DatedChargesProduceTraceableDiscountAndTax()
    {
        var charge = new QuotationCharge(PriceComponent.Metal, "TEST alloy", 10m, "g", 100m,
            "TEST manually supplied rate", DateTimeOffset.UtcNow, PriceEvidence.ManualEstimate);
        var total = Policy().Calculate(new[] { charge }, 100m);
        Assert.Equal(1000m, total.Subtotal);
        Assert.Equal(27m, total.Tax);
        Assert.Equal(927m, total.Total);
        Assert.Throws<DomainValidationException>(() => Policy().Calculate(new[] { charge }, 1001m));
    }
    [Fact]
    public void LineRoundingIsAppliedBeforeTax()
    {
        var charge = new QuotationCharge(PriceComponent.Service, "TEST", 1m, "item", 1.005m,
            "TEST", DateTimeOffset.UtcNow, PriceEvidence.ManualEstimate);
        Assert.Equal(1.01m, Policy().Calculate(new[] { charge }, 0m).Subtotal);
    }
    [Fact]
    public void InvalidGeometryCannotProduceWeight()
    {
        Assert.Throws<DomainValidationException>(() => MaterialWeightEstimate.Grams(1000m, 15m, false));
        Assert.Equal(15m, MaterialWeightEstimate.Grams(1000m, 15m, true));
    }
    [Fact]
    public void WorkflowRefusesSkippingAndReopeningTerminalStates()
    {
        var workflow = OrderWorkflow.Standard();
        Assert.Throws<DomainValidationException>(() => workflow.Transition(OrderStatus.NewEnquiry,
            OrderStatus.Delivered, DateTimeOffset.UtcNow, "test-user", "Invalid skip"));
        Assert.Throws<DomainValidationException>(() => workflow.Transition(OrderStatus.Delivered,
            OrderStatus.DesignPending, DateTimeOffset.UtcNow, "test-user", "Invalid reopen"));
        Assert.Equal(OrderStatus.DesignPending, workflow.Transition(OrderStatus.NewEnquiry,
            OrderStatus.DesignPending, DateTimeOffset.UtcNow, "test-user", "Begin design").To);
    }
}
