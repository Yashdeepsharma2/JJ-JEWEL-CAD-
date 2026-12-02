using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

/// <summary>
/// Catalogue behaviour against an in-memory store: stable identifiers, duplicate detection, search,
/// rename/duplicate/remove, and the corruption-tolerant load path. Authored but not executed here.
/// </summary>
public sealed class GemstoneCatalogueTests
{
    [Fact]
    public void Save_AssignsStableIdentifierAndPersists()
    {
        var store = new InMemoryStore();
        var catalogue = new GemstoneCatalogue(store);
        var entry = CreateEntry("Round brilliant", 6.5d);

        var saved = catalogue.Save(entry);

        Assert.True(saved.Succeeded);
        Assert.NotNull(saved.Saved);
        Assert.Single(store.Entries);
        Assert.Equal(saved.Saved!.Id, store.Entries[0].Id);
    }

    [Fact]
    public void Save_ReportsNearDuplicateInsteadOfSilentlyOverwriting()
    {
        var store = new InMemoryStore();
        var catalogue = new GemstoneCatalogue(store);
        Assert.True(catalogue.Save(CreateEntry("First", 6.5d)).Succeeded);

        var duplicate = catalogue.Save(CreateEntry("Second", 6.52d));

        Assert.False(duplicate.Succeeded);
        Assert.Single(duplicate.DuplicateCandidates);
        Assert.Equal("First", duplicate.DuplicateCandidates[0].Definition.Name);
    }

    [Fact]
    public void Save_AllowsDuplicateWhenExplicitlyRequested()
    {
        var store = new InMemoryStore();
        var catalogue = new GemstoneCatalogue(store);
        catalogue.Save(CreateEntry("First", 6.5d));

        var duplicate = catalogue.Save(CreateEntry("Second", 6.5d), allowDuplicate: true);

        Assert.True(duplicate.Succeeded);
        Assert.Equal(2, store.Entries.Count);
    }

    [Fact]
    public void List_FiltersBySearchCategoryAndShape()
    {
        var store = new InMemoryStore();
        var catalogue = new GemstoneCatalogue(store);
        catalogue.Save(CreateEntry("Ruby oval", 6.5d, GemstoneCategory.Ruby, GemstoneShape.Oval), allowDuplicate: true);
        catalogue.Save(CreateEntry("Diamond round", 6.5d), allowDuplicate: true);

        Assert.Single(catalogue.List("ruby"));
        Assert.Single(catalogue.List(category: GemstoneCategory.Diamond));
        Assert.Single(catalogue.List(shape: GemstoneShape.Oval));
        Assert.Equal(2, catalogue.List().Count);
    }

    [Fact]
    public void Rename_Duplicate_AndRemove_KeepIdentifiersStable()
    {
        var store = new InMemoryStore();
        var catalogue = new GemstoneCatalogue(store);
        var saved = catalogue.Save(CreateEntry("Original", 6.5d)).Saved!;

        var renamed = catalogue.Rename(saved.Id, "Renamed");
        Assert.Equal(saved.Id, renamed.Id);
        Assert.Equal("Renamed", renamed.Definition.Name);

        var copy = catalogue.Duplicate(saved.Id, "Copy");
        Assert.NotEqual(saved.Id, copy.Id);
        Assert.Equal("Copy", copy.Definition.Name);

        Assert.True(catalogue.Remove(saved.Id));
        Assert.False(catalogue.Remove(saved.Id));
        Assert.Single(store.Entries);
    }

    [Fact]
    public void Get_UnknownIdentifier_ThrowsTypedException()
    {
        var catalogue = new GemstoneCatalogue(new InMemoryStore());
        Assert.Throws<GemstoneCatalogueEntryNotFoundException>(() => catalogue.Get("missing"));
    }

    [Fact]
    public void CorruptStore_LoadsEmptyWithDiagnostics()
    {
        var store = new InMemoryStore { FailLoad = true };
        var catalogue = new GemstoneCatalogue(store);

        var (entries, diagnostics) = catalogue.LoadWithDiagnostics();

        Assert.Empty(entries);
        Assert.NotEmpty(diagnostics);
    }

    private static GemstoneCatalogueEntry CreateEntry(string name, double length, GemstoneCategory category = GemstoneCategory.Diamond, GemstoneShape shape = GemstoneShape.Round)
    {
        var dimensions = GemstoneDimensions.FromMillimeters(length, length, length * 0.61d);
        var definition = GemstoneDefinition.Create(name, category, shape, GemstoneCut.RoundBrilliant, dimensions);
        return GemstoneCatalogueEntry.FromDefinition(definition);
    }

    private sealed class InMemoryStore : IGemstoneCatalogueStore
    {
        public List<GemstoneCatalogueEntry> Entries { get; } = new();
        public bool FailLoad { get; set; }

        public IReadOnlyList<GemstoneCatalogueEntry> LoadAll(out IReadOnlyList<string> loadDiagnostics)
        {
            if (FailLoad)
            {
                loadDiagnostics = new[] { "gemstone-catalogue.corrupt_file: The test store was asked to fail." };
                throw new IOException("Simulated unreadable catalogue.");
            }
            loadDiagnostics = Array.Empty<string>();
            return Entries.ToArray();
        }

        public void SaveAll(IReadOnlyList<GemstoneCatalogueEntry> entries)
        {
            Entries.Clear();
            Entries.AddRange(entries);
        }

        public void ExportToFile(string path, IReadOnlyList<GemstoneCatalogueEntry> entries) =>
            throw new NotSupportedException("The in-memory test store does not export.");

        public GemstoneCatalogueImportResult ImportFromFile(string path, GemstoneCatalogueImportMode mode) =>
            throw new NotSupportedException("The in-memory test store does not import.");
    }
}
