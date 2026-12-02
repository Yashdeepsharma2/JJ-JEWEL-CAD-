using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IDesignPlanService
{
    Task<DesignPlan> CreateAsync(string documentId, string documentRevision, string actorId, IEnumerable<DesignPlanStep> steps, CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceResult<string>>> ExecuteApprovedAsync(DesignPlan plan, string approvalId, string currentDocumentRevision, CancellationToken cancellationToken);
}
