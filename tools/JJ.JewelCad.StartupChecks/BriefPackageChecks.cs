using System.IO.Compression;
using System.Text;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Briefs;
using JJ.JewelCad.Domain.RingStudio;
using JJ.JewelCad.Infrastructure.Files;

internal static class BriefPackageChecks
{
    public static async Task RunAsync()
    {
        var zip = Package(("refs/brief.txt", Encoding.UTF8.GetBytes("scale unknown")), ("refs/unsupported.xyz", new byte[] { 1, 2, 3 }));
        var review = ReferencePackageReader.Review(zip);
        if (review.Entries.Count != 2 || review.Entries[1].Supported) throw new Exception("ZIP review silently enabled unsupported files.");
        string root;
        using (var lease = await ReferencePackageReader.ExtractAsync(zip, review.SourceSha256, true, CancellationToken.None))
        {
            root = lease.Root;
            if (!File.ReadAllBytes(Path.Combine(root, "source.zip")).SequenceEqual(zip) ||
                File.ReadAllText(Path.Combine(root, "assets", "refs", "brief.txt")) != "scale unknown" || lease.Files.Any(f => f.Sha256.Length != 64)) throw new Exception("ZIP original/hash/relative-structure preservation failed.");
        }
        if (Directory.Exists(root)) throw new Exception("Owned ZIP extraction not cleaned on dispose.");
        Reject(() => ReferencePackageReader.Review(Package(("../escape.txt", new byte[] { 1 }))));
        Reject(() => ReferencePackageReader.Review(Package(("a.txt", new byte[] { 1 }), ("A.txt", new byte[] { 2 }))));
        Reject(() => ReferencePackageReader.Review(Package(("a", new byte[] { 1 }), ("a/b.txt", new byte[] { 2 }))));
        Reject(() => ReferencePackageReader.Review(Package(("nested.zip", new byte[] { 1 }))));
        Reject(() => ReferencePackageReader.Review(Package(("bomb.txt", new byte[200000]))));
        Reject(() => ReferencePackageReader.Review(Package(("CON.txt", new byte[] { 1 }))));
        await RejectAsync(() => ReferencePackageReader.ExtractAsync(zip, "changed", true, CancellationToken.None));
        await RejectAsync(() => ReferencePackageReader.ExtractAsync(zip, review.SourceSha256, false, CancellationToken.None));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await RejectAsync(() => ReferencePackageReader.ExtractAsync(zip, review.SourceSha256, true, cancellation.Token));
        using (var stored = new MemoryStream())
        {
            var payload = Encoding.UTF8.GetBytes("CRC-stored-sample-unique");
            using (var archive = new ZipArchive(stored, ZipArchiveMode.Create, true))
            { using var entry = archive.CreateEntry("crc.txt", CompressionLevel.NoCompression).Open(); entry.Write(payload); }
            var corrupt = stored.ToArray(); var offset = corrupt.AsSpan().IndexOf(payload);
            if (offset < 0) throw new Exception("Stored CRC fixture malformed.");
            corrupt[offset] ^= 1;
            var corruptReview = ReferencePackageReader.Review(corrupt); // metadata review cannot certify payload integrity
            await RejectAsync(() => ReferencePackageReader.ExtractAsync(corrupt, corruptReview.SourceSha256, true, CancellationToken.None));
        }
        var retentionRoot = Path.Combine(Path.GetTempPath(), "jj-retention-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(retentionRoot);
        try
        {
            var now = DateTimeOffset.UtcNow;
            string Owned(string suffix, DateTimeOffset created)
            {
                var name = ReferencePackageRetention.Prefix + suffix;
                var path = Path.Combine(retentionRoot, name); Directory.CreateDirectory(path);
                File.WriteAllText(Path.Combine(path, ReferencePackageRetention.Marker), System.Text.Json.JsonSerializer.Serialize(new { SchemaVersion = 1, Folder = name, CreatedAt = created }));
                File.WriteAllText(Path.Combine(path, "asset.txt"), "fixture"); return path;
            }
            var expired = Owned(Guid.NewGuid().ToString("N"), now.AddHours(-25));
            var fresh = Owned(Guid.NewGuid().ToString("N"), now);
            var active = Owned(Guid.NewGuid().ToString("N"), now.AddHours(-25));
            var unmarked = Path.Combine(retentionRoot, ReferencePackageRetention.Prefix + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(unmarked);
            using (var held = new FileStream(Path.Combine(active, ReferencePackageRetention.Marker), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var cleanup = ReferencePackageRetention.CleanupExpired(retentionRoot, now, TimeSpan.FromHours(24));
                if (cleanup.Removed != 1 || Directory.Exists(expired) || !Directory.Exists(fresh) || !Directory.Exists(active) || !Directory.Exists(unmarked))
                    throw new Exception("Retention deleted active/fresh/unmarked data or retained expired owned folder.");
            }
            if (ReferencePackageRetention.CleanupExpired(retentionRoot, now, TimeSpan.FromHours(24)).Removed != 1)
                throw new Exception("Released expired lease was not eligible for explicit cleanup.");
        }
        finally { Directory.Delete(retentionRoot, true); }
        var lengths = BriefMeasurementReader.Review("diameter: 1 in\ndiameter: 25.40 mm\nwidth: 2 cm\nwidth: 19 mm", "fixture paragraph 1");
        if (lengths.Measurements.Count != 4 || lengths.Measurements[0].Millimeters != 25.4m || lengths.Measurements[1].WrittenDecimalPlaces != 2 || !lengths.HasConflicts)
            throw new Exception("Explicit measurement conversion/precision/conflict fixture failed.");
        if (BriefMeasurementReader.Review("diameter: 1 in\ndiameter: 25.4 mm", "fixture").HasConflicts ||
            BriefMeasurementReader.Review("diameter: 1/2 in", "fixture").Measurements.Count != 0) throw new Exception("Unsupported fractions/equivalent units treated incorrectly.");
        var missing = new StructuredDesignBrief(1, BriefProduct.Pendant, "", "", "", "", "पेंडेंट चाहिए");
        if (missing.Missing().Count != 4 || !missing.ComposeForReview().Contains("UNKNOWN", StringComparison.Ordinal)) throw new Exception("Brief invented critical values.");
        var table = new RingSizeStandard("fixture-only", "synthetic table, not a standard", new Dictionary<string, double> { ["known"] = 18.2 });
        if (BriefMeasurementReader.RingDiameter(table, "known").DiameterMm != 18.2) throw new Exception("Explicit supplied size lookup failed.");
        Reject(() => BriefMeasurementReader.RingDiameter(table, "invented"));
        var suppliedTable = RingSizeStandardFile.Read(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"id\":\"synthetic\",\"source\":\"Synthetic fixture, not an international standard\",\"diametersMm\":{\"label-A\":18.2}}"));
        if (suppliedTable.SizeLabels.Single() != "label-A" || suppliedTable.Diameter("label-A").Millimeters != 18.2) throw new Exception("Sourced table changed labels/diameters.");
        Reject(() => RingSizeStandardFile.Read(Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"id\":\"synthetic\",\"source\":\"fixture\",\"diametersMm\":{\"A\":18,\"A\":19}}")));
        Reject(() => suppliedTable.Diameter("unlisted"));
        var finding = new ReferenceRequirement("finding-1", "Possible repeated setting, unverified", ReferenceClaimKind.AiEstimate, "supplied", new ReferenceRegion(0, 0, 0.5, 0.5), null, false);
        finding.Validate(new[] { "supplied" });
        Reject(() => (finding with { ReferenceId = "invented" }).Validate(new[] { "supplied" }));
        Reject(() => (finding with { Region = new ReferenceRegion(0.9, 0, 0.5, 0.5) }).Validate(new[] { "supplied" }));
        var folder = Path.Combine(Path.GetTempPath(), "jj-brief-check-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "brief.json"); DesignBriefFile.SaveNew(path, missing);
            if (DesignBriefFile.Load(path) != missing) throw new Exception("Reusable brief failed round trip.");
            Reject(() => DesignBriefFile.SaveNew(path, missing));
            File.WriteAllText(path, "{\"SchemaVersion\":1,\"SchemaVersion\":1}"); Reject(() => DesignBriefFile.Load(path));
        }
        finally { Directory.Delete(folder, true); }
        Console.WriteLine("Synthetic ZIP/brief/measurement/evidence checks passed; not parser sandbox/native CAD/vision/measurement certification.");
    }
    private static byte[] Package(params (string Path, byte[] Bytes)[] entries)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true)) foreach (var entry in entries)
        { using var stream = zip.CreateEntry(entry.Path, CompressionLevel.Optimal).Open(); stream.Write(entry.Bytes); }
        return output.ToArray();
    }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or UnauthorizedAccessException or System.Text.Json.JsonException) { return; }
        throw new Exception("Unsafe brief/package fixture accepted.");
    }
    private static async Task RejectAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or UnauthorizedAccessException or OperationCanceledException) { return; }
        throw new Exception("Unsafe/unconsented/canceled ZIP extraction accepted.");
    }
}
