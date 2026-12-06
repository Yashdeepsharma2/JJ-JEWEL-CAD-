using JJ.JewelCad.Domain.Business;
using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Domain.Production;

public enum ProductionPriority { Low, Normal, High, Urgent }

/// <summary>Reference to approval evidence for a specific saved CAD snapshot, not a claim of file verification.</summary>
public sealed class ApprovedDesignReference
{
    public ApprovedDesignReference(Guid projectId, Guid snapshotId, string documentSha256,
        string approvedBy, DateTimeOffset approvedAt, string evidenceReference)
    {
        if (projectId == Guid.Empty || snapshotId == Guid.Empty || approvedAt == default ||
            documentSha256 is null || documentSha256.Length != 64 || !documentSha256.All(Uri.IsHexDigit))
            throw new DomainValidationException("A saved design identity, hash and approval evidence are required.");
        ProjectId = projectId; SnapshotId = snapshotId; DocumentSha256 = documentSha256.ToUpperInvariant();
        ApprovedBy = Guard.Required(approvedBy, nameof(approvedBy), 200);
        ApprovedAt = approvedAt.ToUniversalTime();
        EvidenceReference = Guard.Required(evidenceReference, nameof(evidenceReference), 1000);
    }
    public Guid ProjectId { get; }
    public Guid SnapshotId { get; }
    public string DocumentSha256 { get; }
    public string ApprovedBy { get; }
    public DateTimeOffset ApprovedAt { get; }
    public string EvidenceReference { get; }
}

/// <summary>Production instruction data. Creation never changes order status, issues stock or certifies the CAD file.</summary>
public sealed class ProductionJob
{
    public ProductionJob(Guid id, string number, JewelleryOrder order, CadProject project,
        ApprovedDesignReference design, int quantity, ProductionPriority priority,
        DateTimeOffset createdAt, DateTimeOffset modifiedAt, DateTimeOffset targetAt,
        string instructions, string qualityRequirements)
    {
        if (order is null || project is null || design is null) throw new ArgumentNullException(nameof(order));
        if (id == Guid.Empty || order.ProjectId != project.Id || design.ProjectId != project.Id ||
            order.Category != project.Category ||
            quantity < 1 || quantity > order.Quantity || !Enum.IsDefined(typeof(ProductionPriority), priority) ||
            createdAt == default || modifiedAt < createdAt || targetAt < createdAt || design.ApprovedAt > createdAt)
            throw new DomainValidationException("Invalid production job, design association, approval date or quantity.");
        if (project.Archived) throw new DomainValidationException("Archived projects cannot start production jobs.");
        Id = id; Number = Guard.Required(number, nameof(number), 80);
        BusinessId = order.BusinessId; OrderId = order.Id; OrderNumber = order.Number;
        CustomerId = order.CustomerId; ProjectId = project.Id; ProjectName = project.Name;
        DocumentPath = project.DocumentPath; Category = project.Category; Design = design;
        Quantity = quantity; Priority = priority; CreatedAt = createdAt.ToUniversalTime();
        ModifiedAt = modifiedAt.ToUniversalTime(); TargetAt = targetAt.ToUniversalTime();
        Instructions = Guard.Required(instructions, nameof(instructions), 8000);
        QualityRequirements = Guard.Required(qualityRequirements, nameof(qualityRequirements), 4000);
    }
    public Guid Id { get; }
    public string Number { get; }
    public Guid BusinessId { get; }
    public Guid OrderId { get; }
    public string OrderNumber { get; }
    public Guid CustomerId { get; }
    public Guid ProjectId { get; }
    public string ProjectName { get; }
    public string DocumentPath { get; }
    public JewelleryCategory Category { get; }
    public ApprovedDesignReference Design { get; }
    public int Quantity { get; }
    public ProductionPriority Priority { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ModifiedAt { get; }
    public DateTimeOffset TargetAt { get; }
    public string Instructions { get; }
    public string QualityRequirements { get; }
}
