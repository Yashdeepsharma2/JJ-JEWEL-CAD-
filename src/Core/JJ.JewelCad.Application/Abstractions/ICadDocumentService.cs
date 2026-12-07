using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface ICadDocumentService
{
    public Task<CadDocument?> GetActiveDocumentAsync(CancellationToken cancellationToken);
    public Task<IReadOnlyList<CadDocument>> GetRecentDocumentsAsync(CancellationToken cancellationToken);
    public Task<IReadOnlyList<CadObjectSummary>> GetObjectSummariesAsync(string documentId, int offset, int limit, CancellationToken cancellationToken);
    public Task<IReadOnlyList<string>> GetSelectedObjectIdsAsync(string documentId, CancellationToken cancellationToken);
    public Task<ServiceResult<string>> SetSelectionAsync(string documentId, IReadOnlyList<string> objectIds, CadSelectionMode mode, CancellationToken cancellationToken);
    public Task<CadDocumentChangeBatch> GetChangesAsync(string documentId, long afterSequence, int limit, CancellationToken cancellationToken);
}
