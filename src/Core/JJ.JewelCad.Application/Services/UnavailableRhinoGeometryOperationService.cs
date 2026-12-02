using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

public sealed class UnavailableRhinoGeometryOperationService : IGeometryOperationService
{
    public Task<ServiceResult<string>> ExecuteAsync(
        GeometryOperation operation,
        string expectedDocumentId,
        string expectedDocumentRevision,
        string approvalId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ServiceResult<string>.Failure(
            new ServiceError("rhino.disconnected", "Rhino is not connected. The approved operation was not executed.")));
    }
}
