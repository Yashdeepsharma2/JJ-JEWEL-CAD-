namespace JJ.JewelCad.Domain.Inventory;

public enum StockMovementKind { Receive, Issue, Return, Reserve, Release, ConsumeReserved, AdjustmentIn, AdjustmentOut, Damaged, Lost, Scrap }

/// <summary>Pure validation arithmetic, NOT a concurrent repository. The database must lock and authorize changes.</summary>
public sealed class StockBalance
{
    public StockBalance(decimal onHand, decimal reserved)
    {
        if (onHand < 0 || reserved < 0 || reserved > onHand)
            throw new DomainValidationException("Stock must satisfy 0 ≤ reserved ≤ on hand.");
        OnHand = onHand; Reserved = reserved;
    }
    public decimal OnHand { get; }
    public decimal Reserved { get; }
    public decimal Available => OnHand - Reserved;
    public bool IsLowStock(decimal threshold) => threshold >= 0 ? Available <= threshold
        : throw new DomainValidationException("Threshold cannot be negative.");

    public StockBalance Apply(StockItem item, StockMovementKind kind, decimal quantity)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        item.ValidateQuantity(quantity);
        if (decimal.Round(OnHand, item.Precision) != OnHand || decimal.Round(Reserved, item.Precision) != Reserved)
            throw new DomainValidationException("Existing balance does not match item precision.");
        return kind switch
        {
            StockMovementKind.Receive or StockMovementKind.Return or StockMovementKind.AdjustmentIn =>
                new StockBalance(checked(OnHand + quantity), Reserved),
            StockMovementKind.Issue or StockMovementKind.AdjustmentOut or StockMovementKind.Damaged or
                StockMovementKind.Lost or StockMovementKind.Scrap => new StockBalance(OnHand - quantity, Reserved),
            StockMovementKind.Reserve => new StockBalance(OnHand, checked(Reserved + quantity)),
            StockMovementKind.Release => new StockBalance(OnHand, Reserved - quantity),
            StockMovementKind.ConsumeReserved => new StockBalance(OnHand - quantity, Reserved - quantity),
            _ => throw new DomainValidationException("Unsupported stock movement.")
        };
    }
}
