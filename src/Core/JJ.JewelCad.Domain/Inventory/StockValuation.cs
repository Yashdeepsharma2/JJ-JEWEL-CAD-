namespace JJ.JewelCad.Domain.Inventory;

public enum StockValueBasis { HistoricalAcquisition, RecordedMarketEstimate }

/// <summary>A dated amount per stock unit, never silently refreshed from market prices. Not an accounting ledger.</summary>
public sealed class StockValuation
{
    public StockValuation(Guid itemId, decimal quantity, StockUnit unit, decimal unitAmount,
        string currency, StockValueBasis basis, DateTimeOffset effectiveAt, string source)
    {
        if (itemId == Guid.Empty || quantity < 0 || unitAmount < 0 || effectiveAt == default ||
            !Enum.IsDefined(typeof(StockUnit), unit) || !Enum.IsDefined(typeof(StockValueBasis), basis) ||
            (unit == StockUnit.Piece && decimal.Truncate(quantity) != quantity))
            throw new DomainValidationException("Invalid stock valuation input.");
        Currency = Guard.Required(currency, nameof(currency), 3).ToUpperInvariant();
        if (Currency.Length != 3 || Currency.Any(c => c < 'A' || c > 'Z'))
            throw new DomainValidationException("A three-letter currency code is required.");
        ItemId = itemId; Quantity = quantity; Unit = unit; UnitAmount = unitAmount; Basis = basis;
        EffectiveAt = effectiveAt.ToUniversalTime(); Source = Guard.Required(source, nameof(source), 500);
        Total = checked(quantity * unitAmount);
    }
    public Guid ItemId { get; }
    public decimal Quantity { get; }
    public StockUnit Unit { get; }
    public decimal UnitAmount { get; }
    public string Currency { get; }
    public StockValueBasis Basis { get; }
    public DateTimeOffset EffectiveAt { get; }
    public string Source { get; }
    public decimal Total { get; }
}
