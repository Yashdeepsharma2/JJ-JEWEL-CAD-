using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface ICadDocumentService
{
    Task<CadDocument?> GetActiveDocumentAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<CadDocument>> GetRecentDocumentsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<CadObjectSummary>> GetObjectSummariesAsync(string documentId, int offset, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetSelectedObjectIdsAsync(string documentId, CancellationToken cancellationToken);
    Task<ServiceResult<string>> SetSelectionAsync(string documentId, IReadOnlyList<string> objectIds, CadSelectionMode mode, CancellationToken cancellationToken);
    Task<CadDocumentChangeBatch> GetChangesAsync(string documentId, long afterSequence, int limit, CancellationToken cancellationToken);
}
