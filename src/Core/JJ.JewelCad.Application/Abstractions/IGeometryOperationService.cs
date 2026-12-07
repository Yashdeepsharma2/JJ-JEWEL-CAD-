using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IGeometryOperationService
{
    public Task<ServiceResult<string>> ExecuteAsync(GeometryOperation operation, string expectedDocumentId, string expectedDocumentRevision, string approvalId, CancellationToken cancellationToken);
}
