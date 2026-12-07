using JJ.JewelCad.Domain.Inventory;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>Authenticated stock posting. Reuse the SAME requestId after unknown network outcomes; never invent a new retry key.</summary>
public interface IInventoryMovementService
{
    public Task<Guid> PostAsync(Guid organizationId, Guid requestId, Guid itemId, StockMovementKind kind,
        decimal quantity, string reason, CancellationToken cancellationToken);
}
