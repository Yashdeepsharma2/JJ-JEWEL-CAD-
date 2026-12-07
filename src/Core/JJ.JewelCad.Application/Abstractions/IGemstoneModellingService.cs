using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>Executes validated, explicitly approved typed gemstone operations against a live Rhino document.</summary>
public interface IGemstoneModellingService
{
    public Task<GemstoneModellingResult> ExecuteAsync(GemstoneModellingRequest request, CancellationToken cancellationToken);
}
