using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Licensing;

public interface IOwnerLicensingService
{
    public Task<OwnerLicenseResult> RevokeAsync(string entitlementId, string reason, string idempotencyKey, CancellationToken cancellationToken);
    public Task<OwnerLicenseResult> SuspendAsync(string entitlementId, string reason, string idempotencyKey, CancellationToken cancellationToken);
}

public sealed record OwnerLicenseResult(bool Accepted, string? AuditId, string? ErrorCode);

public sealed class OwnerLicensingService : IOwnerLicensingService
{
    private readonly IEdgeFunctionClient _functions;
    public OwnerLicensingService(IEdgeFunctionClient functions) => _functions = functions;

    public Task<OwnerLicenseResult> RevokeAsync(string entitlementId, string reason, string idempotencyKey, CancellationToken cancellationToken) =>
        InvokeAsync("owner-license-revoke", entitlementId, reason, idempotencyKey, cancellationToken);

    public Task<OwnerLicenseResult> SuspendAsync(string entitlementId, string reason, string idempotencyKey, CancellationToken cancellationToken) =>
        InvokeAsync("owner-license-suspend", entitlementId, reason, idempotencyKey, cancellationToken);

    private Task<OwnerLicenseResult> InvokeAsync(string function, string id, string reason, string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
            throw new ArgumentException("Entitlement ID and a bounded audit reason are required.");
        return _functions.InvokeAsync<OwnerRequest, OwnerLicenseResult>(function, new OwnerRequest(id, reason), key, cancellationToken);
    }

    private sealed record OwnerRequest(string EntitlementId, string Reason);
}
