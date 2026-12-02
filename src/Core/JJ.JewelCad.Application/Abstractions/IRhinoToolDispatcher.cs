using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IRhinoToolDispatcher
{
    Task<IpcResponse<RhinoToolResponse>> ExecuteAsync(IpcEnvelope<RhinoToolRequest> request, CancellationToken cancellationToken);
}
