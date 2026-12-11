namespace JJ.JewelCad.Domain;

public sealed class AiProviderDescriptor
{
    public AiProviderDescriptor(string providerId, string displayName, Uri endpoint, string secretReference, bool supportsDesignPlanning, bool allowLoopback = false, bool requiresCredential = true)
    {
        ProviderId = Guard.Required(providerId, nameof(providerId), 120);
        DisplayName = Guard.Required(displayName, nameof(displayName), 120);
        Endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        var approvedLoopback = Endpoint.IsAbsoluteUri && allowLoopback && Endpoint.IsLoopback &&
            (Endpoint.Host == "localhost" || Endpoint.Host == "127.0.0.1" || Endpoint.Host == "[::1]" || Endpoint.Host == "::1");
        if (!Endpoint.IsAbsoluteUri || (Endpoint.Scheme != Uri.UriSchemeHttps && !(approvedLoopback && Endpoint.Scheme == Uri.UriSchemeHttp)) ||
            (Endpoint.IsLoopback && !approvedLoopback) || Endpoint.UserInfo.Length != 0 || Endpoint.Query.Length != 0 || Endpoint.Fragment.Length != 0 || (!requiresCredential && !approvedLoopback))
        {
            throw new DomainValidationException("AI provider endpoints must use HTTPS.", nameof(endpoint));
        }

        SecretReference = requiresCredential ? Guard.Required(secretReference, nameof(secretReference), 200) : string.Empty;
        RequiresCredential = requiresCredential;
        SupportsDesignPlanning = supportsDesignPlanning;
    }

    public string ProviderId { get; }
    public string DisplayName { get; }
    public Uri Endpoint { get; }
    public string SecretReference { get; }
    public bool SupportsDesignPlanning { get; }
    public bool RequiresCredential { get; }
}
