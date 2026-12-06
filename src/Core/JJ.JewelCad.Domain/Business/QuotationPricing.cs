namespace JJ.JewelCad.Domain.Business;

public enum PriceComponent { Metal, Gemstone, Diamond, Labour, Making, Setting, Engraving, Service }
public enum PriceEvidence { ManualEstimate, SupplierConfirmed, MarketRecorded }

/// <summary>Immutable dated input, not a reference to a mutable live-rate catalogue. Unit must match quantity.</summary>
public sealed class QuotationCharge
{
    public QuotationCharge(PriceComponent component, string description, decimal quantity, string unit,
        decimal unitRate, string source, DateTimeOffset effectiveAt, PriceEvidence evidence)
    {
        if (!Enum.IsDefined(typeof(PriceComponent), component) || !Enum.IsDefined(typeof(PriceEvidence), evidence) ||
            quantity <= 0 || quantity > 1000000000m || unitRate < 0 || unitRate > 1000000000m || effectiveAt == default)
            throw new DomainValidationException("Invalid dated quotation charge.", nameof(quantity));
        Component = component; Description = Guard.Required(description, nameof(description), 500);
        Quantity = quantity; Unit = Guard.Required(unit, nameof(unit), 40); UnitRate = unitRate;
        Source = Guard.Required(source, nameof(source), 500); EffectiveAt = effectiveAt.ToUniversalTime(); Evidence = evidence;
    }
    public PriceComponent Component { get; }
    public string Description { get; }
    public decimal Quantity { get; }
    public string Unit { get; }
    public decimal UnitRate { get; }
    public string Source { get; }
    public DateTimeOffset EffectiveAt { get; }
    public PriceEvidence Evidence { get; }
}

/// <summary>Single non-compounding exclusive tax applied after a fixed discount. Other tax regimes require another policy.</summary>
public sealed class QuotationPricing
{
    public QuotationPricing(string currency, int decimals, MidpointRounding rounding,
        string jurisdiction, string taxSource, DateTimeOffset taxEffectiveAt, decimal taxPercent)
    {
        Currency = Guard.Required(currency, nameof(currency), 3).ToUpperInvariant();
        if (Currency.Length != 3 || Currency.Any(c => c < 'A' || c > 'Z') || decimals < 0 || decimals > 6 ||
            (rounding != MidpointRounding.ToEven && rounding != MidpointRounding.AwayFromZero) ||
            taxPercent < 0 || taxPercent > 100 || taxEffectiveAt == default)
            throw new DomainValidationException("Invalid currency, rounding or tax policy.", nameof(currency));
        Decimals = decimals; Rounding = rounding;
        Jurisdiction = Guard.Required(jurisdiction, nameof(jurisdiction), 120);
        TaxSource = Guard.Required(taxSource, nameof(taxSource), 500);
        TaxEffectiveAt = taxEffectiveAt.ToUniversalTime(); TaxPercent = taxPercent;
    }
    public string Currency { get; }
    public int Decimals { get; }
    public MidpointRounding Rounding { get; }
    public string Jurisdiction { get; }
    public string TaxSource { get; }
    public DateTimeOffset TaxEffectiveAt { get; }
    public decimal TaxPercent { get; }

    public QuotationTotals Calculate(IEnumerable<QuotationCharge> charges, decimal discount)
    {
        if (charges is null) throw new ArgumentNullException(nameof(charges));
        var lines = charges.Take(1001).ToArray();
        if (lines.Length == 0 || lines.Length > 1000 || lines.Any(line => line is null))
            throw new DomainValidationException("Provide 1–1000 charges.", nameof(charges));
        var amounts = lines.Select(line => Round(checked(line.Quantity * line.UnitRate))).ToArray();
        var subtotal = amounts.Aggregate(0m, (sum, amount) => checked(sum + amount));
        if (discount < 0 || discount > subtotal || Round(discount) != discount)
            throw new DomainValidationException("Discount must be in currency precision and cannot exceed subtotal.", nameof(discount));
        var taxable = subtotal - discount;
        var tax = Round(checked(taxable * TaxPercent / 100m));
        return new QuotationTotals(Array.AsReadOnly(amounts), subtotal, discount, tax, checked(taxable + tax));
    }
    private decimal Round(decimal value) => decimal.Round(value, Decimals, Rounding);
}

public sealed record QuotationTotals(IReadOnlyList<decimal> LineAmounts, decimal Subtotal,
    decimal Discount, decimal Tax, decimal Total);

public static class MaterialWeightEstimate
{
    public const string Notice = "CAD volume × specified alloy density is an estimate, not certified manufactured weight. Casting loss, finishing and process variation are excluded.";
    /// <summary>Volume must be net closed-solid volume (including cavities), in cubic millimetres.</summary>
    public static decimal Grams(decimal netVolumeMm3, decimal alloyDensityGramsPerCm3, bool validClosedSolid)
    {
        if (!validClosedSolid || netVolumeMm3 <= 0 || alloyDensityGramsPerCm3 <= 0)
            throw new DomainValidationException("Positive net closed-solid volume and documented alloy density are required.", nameof(netVolumeMm3));
        return checked(netVolumeMm3 * alloyDensityGramsPerCm3 / 1000m);
    }
}
