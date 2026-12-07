using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IRhinoDocumentSessionService
{
    public Task<RhinoDocumentSession> GetSessionAsync(CancellationToken cancellationToken);
    public Task<RhinoDocumentSession> ConnectAsync(CancellationToken cancellationToken);
    public Task DisconnectAsync(CancellationToken cancellationToken);
}
