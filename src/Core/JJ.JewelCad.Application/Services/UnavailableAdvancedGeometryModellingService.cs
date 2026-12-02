using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>
/// The service used when no Rhino host is reachable.
///
/// It exists so the panel can be built, wired and tested without a live Rhino. It never reports success and it never
/// claims geometry was created: every call fails with the same reason, which the UI shows as a disabled-action
/// explanation rather than an error dialog. In particular a generation request that reaches this service does not
/// produce a stand-in solid - replacing absent Rhino geometry with anything else would misrepresent the design.
/// </summary>
public sealed class UnavailableAdvancedGeometryModellingService : IAdvancedGeometryModellingService
{
    public Task<AdvancedGeometryModellingResult> ExecuteAsync(AdvancedGeometryModellingRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(AdvancedGeometryModellingResult.Failure(
            request.DesignId,
            request.ComponentId,
            request.OperationId,
            "rhino.disconnected",
            "Rhino is not connected. No advanced geometry was built, and the document is unchanged."));
    }
}
