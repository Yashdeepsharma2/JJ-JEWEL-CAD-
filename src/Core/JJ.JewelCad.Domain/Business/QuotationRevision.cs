namespace JJ.JewelCad.Domain.Business;

/// <summary>Immutable financial inputs. A new rate never changes an existing revision. Persistence must enforce uniqueness.</summary>
public sealed class QuotationRevision
{
    public QuotationRevision(Guid id, JewelleryOrder order, string number, int revision,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt, QuotationPricing pricing,
        IEnumerable<QuotationCharge> charges, decimal discount, string revisionReason)
    {
        if (order is null) throw new ArgumentNullException(nameof(order));
        if (pricing is null) throw new ArgumentNullException(nameof(pricing));
        if (charges is null) throw new ArgumentNullException(nameof(charges));
        if (id == Guid.Empty || revision < 1 || issuedAt == default || expiresAt <= issuedAt)
            throw new DomainValidationException("Invalid quotation identity, revision or expiry.", nameof(revision));
        var inputs = charges.Take(1001).ToArray();
        Totals = pricing.Calculate(inputs, discount);
        if (inputs.Any(c => c.EffectiveAt > issuedAt) || pricing.TaxEffectiveAt > issuedAt)
            throw new DomainValidationException("Rates cannot become effective after quotation issue.", nameof(issuedAt));
        Id = id; OrderId = order.Id; CustomerId = order.CustomerId; BusinessId = order.BusinessId;
        Number = Guard.Required(number, nameof(number), 80); Revision = revision;
        IssuedAt = issuedAt.ToUniversalTime(); ExpiresAt = expiresAt.ToUniversalTime();
        Pricing = pricing; Charges = Array.AsReadOnly(inputs);
        RevisionReason = Guard.Required(revisionReason, nameof(revisionReason), 2000);
    }
    public Guid Id { get; }
    public Guid BusinessId { get; }
    public Guid CustomerId { get; }
    public Guid OrderId { get; }
    public string Number { get; }
    public int Revision { get; }
    public DateTimeOffset IssuedAt { get; }
    public DateTimeOffset ExpiresAt { get; }
    public QuotationPricing Pricing { get; }
    public IReadOnlyList<QuotationCharge> Charges { get; }
    public QuotationTotals Totals { get; }
    public string RevisionReason { get; }
}
