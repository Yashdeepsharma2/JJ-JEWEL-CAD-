using System.Text.Json;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Files;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

public sealed class JsonFileRingDesignTemplateStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "jj-jewelcad-tests", Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public JsonFileRingDesignTemplateStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "ring-design-templates.json");
    }

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static RingDesignParameters SolitaireParameters() =>
        new(
            RingStyleKind.Solitaire,
            Length.From(17.0d, LengthUnit.Millimeters),
            new RingShankParameters(RingShankKind.Straight, Length.From(3.6d, LengthUnit.Millimeters), Length.From(1.8d, LengthUnit.Millimeters)),
            new RingShoulderParameters(RingShoulderKind.Plain, Length.From(6.0d, LengthUnit.Millimeters), Length.From(1.6d, LengthUnit.Millimeters), Length.From(1.4d, LengthUnit.Millimeters), Length.From(2.0d, LengthUnit.Millimeters)),
            new RingHeadParameters(RingHeadKind.Raised, Length.From(1.2d, LengthUnit.Millimeters)),
            new StoneArrangementParameters(StoneArrangementKind.SingleCenter,
                centerStone: new GemstoneParameters(StoneCutKind.Round, Length.From(6.5d, LengthUnit.Millimeters), Length.From(6.5d, LengthUnit.Millimeters), Length.From(3.9d, LengthUnit.Millimeters))),
            "18K yellow gold",
            "Solitaire");

    private RingDesignTemplate CreateTemplate(string name = "Solitaire") =>
        new(
            Guid.NewGuid().ToString("D"),
            name,
            "Solitaire",
            RingDesignTemplate.CurrentVersion,
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow,
            "Preview note",
            SolitaireParameters());

    [Fact]
    public void SaveThenLoad_RoundTripsParameters()
    {
        var store = new JsonFileRingDesignTemplateStore(_path);
        var template = CreateTemplate();

        store.SaveAll(new[] { template });
        var loaded = store.LoadAll(out var diagnostics);

        Assert.Empty(diagnostics);
        var roundTripped = Assert.Single(loaded);
        Assert.Equal(template.TemplateId, roundTripped.TemplateId);
        Assert.Equal(template.Name, roundTripped.Name);
        Assert.Equal(template.Category, roundTripped.Category);
        Assert.Equal(RingStyleKind.Solitaire, roundTripped.Parameters.Style);
        Assert.Equal(17.0d, roundTripped.Parameters.InnerDiameter.Millimeters, 6);
        Assert.Equal(RingShankKind.Straight, roundTripped.Parameters.Shank.Kind);
        Assert.Equal(RingHeadKind.Raised, roundTripped.Parameters.Head.Kind);
        Assert.Equal(StoneArrangementKind.SingleCenter, roundTripped.Parameters.Stones.Kind);
        Assert.Equal(6.5d, roundTripped.Parameters.Stones.CenterStone!.Diameter.Millimeters, 6);
        Assert.Equal("18K yellow gold", roundTripped.Parameters.Material);
    }

    [Fact]
    public void SaveAll_ReplacesTheWholeSet()
    {
        var store = new JsonFileRingDesignTemplateStore(_path);
        var first = CreateTemplate("First");
        var second = CreateTemplate("Second");
        store.SaveAll(new[] { first, second });

        store.SaveAll(new[] { first });
        var loaded = store.LoadAll(out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal("First", Assert.Single(loaded).Name);
    }

    [Fact]
    public void LoadAll_MissingFile_ReturnsEmptyWithNoDiagnostics()
    {
        var store = new JsonFileRingDesignTemplateStore(_path);

        var loaded = store.LoadAll(out var diagnostics);

        Assert.Empty(loaded);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void LoadAll_CorruptFile_MovesItAsideAndReturnsEmpty()
    {
        File.WriteAllText(_path, "{ this is not json");
        var store = new JsonFileRingDesignTemplateStore(_path);

        var loaded = store.LoadAll(out var diagnostics);

        Assert.Empty(loaded);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Contains("corrupt_file", StringComparison.Ordinal));
        Assert.False(File.Exists(_path));
        Assert.Single(Directory.GetFiles(_directory, "*.corrupt-*"));
    }

    [Fact]
    public void LoadAll_NewerSchemaVersion_IsRejected()
    {
        File.WriteAllText(_path, "{\"schemaVersion\": 999, \"templates\": []}");
        var store = new JsonFileRingDesignTemplateStore(_path);

        var loaded = store.LoadAll(out var diagnostics);

        Assert.Empty(loaded);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Contains("newer_version", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadAll_InvalidEntry_IsSkippedAndReportedButValidEntriesLoad()
    {
        var store = new JsonFileRingDesignTemplateStore(_path);
        var valid = CreateTemplate("Keep me");
        store.SaveAll(new[] { valid });
        var json = File.ReadAllText(_path);
        // Inject a bogus entry with a non-GUID identifier next to the valid one.
        var bogus = "{\"templateId\":\"not-a-guid\",\"name\":\"Bogus\",\"category\":\"Test\",\"version\":1,\"createdUtc\":\"2026-01-01T00:00:00Z\",\"updatedUtc\":\"2026-01-02T00:00:00Z\",\"previewNote\":null,\"parameters\":null}";
        Assert.True(json.Contains("\"templates\":"));
        json = json.Replace("\"templates\": [", "\"templates\": [" + bogus + ",", StringComparison.Ordinal);
        File.WriteAllText(_path, json);

        var loaded = store.LoadAll(out var diagnostics);

        var template = Assert.Single(loaded);
        Assert.Equal("Keep me", template.Name);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Contains("entry_skipped", StringComparison.Ordinal));
    }

    [Fact]
    public void LoadAll_StyleArrangementMismatch_EntryIsRejected()
    {
        var store = new JsonFileRingDesignTemplateStore(_path);
        store.SaveAll(new[] { CreateTemplate() });
        var json = File.ReadAllText(_path);
        // Corrupt the wire payload: claim a Halo style while keeping a SingleCenter arrangement.
        var tampered = json.Replace("\"style\": 0", "\"style\": 1", StringComparison.Ordinal);
        Assert.NotEqual(json, tampered);
        File.WriteAllText(_path, tampered);

        var loaded = store.LoadAll(out var diagnostics);

        Assert.Empty(loaded);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Contains("entry_skipped", StringComparison.Ordinal));
    }
}
