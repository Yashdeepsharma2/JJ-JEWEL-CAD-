namespace JJ.JewelCad.Domain.Packaging;

/// <summary>Manufacturer-issued information, NOT an independent gemological grading certificate or digital signature.</summary>
public sealed class ProductInformationDocument
{
    public ProductInformationDocument(Guid id, Guid productId, Guid orderId, Guid projectId, int version,
        DateTimeOffset issuedAt, string issuer, string specifications, ProductInformationDocument? replaces = null)
    {
        if (id == Guid.Empty || productId == Guid.Empty || orderId == Guid.Empty || projectId == Guid.Empty ||
            issuedAt == default || version < 1 ||
            (replaces is null && version != 1) ||
            (replaces is not null && (replaces.Id == id || replaces.ProductId != productId ||
                replaces.OrderId != orderId || replaces.ProjectId != projectId ||
                replaces.Version == int.MaxValue || version != replaces.Version + 1 || issuedAt < replaces.IssuedAt)))
            throw new DomainValidationException("Invalid product information identity or replacement chain.");
        Id = id; ProductId = productId; OrderId = orderId; ProjectId = projectId;
        Version = version; IssuedAt = issuedAt.ToUniversalTime();
        Issuer = Guard.Required(issuer, nameof(issuer), 200);
        Specifications = Guard.Required(specifications, nameof(specifications), 8000); ReplacesId = replaces?.Id;
    }
    public Guid Id { get; }
    public Guid ProductId { get; }
    public Guid OrderId { get; }
    public Guid ProjectId { get; }
    public int Version { get; }
    public DateTimeOffset IssuedAt { get; }
    public string Issuer { get; }
    public string Specifications { get; }
    public Guid? ReplacesId { get; }
    public const string Notice = "Manufacturer-issued product information. Not independent gemstone/diamond grading, assay certification or a digitally signed document.";
}
