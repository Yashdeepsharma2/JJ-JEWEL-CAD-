using JJ.JewelCad.Domain.Production;

namespace JJ.JewelCad.Domain.Packaging;

public enum PackagingKind
{
    RingBox, EngagementRingBox, EarringBox, PendantBox, NecklaceBox, BraceletBox,
    BangleBox, KadaPackaging, Pouch, DisplayCase, GiftPackaging, Custom
}

/// <summary>Packaging specification, not proof of physical inventory or an issue transaction.</summary>
public sealed class PackagingSpecification
{
    public PackagingSpecification(Guid id, string name, PackagingKind kind, decimal lengthMm, decimal widthMm,
        decimal heightMm, string material, string protectionInstructions)
    {
        if (id == Guid.Empty || !Enum.IsDefined(typeof(PackagingKind), kind) ||
            lengthMm <= 0 || widthMm <= 0 || heightMm <= 0 || lengthMm > 100000 || widthMm > 100000 || heightMm > 100000)
            throw new DomainValidationException("Invalid packaging identity, type or dimensions.");
        Id = id; Name = Guard.Required(name, nameof(name), 200); Kind = kind;
        LengthMm = lengthMm; WidthMm = widthMm; HeightMm = heightMm;
        Material = Guard.Required(material, nameof(material), 200);
        ProtectionInstructions = Guard.Required(protectionInstructions, nameof(protectionInstructions), 4000);
    }
    public Guid Id { get; }
    public string Name { get; }
    public PackagingKind Kind { get; }
    public decimal LengthMm { get; }
    public decimal WidthMm { get; }
    public decimal HeightMm { get; }
    public string Material { get; }
    public string ProtectionInstructions { get; }
}

/// <summary>Recorded packaging assignment. Referenced stock movement must be resolved by an authorized service.</summary>
public sealed class PackagingRecord
{
    public PackagingRecord(Guid id, ProductionJob job, PackagingSpecification specification, Guid stockItemId,
        Guid issueMovementId, int quantity, DateTimeOffset packedAt, string packedBy)
    {
        if (job is null || specification is null) throw new ArgumentNullException(nameof(job));
        if (id == Guid.Empty || stockItemId == Guid.Empty || issueMovementId == Guid.Empty ||
            quantity < 1 || quantity > job.Quantity || packedAt < job.CreatedAt)
            throw new DomainValidationException("Packaging requires a job, physical issue reference, quantity and valid date.");
        Id = id; BusinessId = job.BusinessId; JobId = job.Id; OrderId = job.OrderId; ProjectId = job.ProjectId;
        Specification = specification; StockItemId = stockItemId; IssueMovementId = issueMovementId;
        Quantity = quantity; PackedAt = packedAt.ToUniversalTime(); PackedBy = Guard.Required(packedBy, nameof(packedBy), 200);
    }
    public Guid Id { get; }
    public Guid BusinessId { get; }
    public Guid JobId { get; }
    public Guid OrderId { get; }
    public Guid ProjectId { get; }
    public PackagingSpecification Specification { get; }
    public Guid StockItemId { get; }
    public Guid IssueMovementId { get; }
    public int Quantity { get; }
    public DateTimeOffset PackedAt { get; }
    public string PackedBy { get; }
}
