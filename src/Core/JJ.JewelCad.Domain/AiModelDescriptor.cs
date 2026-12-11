namespace JJ.JewelCad.Domain;

public sealed class AiModelDescriptor
{
    public AiModelDescriptor(string modelId, string providerId, string displayName, int? maximumInputTokens, bool supportsStructuredOutput)
    {
        ModelId = Guard.Required(modelId, nameof(modelId), 160);
        ProviderId = Guard.Required(providerId, nameof(providerId), 120);
        DisplayName = Guard.Required(displayName, nameof(displayName), 160);
        if (maximumInputTokens is < 1 or > 2_000_000)
        {
            throw new DomainValidationException("Token limit is outside the supported range.", nameof(maximumInputTokens));
        }

        MaximumInputTokens = maximumInputTokens;
        SupportsStructuredOutput = supportsStructuredOutput;
    }

    public string ModelId { get; }
    public string ProviderId { get; }
    public string DisplayName { get; }
    public int? MaximumInputTokens { get; }
    public bool SupportsStructuredOutput { get; }
}
