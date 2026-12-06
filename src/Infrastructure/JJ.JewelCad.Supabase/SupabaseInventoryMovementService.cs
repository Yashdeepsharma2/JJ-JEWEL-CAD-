using System.Net.Http.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain.Inventory;

namespace JJ.JewelCad.Supabase;

/// <summary>No direct balance writes. Server RPC validates membership, locks stock and records the movement atomically.</summary>
public sealed class SupabaseInventoryMovementService : IInventoryMovementService
{
    private readonly SupabaseRestClient _client;
    public SupabaseInventoryMovementService(SupabaseRestClient client) => _client = client;

    public async Task<Guid> PostAsync(Guid organizationId, Guid requestId, Guid itemId,
        StockMovementKind kind, decimal quantity, string reason, CancellationToken cancellationToken)
    {
        if (organizationId == Guid.Empty || requestId == Guid.Empty || itemId == Guid.Empty ||
            quantity <= 0 || quantity > 1000000000000m || decimal.Round(quantity, 6) != quantity ||
            string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 2000)
            throw new ArgumentException("Valid stock IDs, quantity and reason are required.");
        var operation = kind switch
        {
            StockMovementKind.Receive => "receive",
            StockMovementKind.Return => "return",
            StockMovementKind.Issue => "issue",
            StockMovementKind.AdjustmentIn => "adjustment_in",
            StockMovementKind.AdjustmentOut => "adjustment_out",
            StockMovementKind.Damaged => "damaged",
            StockMovementKind.Lost => "lost",
            StockMovementKind.Scrap => "scrap",
            _ => throw new NotSupportedException("Reservation and transfer posting are not implemented by this RPC.")
        };
        using var request = await _client.CreateAuthorizedRequestAsync(HttpMethod.Post,
            "rest/v1/rpc/post_inventory_movement", cancellationToken).ConfigureAwait(false);
        request.Content = JsonContent.Create(new
        {
            p_organization = organizationId, p_request = requestId, p_item = itemId,
            p_kind = operation, p_quantity = quantity, p_reason = reason.Trim()
        });
        using var http = _client.CreateHttpJsonClient();
        var movementId = await http.SendAsync<Guid>(request, cancellationToken).ConfigureAwait(false);
        if (movementId == Guid.Empty) throw new InvalidDataException("Server did not confirm a stock movement ID.");
        return movementId;
    }
}
