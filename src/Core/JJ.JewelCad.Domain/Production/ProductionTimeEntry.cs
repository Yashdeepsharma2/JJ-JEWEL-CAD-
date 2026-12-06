namespace JJ.JewelCad.Domain.Production;

/// <summary>Recorded task interval. Rate is a costing assumption, NOT payroll or wages paid.</summary>
public sealed class ProductionTimeEntry
{
    public ProductionTimeEntry(Guid id, Guid jobId, Guid workerId, DateTimeOffset start, DateTimeOffset end,
        decimal hourlyCost, string currency, string rateSource, DateTimeOffset rateEffectiveAt,
        string recordedBy, Guid? correctsEntryId = null, string? correctionReason = null)
    {
        if (id == Guid.Empty || jobId == Guid.Empty || workerId == Guid.Empty || start == default ||
            end <= start || end - start > TimeSpan.FromHours(24) || hourlyCost < 0 || hourlyCost > 1000000000m ||
            rateEffectiveAt == default || rateEffectiveAt > start || correctsEntryId == Guid.Empty || correctsEntryId == id)
            throw new DomainValidationException("Invalid recorded work interval, correction or dated rate.");
        Currency = Guard.Required(currency, nameof(currency), 3).ToUpperInvariant();
        if (Currency.Length != 3 || Currency.Any(c => c < 'A' || c > 'Z'))
            throw new DomainValidationException("Use a three-letter currency code.");
        Id = id; JobId = jobId; WorkerId = workerId;
        Start = start.ToUniversalTime(); End = end.ToUniversalTime(); HourlyCost = hourlyCost;
        RateSource = Guard.Required(rateSource, nameof(rateSource), 500); RateEffectiveAt = rateEffectiveAt.ToUniversalTime();
        RecordedBy = Guard.Required(recordedBy, nameof(recordedBy), 200); CorrectsEntryId = correctsEntryId;
        CorrectionReason = correctsEntryId.HasValue
            ? Guard.Required(correctionReason!, nameof(correctionReason), 2000) : string.Empty;
    }
    public Guid Id { get; }
    public Guid JobId { get; }
    public Guid WorkerId { get; }
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public decimal HourlyCost { get; }
    public string Currency { get; }
    public string RateSource { get; }
    public DateTimeOffset RateEffectiveAt { get; }
    public string RecordedBy { get; }
    public Guid? CorrectsEntryId { get; }
    public string CorrectionReason { get; }
    public decimal Hours => (decimal)(End - Start).Ticks / TimeSpan.TicksPerHour;
    public decimal UnroundedCost => checked(Hours * HourlyCost);
    public const string CostNotice = "Recorded time × costing rate is a production-cost allocation, not actual wages paid or a payroll record.";
}
