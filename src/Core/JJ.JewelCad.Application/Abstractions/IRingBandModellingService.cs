using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>Executes validated, explicitly approved ring-band operations against a live Rhino document.</summary>
public interface IRingBandModellingService
{
    public Task<JewelleryModellingResult> ExecuteAsync(JewelleryModellingRequest request, CancellationToken cancellationToken);
}
