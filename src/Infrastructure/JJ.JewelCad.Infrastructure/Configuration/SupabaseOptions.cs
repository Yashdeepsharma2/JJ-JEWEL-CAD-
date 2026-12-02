namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class SupabaseOptions
{
    public const string SectionName = "Supabase";
    public string? ProjectUrl { get; set; }
    public string? PublicKey { get; set; }
    public bool IsConfigured => Uri.TryCreate(ProjectUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrWhiteSpace(PublicKey);

    public Uri? GetProjectUri()
    {
        if (!Uri.TryCreate(ProjectUrl, UriKind.Absolute, out var uri)) return null;
        return uri;
    }
}
