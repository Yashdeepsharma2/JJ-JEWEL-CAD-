namespace JJ.JewelCad.Domain.Inventory;

/// <summary>Ordered and received quantities are separate. This does not post stock or manufacture a goods receipt.</summary>
public sealed class PurchaseReceiptBalance
{
    public PurchaseReceiptBalance(decimal ordered, decimal received)
    {
        if (ordered <= 0 || received < 0 || received > ordered)
            throw new DomainValidationException("Received quantity cannot exceed the purchase quantity.");
        Ordered = ordered; Received = received;
    }
    public decimal Ordered { get; }
    public decimal Received { get; }
    public decimal Backordered => Ordered - Received;
    public PurchaseReceiptBalance Receive(decimal actualDelivered)
    {
        if (actualDelivered <= 0) throw new DomainValidationException("Record a positive actual delivery.");
        return new PurchaseReceiptBalance(Ordered, checked(Received + actualDelivered));
    }
}
