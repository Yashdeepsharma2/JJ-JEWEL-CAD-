using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;

internal static class ReferenceEvidenceChecks
{
    public static void Run()
    {
        const string row = "{\"id\":\"finding-1\",\"text\":\"Possible repeated oval settings; scale unknown\",\"kind\":\"estimate\",\"referenceId\":\"view-1\",\"region\":{\"x\":0.1,\"y\":0.2,\"width\":0.4,\"height\":0.3},\"reportedConfidence\":0.6}";
        var supplied = new[] { "view-1" };
        using (var json = JsonDocument.Parse("[" + row + "]"))
        {
            var result = JewelleryReferenceFindingsJson.Parse(json.RootElement, supplied).Single();
            if (result.ReportedConfidence != .6 || result.Region?.Width != .4 || result.UserReviewed)
                throw new Exception("Structured evidence lost region/confidence or granted approval.");
        }
        foreach (var invalid in new[] {
            "[" + row.Replace("view-1", "invented") + "]",
            "[" + row.Replace("0.6", "1.6") + "]",
            "[" + row.Replace("0.4", "1.4") + "]",
            "[" + row.Replace("\"estimate\"", "\"measured\"") + "]",
            "[" + row + "," + row + "]",
            "[" + row.Replace("\"id\":", "\"userReviewed\":true,\"id\":") + "]"
        })
        {
            try { using var json = JsonDocument.Parse(invalid); JewelleryReferenceFindingsJson.Parse(json.RootElement, supplied); }
            catch (Exception e) when (e is JsonException or DomainValidationException) { continue; }
            throw new Exception("Invented/unsafe provider evidence accepted.");
        }
        Console.WriteLine("PASS: structured reference evidence identity/region/confidence bounds and no provider-supplied approval; synthetic only, no detector accuracy evidence.");
    }
}
