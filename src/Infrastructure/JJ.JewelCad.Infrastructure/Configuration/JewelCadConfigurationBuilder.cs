using Microsoft.Extensions.Configuration;

namespace JJ.JewelCad.Infrastructure.Configuration;

public static class JewelCadConfigurationBuilder
{
    public static IConfigurationRoot Build(string contentRoot, string environmentName)
    {
        if (string.IsNullOrWhiteSpace(contentRoot)) throw new ArgumentException("Content root is required.", nameof(contentRoot));
        if (string.IsNullOrWhiteSpace(environmentName)) throw new ArgumentException("Environment name is required.", nameof(environmentName));
        return new ConfigurationBuilder()
            .SetBasePath(Path.GetFullPath(contentRoot))
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
            .AddJsonFile($"appsettings.{environmentName}.json", optional: true, reloadOnChange: true)
            .AddEnvironmentVariables("JJ_")
            .Build();
    }
}
