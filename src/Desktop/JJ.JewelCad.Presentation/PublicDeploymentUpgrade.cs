using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace JJ.JewelCad.Presentation;

/// <summary>Move only the exact retired, shipped deployment to its approved replacement.</summary>
public static class PublicDeploymentUpgrade
{
    private const string RetiredUrl = "https://zyalizjipsisdohhktzk.supabase.co";
    private const string RetiredKey = "sb_publishable_USWWYO6WNu6LDtYUQ0zEMw_ED9-0lqP";
    private const string RetiredVerifier = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEPpTK4yBNENJQGYMvNSOxez5bfTcMYjXO3DuBcheOO+8MGikiebQOOIN4lVQPCRO0wxu5roV/5vEzfFnvgWfJtQ==";

    public static bool Apply(JsonObject configuration, JsonObject bundled, bool hasEnvironmentOverride)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(bundled);
        if (hasEnvironmentOverride) return false;
        var url = configuration["Supabase"]?["ProjectUrl"]?.GetValue<string>();
        var key = configuration["Supabase"]?["PublicKey"]?.GetValue<string>();
        var verifier = configuration["Licensing"]?["EntitlementVerificationPublicKeySpki"]?.GetValue<string>();
        var blank = string.IsNullOrWhiteSpace(url) && string.IsNullOrWhiteSpace(key);
        var retired = string.Equals(url, RetiredUrl, StringComparison.Ordinal) &&
            string.Equals(key, RetiredKey, StringComparison.Ordinal) &&
            (string.IsNullOrWhiteSpace(verifier) || string.Equals(verifier, RetiredVerifier, StringComparison.Ordinal));
        if (!blank && !retired) return false;
        // Do not replace a custom administrator-supplied verifier even in an otherwise blank file.
        if (blank && !string.IsNullOrWhiteSpace(verifier)) return false;
        var settings = bundled["Supabase"] as JsonObject
            ?? throw new InvalidDataException("Missing bundled deployment section.");
        var newUrl = settings["ProjectUrl"]?.GetValue<string>();
        var newKey = settings["PublicKey"]?.GetValue<string>();
        var newVerifier = bundled["Licensing"]?["EntitlementVerificationPublicKeySpki"]?.GetValue<string>();
        if (!string.Equals(newUrl, "https://bowmmzebrshmqzqopjgb.supabase.co", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(newKey) || !newKey.StartsWith("sb_publishable_", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(newVerifier))
            throw new InvalidDataException("Invalid approved replacement deployment.");
        using var algorithm = ECDsa.Create();
        algorithm.ImportSubjectPublicKeyInfo(Convert.FromBase64String(newVerifier), out var read);
        if (algorithm.KeySize != 256 || read != Convert.FromBase64String(newVerifier).Length)
            throw new InvalidDataException("Expected a complete P-256 public verifier.");
        // Validate all fields first, then replace the project/key/verifier together.
        configuration["Supabase"] = settings.DeepClone();
        var licensing = configuration["Licensing"] as JsonObject ?? new JsonObject();
        licensing["EntitlementVerificationPublicKeySpki"] = newVerifier;
        if (configuration["Licensing"] is null) configuration["Licensing"] = licensing;
        return true;
    }
}
