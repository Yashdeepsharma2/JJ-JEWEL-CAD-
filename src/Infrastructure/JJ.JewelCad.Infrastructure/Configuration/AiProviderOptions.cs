using JJ.JewelCad.Domain.Models;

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
    public List<AiModelRegistration> ReviewedModels { get; set; } = new();
    public AiProviderEndpointOptions WithReviewedModel(AiModelRegistration model)
    {
        model.Validate();
        if (model.ProviderId != Id || !model.ApprovedForRequests) throw new ArgumentException("Model review does not approve this provider.");
        var copy = (AiProviderEndpointOptions)MemberwiseClone();
        copy.Model = model.ModelId; copy.MaximumInputTokens = model.ContextTokens;
        copy.StructuredOutputVerified = (model.Capabilities & ModelCapabilities.StructuredOutput) != 0;
        copy.VisionEnabled = (model.Capabilities & ModelCapabilities.Vision) != 0;
        copy.VisionDocumentationUrl = copy.VisionEnabled ? model.MetadataSourceUrl ?? string.Empty : string.Empty;
        return copy;
    }
    // Local HTTP is never enabled implicitly. HTTPS remains the remote default.
    public bool AllowLoopbackHttp { get; set; }
    public bool AuthenticationRequired { get; set; } = true;
    public Dictionary<string, string> HeaderSecretReferences { get; set; } = new();
    public string AccountId { get; set; } = string.Empty;
    public string PinnedProvider { get; set; } = string.Empty;
    public int MaximumOutputTokens { get; set; } = 4096;
    public string SecretReference { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    // Opt-in transport only. Partial streamed JSON is never a plan or execution approval.
    public bool StreamTextResponses { get; set; }
    // Null means unknown. Populate only from operator-reviewed current provider documentation.
    public int? MaximumInputTokens { get; set; }
    public bool StructuredOutputVerified { get; set; }
    // Operator-reviewed documentation, never inferred from model name. Default off.
    public bool VisionEnabled { get; set; }
    public string VisionDocumentationUrl { get; set; } = string.Empty;
}
