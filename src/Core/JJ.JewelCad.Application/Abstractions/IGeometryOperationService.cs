using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IGeometryOperationService
{
    Task<ServiceResult<string>> ExecuteAsync(GeometryOperation operation, string expectedDocumentId, string expectedDocumentRevision, string approvalId, CancellationToken cancellationToken);
}
