using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IRhinoToolDispatcher
{
    public Task<IpcResponse<RhinoToolResponse>> ExecuteAsync(IpcEnvelope<RhinoToolRequest> request, CancellationToken cancellationToken);
}
