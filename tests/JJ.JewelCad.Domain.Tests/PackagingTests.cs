using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Packaging;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class PackagingTests
{
    [Fact]
    public void InternalIdentifiersRoundTripWithoutUrlsOrPersonalData()
    {
        var original = new InternalTrackingCode(TrackingRecordKind.Product, Guid.NewGuid());
        Assert.True(InternalTrackingCode.TryParse(original.Payload, out var parsed));
        Assert.Equal(original.Id, parsed!.Id);
        Assert.Equal(original.Kind, parsed.Kind);
        Assert.False(InternalTrackingCode.TryParse("https://example.invalid/?token=private", out _));
        Assert.False(InternalTrackingCode.TryParse(original.Payload.ToLowerInvariant(), out _));
        Assert.False(InternalTrackingCode.TryParse("JJ1:PRODUCT:" + new string('0', 32), out _));
        Assert.False(InternalTrackingCode.TryParse(original.Payload + "\n", out _));
    }
    [Theory]
    [InlineData("4006381333931", true)]
    [InlineData("036000291452", true)]
    [InlineData("4006381333932", false)]
    [InlineData("036000291453", false)]
    [InlineData("NOT-A-GS1-ID", false)]
    public void RetailChecksumValidationDoesNotAllocateCodes(string value, bool expected) =>
        Assert.Equal(expected, RetailBarcodeValidation.HasValidCheckDigit(value));

    [Fact]
    public void ShipmentCannotJumpToDeliveredOrReopenCancelled()
    {
        Assert.False(ShipmentTransitionRules.Allows(ShipmentStatus.ReadyForDispatch, ShipmentStatus.Delivered));
        Assert.False(ShipmentTransitionRules.Allows(ShipmentStatus.Cancelled, ShipmentStatus.Dispatched));
        Assert.True(ShipmentTransitionRules.Allows(ShipmentStatus.OutForDelivery, ShipmentStatus.DeliveryFailed));
        Assert.True(ShipmentTransitionRules.Allows(ShipmentStatus.DeliveryFailed, ShipmentStatus.Returned));
    }
    [Fact]
    public void InformationRevisionsPreserveTheOriginal()
    {
        var at = DateTimeOffset.UtcNow;
        var first = new ProductInformationDocument(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            1, at, "TEST manufacturer", "TEST information; no independent certification");
        var next = new ProductInformationDocument(Guid.NewGuid(), first.ProductId, first.OrderId, first.ProjectId,
            2, at.AddHours(1), "TEST manufacturer", "TEST corrected information", first);
        Assert.Equal(first.Id, next.ReplacesId); Assert.Equal(1, first.Version);
        Assert.Throws<DomainValidationException>(() => new ProductInformationDocument(Guid.NewGuid(), first.ProductId,
            first.OrderId, first.ProjectId, 3, at.AddHours(1), "TEST", "TEST", first));
    }
}
