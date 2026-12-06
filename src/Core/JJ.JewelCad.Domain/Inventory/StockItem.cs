namespace JJ.JewelCad.Domain.Inventory;

public enum StockCategory { Metal, Diamond, Gemstone, PhysicalComponent, Scrap, Other }
public enum StockUnit { Gram, Milligram, Carat, Piece }
public enum AttributeEvidence { SupplierProvided, IndependentlyVerified, UserRecorded }

public static class StockUnits
{
    public static decimal Grams(decimal quantity, StockUnit unit)
    {
        if (quantity < 0) throw new DomainValidationException("Weight cannot be negative.");
        return unit switch
        {
            StockUnit.Gram => quantity,
            StockUnit.Milligram => quantity / 1000m,
            StockUnit.Carat => quantity / 5m,
            _ => throw new DomainValidationException("Piece counts cannot be converted to weight.")
        };
    }
}

/// <summary>Physical stock identity. Digital component references do not create physical availability.</summary>
public sealed class StockItem
{
    public StockItem(Guid id, Guid organizationId, string name, StockCategory category, StockUnit unit,
        int precision, string location, DateTimeOffset createdAt, decimal reorderThreshold = 0,
        string? batch = null, string? digitalComponentId = null)
    {
        if (id == Guid.Empty || organizationId == Guid.Empty || createdAt == default ||
            !Enum.IsDefined(typeof(StockCategory), category) || !Enum.IsDefined(typeof(StockUnit), unit) ||
            precision < 0 || precision > 6 || (unit == StockUnit.Piece && precision != 0) ||
            reorderThreshold < 0 || decimal.Round(reorderThreshold, precision) != reorderThreshold)
            throw new DomainValidationException("Invalid physical stock identity or units.");
        if (digitalComponentId is not null && category != StockCategory.PhysicalComponent)
            throw new DomainValidationException("Only physical components link to the digital component catalogue.");
        Id = id; OrganizationId = organizationId; Name = Guard.Required(name, nameof(name), 200);
        Category = category; Unit = unit; Precision = precision;
        Location = Guard.Required(location, nameof(location), 200); CreatedAt = createdAt.ToUniversalTime();
        ReorderThreshold = reorderThreshold; Batch = batch is null ? null : Guard.Required(batch, nameof(batch), 120);
        DigitalComponentId = digitalComponentId is null ? null : Guard.Required(digitalComponentId, nameof(digitalComponentId), 160);
    }
    public Guid Id { get; }
    public Guid OrganizationId { get; }
    public string Name { get; }
    public StockCategory Category { get; }
    public StockUnit Unit { get; }
    public int Precision { get; }
    public string Location { get; }
    public DateTimeOffset CreatedAt { get; }
    public decimal ReorderThreshold { get; }
    public string? Batch { get; }
    public string? DigitalComponentId { get; }
    public void ValidateQuantity(decimal quantity)
    {
        if (quantity <= 0 || quantity > 1000000000000m || decimal.Round(quantity, Precision) != quantity)
            throw new DomainValidationException("Quantity must be positive and match the stock unit precision.");
    }
}

/// <summary>Documented composition. Purity is mass fraction; purchase price and market valuation are not inferred.</summary>
public sealed class MetalComposition
{
    public MetalComposition(string metal, decimal grossGrams, decimal netMetalGrams, decimal purity,
        string alloySource)
    {
        if (grossGrams <= 0 || netMetalGrams < 0 || netMetalGrams > grossGrams || purity <= 0 || purity > 1)
            throw new DomainValidationException("Invalid gross/net metal weight or purity fraction.");
        Metal = Guard.Required(metal, nameof(metal), 80); GrossGrams = grossGrams;
        NetMetalGrams = netMetalGrams; Purity = purity;
        AlloySource = Guard.Required(alloySource, nameof(alloySource), 500);
    }
    public string Metal { get; }
    public decimal GrossGrams { get; }
    public decimal NetMetalGrams { get; }
    public decimal Purity { get; }
    public decimal FineMetalGrams => checked(NetMetalGrams * Purity);
    public string AlloySource { get; }
    public static decimal GoldKaratFraction(decimal karat)
    {
        if (karat <= 0 || karat > 24) throw new DomainValidationException("Gold karat must be greater than zero and at most 24.");
        return karat / 24m;
    }
}

public sealed class StoneAttribute
{
    public StoneAttribute(string name, string value, AttributeEvidence evidence, string source, DateTimeOffset recordedAt)
    {
        if (!Enum.IsDefined(typeof(AttributeEvidence), evidence) || recordedAt == default)
            throw new DomainValidationException("Stone evidence and timestamp are required.");
        Name = Guard.Required(name, nameof(name), 80); Value = Guard.Required(value, nameof(value), 1000);
        Evidence = evidence; Source = Guard.Required(source, nameof(source), 500); RecordedAt = recordedAt.ToUniversalTime();
    }
    public string Name { get; }
    public string Value { get; }
    public AttributeEvidence Evidence { get; }
    public string Source { get; }
    public DateTimeOffset RecordedAt { get; }
}
