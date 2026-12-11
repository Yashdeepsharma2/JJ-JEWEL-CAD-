using System.Text.Json.Nodes;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Infrastructure.Files;

internal static class GemstonePersistenceChecks
{
    public static void Run()
    {
        var definition = GemstoneDefinition.Create("Synthetic round", GemstoneCategory.Diamond, GemstoneShape.Round,
            GemstoneCut.RoundBrilliant, GemstoneDimensions.FromMillimeters(2, 2, 1.22));
        if (!definition.Validate().IsValid) throw new Exception("Valid synthetic gemstone refused.");
        foreach (var invalid in new[] {
            definition with { Dimensions = new GemstoneDimensions(double.NaN, 2, 1) },
            definition with { Dimensions = null! }, definition with { CutParameters = null! },
            definition with { CutParameters = definition.CutParameters with { Facets = null! } },
            definition with { Category = (GemstoneCategory)999 }, definition with { Cut = (GemstoneCut)999 },
            definition with { Shape = (GemstoneShape)999 }, definition with { Name = "" } })
            if (invalid.Validate().IsValid) throw new Exception("Bypassed factory passed definition validation.");
        Refuse(() => GemstoneCatalogueEntry.FromDefinition(definition, densityGramsPerCubicCentimeter: 3.1));
        Refuse(() => GemstoneCatalogueEntry.FromDefinition(definition, densityGramsPerCubicCentimeter: double.NaN, densitySource: " "));
        Refuse(() => GemstoneCatalogueEntry.FromDefinition(definition with { Category = GemstoneCategory.Other }));
        var entry = GemstoneCatalogueEntry.FromDefinition(definition, densityGramsPerCubicCentimeter: 3.1, densitySource: "Synthetic test fixture", isVerifiedReferenceData: true);
        if (entry.DensitySource != "Synthetic test fixture" || entry.DensityGramsPerCubicCentimeter != 3.1) throw new Exception("Density provenance substituted.");
        foreach (var invalid in new[] { entry with { KnownCaratWeight = double.NaN }, entry with { DensityGramsPerCubicCentimeter = -1 },
            entry with { RefractiveIndex = 2, RefractiveIndexSource = null }, entry with { DensitySource = " " },
            entry with { Version = 99 }, entry with { Id = Guid.Empty.ToString() } }) Refuse(invalid.ValidateForCatalogue);
        var directory = Path.Combine(Path.GetTempPath(), "jj-gemstone-regression-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var live = Path.Combine(directory, "live.json");
            var exported = Path.Combine(directory, "export.json");
            var store = new JsonFileGemstoneCatalogueStore(live);
            store.SaveAll(new[] { entry });
            if (store.LoadAll(out var diagnostics).Count != 1 || diagnostics.Count != 0) throw new Exception("Valid catalogue round trip failed.");
            store.ExportToFile(exported, new[] { entry });
            var target = new JsonFileGemstoneCatalogueStore(Path.Combine(directory, "imported.json"));
            var imported = target.ImportFromFile(exported, GemstoneCatalogueImportMode.MergeSkipDuplicates);
            if (imported.ImportedCount != 1 || target.LoadAll(out _)[0].IsVerifiedReferenceData)
                throw new Exception("Imported untrusted attestation adopted as locally verified.");
            Refuse(() => store.ImportFromFile(exported, (GemstoneCatalogueImportMode)99));
            Refuse(() => store.ImportFromFile(live, GemstoneCatalogueImportMode.ReplaceAll));
            var before = File.ReadAllText(live);
            Refuse(() => store.SaveAll(new[] { entry with { DensityGramsPerCubicCentimeter = double.NaN } }));
            Refuse(() => store.SaveAll(new[] { entry, entry }));
            Refuse(() => store.SaveAll(new GemstoneCatalogueEntry[] { null! }));
            if (File.ReadAllText(live) != before) throw new Exception("Invalid save damaged existing catalogue.");
            var json = JsonNode.Parse(File.ReadAllText(exported))!;
            json["entries"]![0]!["knownCaratWeight"] = -3;
            File.WriteAllText(exported, json.ToJsonString());
            if (new JsonFileGemstoneCatalogueStore(exported).LoadAll(out diagnostics).Count != 0 || diagnostics.Count == 0)
                throw new Exception("Unvalidated persisted weight adopted.");
            store.ExportToFile(exported, new[] { entry });
            File.WriteAllText(live, "{private-corrupt-payload");
            var corrupt = File.ReadAllText(live);
            if (store.LoadAll(out diagnostics).Count != 0 || diagnostics.Count == 0 || File.ReadAllText(live) != corrupt)
                throw new Exception("Reading corrupt catalogue silently relocated original or omitted diagnostics.");
            imported = store.ImportFromFile(exported, GemstoneCatalogueImportMode.MergeSkipDuplicates);
            if (imported.ImportedCount != 0 || File.ReadAllText(live) != corrupt || imported.Diagnostics.Any(d => d.Contains("private-corrupt-payload")))
                throw new Exception("Merge overwrote unreadable catalogue or disclosed raw JSON.");
            var brokenStore = new DiagnosticStore(entry);
            var catalogue = new GemstoneCatalogue(brokenStore);
            try { catalogue.Save(entry, true); throw new Exception("Partial load silently overwritten."); }
            catch (InvalidOperationException) { }
            if (brokenStore.Written) throw new Exception("Unsafe partial catalogue write attempted.");
        }
        finally { Directory.Delete(directory, true); }
        Console.WriteLine("PASS: gemstone factory-bypass/provenance checks, real JSON round trip, metadata refusal, untrusted import attestation and corrupt-merge preservation; synthetic data only.");
    }
    private static void Refuse(Action action)
    {
        try { action(); } catch (DomainValidationException) { return; }
        throw new Exception("Invalid gemstone catalogue state accepted.");
    }
    private sealed class DiagnosticStore(GemstoneCatalogueEntry entry) : IGemstoneCatalogueStore
    {
        public bool Written { get; private set; }
        public IReadOnlyList<GemstoneCatalogueEntry> LoadAll(out IReadOnlyList<string> loadDiagnostics)
        { loadDiagnostics = new[] { "one entry skipped" }; return new[] { entry }; }
        public void SaveAll(IReadOnlyList<GemstoneCatalogueEntry> entries) => Written = true;
        public void ExportToFile(string path, IReadOnlyList<GemstoneCatalogueEntry> entries) => throw new NotSupportedException();
        public GemstoneCatalogueImportResult ImportFromFile(string path, GemstoneCatalogueImportMode mode) => throw new NotSupportedException();
    }
}
