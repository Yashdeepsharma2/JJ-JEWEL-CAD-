namespace JJ.JewelCad.Application.Abstractions;

public interface IApplicationConfiguration
{
    string EnvironmentName { get; }
    string ApplicationName { get; }
    Uri? SupabaseProjectUrl { get; }
    string? SupabasePublicKey { get; }
    Uri? DefaultAiEndpoint { get; }
    string? DefaultAiSecretReference { get; }
}
