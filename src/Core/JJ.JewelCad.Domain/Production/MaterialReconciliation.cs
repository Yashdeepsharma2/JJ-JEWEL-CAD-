using JJ.JewelCad.Domain.Inventory;

namespace JJ.JewelCad.Domain.Production;

/// <summary>Reconciliation of explicitly supplied actual quantities in one item's unit, never a stock posting.</summary>
public sealed class MaterialReconciliation
{
    public MaterialReconciliation(Guid jobId, StockItem item, decimal estimatedRequirement, decimal issued,
        decimal returned, decimal consumed, decimal recoverableScrap, decimal recordedLoss)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        if (jobId == Guid.Empty) throw new DomainValidationException("Job identity is required.");
        foreach (var value in new[] { estimatedRequirement, issued, returned, consumed, recoverableScrap, recordedLoss })
            if (value != 0) item.ValidateQuantity(value);
        var accounted = checked(returned + consumed + recoverableScrap + recordedLoss);
        if (accounted > issued) throw new DomainValidationException("Material outcomes exceed actual issue quantity.");
        JobId = jobId; ItemId = item.Id; Unit = item.Unit; EstimatedRequirement = estimatedRequirement;
        Issued = issued; Returned = returned; Consumed = consumed; RecoverableScrap = recoverableScrap;
        RecordedLoss = recordedLoss; Unaccounted = issued - accounted;
    }
    public Guid JobId { get; }
    public Guid ItemId { get; }
    public StockUnit Unit { get; }
    public decimal EstimatedRequirement { get; }
    public decimal Issued { get; }
    public decimal Returned { get; }
    public decimal Consumed { get; }
    public decimal RecoverableScrap { get; }
    public decimal RecordedLoss { get; }
    public decimal Unaccounted { get; }
    public bool IsBalanced => Unaccounted == 0;
}
