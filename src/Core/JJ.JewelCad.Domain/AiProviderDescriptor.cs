namespace JJ.JewelCad.Domain;

public sealed class AiProviderDescriptor
{
    public AiProviderDescriptor(string providerId, string displayName, Uri endpoint, string secretReference, bool supportsDesignPlanning)
    {
        ProviderId = Guard.Required(providerId, nameof(providerId), 120);
        DisplayName = Guard.Required(displayName, nameof(displayName), 120);
        Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        if (Endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new DomainValidationException("AI provider endpoints must use HTTPS.", nameof(endpoint));
        }

        SecretReference = Guard.Required(secretReference, nameof(secretReference), 200);
        SupportsDesignPlanning = supportsDesignPlanning;
    }

    public string ProviderId { get; }
    public string DisplayName { get; }
    public Uri Endpoint { get; }
    public string SecretReference { get; }
    public bool SupportsDesignPlanning { get; }
}
