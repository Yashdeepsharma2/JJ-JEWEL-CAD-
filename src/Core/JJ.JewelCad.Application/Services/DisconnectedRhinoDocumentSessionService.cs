using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

public sealed class DisconnectedRhinoDocumentSessionService : IRhinoDocumentSessionService, ICadDocumentService
{
    public Task<RhinoDocumentSession> GetSessionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new RhinoDocumentSession("disconnected", "unknown", null, RhinoConnectionState.Disconnected));
    }

    public Task<RhinoDocumentSession> ConnectAsync(CancellationToken cancellationToken) => GetSessionAsync(cancellationToken);
    public Task DisconnectAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<CadDocument?> GetActiveDocumentAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<CadDocument?>(null);
    }

    public Task<IReadOnlyList<CadDocument>> GetRecentDocumentsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<CadDocument>>(Array.Empty<CadDocument>());
    }

    public Task<IReadOnlyList<CadObjectSummary>> GetObjectSummariesAsync(string documentId, int offset, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<CadObjectSummary>>(Array.Empty<CadObjectSummary>());
    }

    public Task<IReadOnlyList<string>> GetSelectedObjectIdsAsync(string documentId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
    }

    public Task<ServiceResult<string>> SetSelectionAsync(string documentId, IReadOnlyList<string> objectIds, CadSelectionMode mode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ServiceResult<string>.Failure(new ServiceError("rhino.disconnected", "Rhino is not connected; selection was not changed.")));
    }

    public Task<CadDocumentChangeBatch> GetChangesAsync(string documentId, long afterSequence, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new CadDocumentChangeBatch(Array.Empty<CadDocumentChange>(), Math.Max(0, afterSequence), false, false));
    }
}
