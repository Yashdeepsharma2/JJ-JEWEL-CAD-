using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class SupabaseOptionsValidator : IValidateOptions<SupabaseOptions>
{
    private readonly string _environmentName;

    public SupabaseOptionsValidator(string environmentName) => _environmentName = environmentName;

    public ValidateOptionsResult Validate(string? name, SupabaseOptions options)
    {
        var errors = new List<string>();
        var hasUrl = !string.IsNullOrWhiteSpace(options.ProjectUrl);
        var hasKey = !string.IsNullOrWhiteSpace(options.PublicKey);
        if (hasUrl != hasKey) errors.Add("Supabase ProjectUrl and PublicKey must be configured together.");
        if (!hasUrl && !string.Equals(_environmentName, "Development", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(_environmentName, "Test", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Supabase public client configuration is required outside Development/Test.");
        }

        if (hasUrl && (!Uri.TryCreate(options.ProjectUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            errors.Add("Supabase ProjectUrl must be an absolute HTTPS URL.");
        }

        if (hasKey && (options.PublicKey!.Contains("service_role", StringComparison.OrdinalIgnoreCase) || options.PublicKey.Contains("secret", StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add("Supabase service-role/secret keys are forbidden in desktop configuration.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
