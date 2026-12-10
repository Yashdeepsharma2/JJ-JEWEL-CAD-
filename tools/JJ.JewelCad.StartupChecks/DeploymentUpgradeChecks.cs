using System.Text.Json.Nodes;
using JJ.JewelCad.Presentation;

internal static class DeploymentUpgradeChecks
{
    public static void Run()
    {
        var bundled = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "public-deployment.json")))!.AsObject();
        var fresh = JsonNode.Parse("""{"Supabase":{"ProjectUrl":null,"PublicKey":null},"Licensing":{"EntitlementVerificationPublicKeySpki":null},"Preferences":{"theme":"dark"}}""")!.AsObject();
        if (!PublicDeploymentUpgrade.Apply(fresh, bundled, false) || fresh["Preferences"]?["theme"]?.GetValue<string>() != "dark")
            throw new InvalidOperationException("Blank configuration was not configured without touching preferences.");
        var retired = JsonNode.Parse("""{"Supabase":{"ProjectUrl":"https://zyalizjipsisdohhktzk.supabase.co","PublicKey":"sb_publishable_USWWYO6WNu6LDtYUQ0zEMw_ED9-0lqP"},"Preferences":{"theme":"light"}}""")!.AsObject();
        if (!PublicDeploymentUpgrade.Apply(retired, bundled, false) || retired["Supabase"]!.ToJsonString() != bundled["Supabase"]!.ToJsonString() ||
            retired["Licensing"]?["EntitlementVerificationPublicKeySpki"]?.GetValue<string>() != bundled["Licensing"]?["EntitlementVerificationPublicKeySpki"]?.GetValue<string>())
            throw new InvalidOperationException("Retired deployment was not migrated as one project/key/verifier tuple.");
        var before = retired.ToJsonString();
        if (PublicDeploymentUpgrade.Apply(retired, bundled, false) || retired.ToJsonString() != before)
            throw new InvalidOperationException("Replacement migration is not idempotent.");
        foreach (var input in new[]
        {
            """{"Supabase":{"ProjectUrl":"https://custom.example","PublicKey":"sb_publishable_custom"}}""",
            """{"Supabase":{"ProjectUrl":"https://zyalizjipsisdohhktzk.supabase.co","PublicKey":"sb_publishable_custom"}}""",
            """{"Supabase":{"ProjectUrl":"https://zyalizjipsisdohhktzk.supabase.co","PublicKey":"sb_publishable_USWWYO6WNu6LDtYUQ0zEMw_ED9-0lqP"},"Licensing":{"EntitlementVerificationPublicKeySpki":"custom"}}""",
            """{"Supabase":{"ProjectUrl":null,"PublicKey":"sb_publishable_custom"}}"""
        })
        {
            var custom = JsonNode.Parse(input)!.AsObject();
            var original = custom.ToJsonString();
            if (PublicDeploymentUpgrade.Apply(custom, bundled, false) || custom.ToJsonString() != original)
                throw new InvalidOperationException("Custom or partial deployment was changed.");
        }
        var blank = new JsonObject();
        if (PublicDeploymentUpgrade.Apply(blank, bundled, true) || blank.Count != 0)
            throw new InvalidOperationException("Environment override was changed.");
        var invalid = bundled.DeepClone().AsObject();
        invalid["Licensing"]!["EntitlementVerificationPublicKeySpki"] = "not-base64";
        try
        {
            PublicDeploymentUpgrade.Apply(blank, invalid, false);
            throw new InvalidOperationException("Invalid verifier accepted.");
        }
        catch (FormatException) { }
        if (blank.Count != 0) throw new InvalidOperationException("Validation failure partially mutated configuration.");
        Console.WriteLine("PASS: deployment upgrade atomic tuple, preference retention, idempotence, custom/environment isolation and invalid-verifier rejection.");
    }
}
