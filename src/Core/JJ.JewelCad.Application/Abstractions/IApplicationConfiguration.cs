namespace JJ.JewelCad.Application.Abstractions;

public interface IApplicationConfiguration
{
    public string EnvironmentName { get; }
    public string ApplicationName { get; }
    public Uri? SupabaseProjectUrl { get; }
    public string? SupabasePublicKey { get; }
    public Uri? DefaultAiEndpoint { get; }
    public string? DefaultAiSecretReference { get; }
}
