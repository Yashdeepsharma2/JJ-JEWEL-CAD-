using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IRhinoDocumentSessionService
{
    Task<RhinoDocumentSession> GetSessionAsync(CancellationToken cancellationToken);
    Task<RhinoDocumentSession> ConnectAsync(CancellationToken cancellationToken);
    Task DisconnectAsync(CancellationToken cancellationToken);
}
