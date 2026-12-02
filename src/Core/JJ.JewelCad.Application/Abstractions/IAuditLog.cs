using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IAuditLog
{
    Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken);
}
