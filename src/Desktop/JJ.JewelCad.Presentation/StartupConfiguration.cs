using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JJ.JewelCad.Presentation;

/// <summary>Applies bundled public deployment settings without prompting customers or bypassing validation.</summary>
public static class StartupConfiguration
{
    public static bool EnsureConfigured(string product)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var json = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidDataException("Expected an application configuration object.");
        var environmentUrl = Environment.GetEnvironmentVariable("Supabase__ProjectUrl");
        var environmentKey = Environment.GetEnvironmentVariable("Supabase__PublicKey");
        var environmentVerifier = Environment.GetEnvironmentVariable("Licensing__EntitlementVerificationPublicKeySpki");
        var hasOverride = environmentUrl is not null || environmentKey is not null || environmentVerifier is not null;
        if (!hasOverride)
        {
            var defaultsPath = Path.Combine(AppContext.BaseDirectory, "deployment-defaults.json");
            var defaults = JsonNode.Parse(File.ReadAllText(defaultsPath)) as JsonObject
                ?? throw new InvalidDataException("Bundled deployment object is missing.");
            if (BundledDeploymentConfiguration.Apply(json, defaults, false))
            {
                var temporary = path + ".tmp";
                File.WriteAllText(temporary, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporary, path, true);
            }
        }
        // Environment overrides and other administrator deployments remain untouched.
        var url = environmentUrl ?? json["Supabase"]?["ProjectUrl"]?.GetValue<string>();
        var key = environmentKey ?? json["Supabase"]?["PublicKey"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key))
            throw new InvalidDataException("Incomplete administrator deployment configuration.");
        return true;
    }

    public static string DescribeFailure(string product, Exception exception)
    {
        // Do not persist exception messages/values: provider errors can contain credentials.
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), product, "Diagnostics");
        var path = Path.Combine(directory, "startup-error.txt");
        try
        {
            Directory.CreateDirectory(directory);
            using var writer = new StreamWriter(path, false);
            writer.WriteLine(DateTimeOffset.UtcNow.ToString("O"));
            for (Exception? current = exception; current is not null; current = current.InnerException)
            {
                writer.WriteLine(current.GetType().FullName);
                // Extract identifiers only from WPF's fixed read-only-binding diagnostic.
                // Never log arbitrary exception messages (which can contain provider secrets).
                if (current is InvalidOperationException &&
                    current.StackTrace?.Contains("PropertyPathWorker.CheckReadOnly", StringComparison.Ordinal) == true)
                {
                    var binding = System.Text.RegularExpressions.Regex.Match(current.Message,
                        @"read-only property '(?<property>[A-Za-z_][A-Za-z0-9_]{0,127})' of type '(?<type>[A-Za-z_][A-Za-z0-9_.+`]{0,255})'");
                    if (binding.Success)
                        writer.WriteLine($"Read-only binding: {binding.Groups["type"].Value}.{binding.Groups["property"].Value}");
                }
                writer.WriteLine(current.StackTrace);
            }
            return $"{product} could not start. Check appsettings.json and deployment configuration.\n\nSafe technical diagnostics (no configuration values):\n{path}";
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return $"{product} could not start ({exception.GetType().Name}). Diagnostics could not be saved. Check installation-folder permissions and appsettings.json.";
        }
    }
}
