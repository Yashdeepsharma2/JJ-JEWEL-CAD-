using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IAuditLog
{
    public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken);
}
