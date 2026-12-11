using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class AiProviderOptionsValidator : IValidateOptions<AiProviderOptions>
{
    public ValidateOptionsResult Validate(string? name, AiProviderOptions options)
    {
        var errors = new List<string>();
        if (options.Providers is null || options.Providers.Any(provider => provider is null))
            return ValidateOptionsResult.Fail("AI provider configuration cannot contain a null list/entry.");
        if (options.Providers.Count > 32) errors.Add("At most 32 AI providers may be configured.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in options.Providers)
        {
            if (string.IsNullOrWhiteSpace(provider.Id) || provider.Id.Length > 120 || provider.Id.Any(char.IsControl) || provider.Id != provider.Id.Trim() || !ids.Add(provider.Id)) errors.Add("AI provider IDs must be present and unique.");
            if (provider.MaximumInputTokens is < 1 or > 2_000_000) errors.Add("Reviewed provider token limit must be within [1, 2000000], or null when unknown.");
            if (provider.ReviewedModels is null || provider.ReviewedModels.Count > 100 || provider.ReviewedModels.Any(m => m is null) ||
                provider.ReviewedModels.Select(m => m.ModelId).Distinct(StringComparer.Ordinal).Count() != provider.ReviewedModels.Count)
                errors.Add("Reviewed model profiles must be bounded, non-null and unique per provider.");
            else foreach (var model in provider.ReviewedModels)
            {
                try { model.Validate(); if (model.ProviderId != provider.Id) errors.Add("Reviewed model provider binding is invalid."); }
                catch (ArgumentException) { errors.Add("Reviewed model metadata/source/schema is invalid."); }
            }
            try { JJ.JewelCad.Infrastructure.Http.AiProviderWireProtocol.ValidateSecretReferences(provider); }
            catch (ArgumentException) { errors.Add("All providers, including disabled entries, require opaque secret references; raw credentials/URLs are forbidden."); }
            if (!provider.Enabled) continue;
            if (string.IsNullOrWhiteSpace(provider.Model)) errors.Add($"Enabled AI provider '{provider.Id}' requires a model ID.");
            try { _ = JJ.JewelCad.Infrastructure.Http.AiProviderWireProtocol.ValidateEndpoint(provider); }
            catch (ArgumentException) { errors.Add("Enabled AI provider endpoint/model/protocol is invalid; no embedded credentials or query keys are allowed."); }
            if (provider.AuthenticationRequired && string.IsNullOrWhiteSpace(provider.SecretReference)) errors.Add($"Enabled AI provider '{provider.Id}' requires an OS secret reference, not a key in configuration.");
            if ((provider.SecretReference ?? string.Empty).Contains("key=", StringComparison.OrdinalIgnoreCase) || (provider.SecretReference ?? string.Empty).StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
                errors.Add($"AI provider '{provider.Id}' must use an opaque secret reference; credential values are forbidden in configuration.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
