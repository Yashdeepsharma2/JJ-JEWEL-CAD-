namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class AiProviderOptions
{
    public const string SectionName = "AiProviders";
    public List<AiProviderEndpointOptions> Providers { get; set; } = new();
}

public sealed class AiProviderEndpointOptions
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string WireProtocol { get; set; } = "OpenAIChatCompletions";
    public string Endpoint { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;
    public string PinnedProvider { get; set; } = string.Empty;
    public int MaximumOutputTokens { get; set; } = 4096;
    public string SecretReference { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    // Null means unknown. Populate only from operator-reviewed current provider documentation.
    public int? MaximumInputTokens { get; set; }
    public bool StructuredOutputVerified { get; set; }
    // Operator-reviewed documentation, never inferred from model name. Default off.
    public bool VisionEnabled { get; set; }
    public string VisionDocumentationUrl { get; set; } = string.Empty;
}
