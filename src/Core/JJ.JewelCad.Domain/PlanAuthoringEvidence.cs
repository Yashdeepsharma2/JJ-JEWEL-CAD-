namespace JJ.JewelCad.Domain;

/// <summary>Locally recorded request identity and extracted response-text hash, NOT provider attestation or approval.</summary>
public sealed class PlanAuthoringEvidence
{
    public PlanAuthoringEvidence(string providerId, string modelId, string responseTextSha256, string? parentPlanId = null)
    {
        static string Identity(string value, int maximum)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > maximum || value != value.Trim() || value.Any(char.IsControl))
                throw new DomainValidationException("Bounded authoring identity required.");
            return value;
        }
        ProviderId = Identity(providerId, 120); ModelId = Identity(modelId, 160);
        if (responseTextSha256 is null || responseTextSha256.Length != 64 || responseTextSha256.Any(c => !Uri.IsHexDigit(c)))
            throw new DomainValidationException("Exact response-text SHA-256 required; no prompt, key or arbitrary audit text.");
        ResponseTextSha256 = responseTextSha256.ToUpperInvariant();
        ParentPlanId = parentPlanId is null ? null : Identity(parentPlanId, 160);
    }
    public string ProviderId { get; }
    public string ModelId { get; }
    public string ResponseTextSha256 { get; }
    public string? ParentPlanId { get; }
    public bool UserEdited => ParentPlanId is not null;
    public string Notice => UserEdited
        ? "User-edited derivative. Hash identifies original extracted provider response, NOT these edited operations or provider endorsement. Fresh approval required."
        : "Locally recorded requested provider/model and complete extracted response-text hash. Not authenticated provider attestation, execution approval or geometry evidence.";
    public PlanAuthoringEvidence ForUserEdit(string parentPlanId) => new(ProviderId, ModelId, ResponseTextSha256, parentPlanId);
}
