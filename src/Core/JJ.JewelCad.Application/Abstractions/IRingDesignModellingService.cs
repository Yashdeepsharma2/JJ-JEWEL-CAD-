using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>Executes validated, explicitly approved advanced ring design operations against a live Rhino document.</summary>
public interface IRingDesignModellingService
{
    public Task<JewelleryModellingResult> ExecuteAsync(JewelleryModellingRequest request, CancellationToken cancellationToken);
}
