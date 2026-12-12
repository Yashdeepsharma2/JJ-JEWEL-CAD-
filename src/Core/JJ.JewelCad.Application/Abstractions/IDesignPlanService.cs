using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IDesignPlanService
{
    public Task<DesignPlan> CreateAsync(string documentId, string documentRevision, string actorId, IEnumerable<DesignPlanStep> steps, CancellationToken cancellationToken, PlanAuthoringEvidence? authoring = null);
    public Task<IReadOnlyList<ServiceResult<string>>> ExecuteApprovedAsync(DesignPlan plan, string approvalId, string currentDocumentRevision, CancellationToken cancellationToken,
        IProgress<JJ.JewelCad.Application.Execution.PlanExecutionProgress>? progress = null,
        JJ.JewelCad.Application.Execution.PlanExecutionControl? control = null);
}
