using System.Text.Json.Nodes;
using JJ.JewelCad.Presentation;

internal static class DeploymentConfigurationChecks
{
    public static void Run()
    {
        var bundled = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "public-deployment.json")))!.AsObject();
        var fresh = JsonNode.Parse("""{"Supabase":{"ProjectUrl":null,"PublicKey":null},"Licensing":{"EntitlementVerificationPublicKeySpki":null},"Preferences":{"theme":"dark"}}""")!.AsObject();
        if (!BundledDeploymentConfiguration.Apply(fresh, bundled, false) || fresh["Preferences"]?["theme"]?.GetValue<string>() != "dark")
            throw new InvalidOperationException("Blank configuration was not configured without touching preferences.");
        var before = fresh.ToJsonString();
        if (BundledDeploymentConfiguration.Apply(fresh, bundled, false) || fresh.ToJsonString() != before)
            throw new InvalidOperationException("Bundled configuration is not idempotent.");
        foreach (var input in new[]
        {
            """{"Supabase":{"ProjectUrl":"https://custom.example","PublicKey":"sb_publishable_custom"}}""",
            """{"Supabase":{"ProjectUrl":null,"PublicKey":"sb_publishable_custom"}}"""
        })
        {
            var custom = JsonNode.Parse(input)!.AsObject();
            var original = custom.ToJsonString();
            if (BundledDeploymentConfiguration.Apply(custom, bundled, false) || custom.ToJsonString() != original)
                throw new InvalidOperationException("Custom or partial deployment was changed.");
        }
        var blank = new JsonObject();
        if (BundledDeploymentConfiguration.Apply(blank, bundled, true) || blank.Count != 0)
            throw new InvalidOperationException("Environment override was changed.");
        var invalid = bundled.DeepClone().AsObject();
        invalid["Licensing"]!["EntitlementVerificationPublicKeySpki"] = "not-base64";
        try
        {
            BundledDeploymentConfiguration.Apply(blank, invalid, false);
            throw new InvalidOperationException("Invalid verifier accepted.");
        }
        catch (FormatException) { }
        if (blank.Count != 0) throw new InvalidOperationException("Validation failure partially mutated configuration.");
        Console.WriteLine("PASS: fresh deployment configuration, preference retention, idempotence, custom/environment isolation and invalid-verifier rejection.");
    }
}
