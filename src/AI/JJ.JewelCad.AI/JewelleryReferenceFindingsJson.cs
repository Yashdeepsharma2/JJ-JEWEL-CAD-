using System.Text.Json;
using JJ.JewelCad.Domain.Briefs;

namespace JJ.JewelCad.AI;

/// <summary>Provider-reported observations, never measured dimensions, authenticated facts or execution authority.</summary>
public static class JewelleryReferenceFindingsJson
{
    public static IReadOnlyList<ReferenceRequirement> Parse(JsonElement rows, IReadOnlyCollection<string> suppliedIds)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 32 || suppliedIds is null || suppliedIds.Count is < 1 or > 3 || suppliedIds.Distinct(StringComparer.Ordinal).Count() != suppliedIds.Count)
            throw new JsonException("Bounded findings and exact supplied reference identities required.");
        var findings = new List<ReferenceRequirement>();
        foreach (var row in rows.EnumerateArray())
        {
            RequireKeys(row, new[] { "id", "text", "kind", "referenceId", "region", "reportedConfidence" });
            var kind = row.GetProperty("kind").GetString() switch
            {
                "observation" => ReferenceClaimKind.AiObservation,
                "estimate" => ReferenceClaimKind.AiEstimate,
                "unknown" => ReferenceClaimKind.Unknown,
                _ => throw new JsonException("Only observation, estimate or unknown finding kinds are accepted from a provider.")
            };
            var regionNode = row.GetProperty("region"); ReferenceRegion? region = null;
            if (regionNode.ValueKind != JsonValueKind.Null)
            {
                RequireKeys(regionNode, new[] { "x", "y", "width", "height" });
                region = new(regionNode.GetProperty("x").GetDouble(), regionNode.GetProperty("y").GetDouble(), regionNode.GetProperty("width").GetDouble(), regionNode.GetProperty("height").GetDouble());
            }
            var confidence = row.GetProperty("reportedConfidence");
            var reference = row.GetProperty("referenceId");
            var finding = new ReferenceRequirement(row.GetProperty("id").GetString() ?? "", row.GetProperty("text").GetString() ?? "", kind,
                reference.ValueKind == JsonValueKind.Null ? null : reference.GetString(), region,
                confidence.ValueKind == JsonValueKind.Null ? null : confidence.GetDouble(), false);
            finding.Validate(suppliedIds);
            if (findings.Any(f => f.Id == finding.Id)) throw new JsonException("Duplicate finding identity.");
            findings.Add(finding);
        }
        return findings.AsReadOnly();
    }
    private static void RequireKeys(JsonElement value, string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new JsonException("Finding object required.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in value.EnumerateObject()) if (!seen.Add(p.Name) || !expected.Contains(p.Name, StringComparer.Ordinal)) throw new JsonException("Unknown/duplicate finding field.");
        if (seen.Count != expected.Length) throw new JsonException("Every finding field is required; unknown confidence/region must be null, not invented.");
    }
}
