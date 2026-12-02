using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using Xunit;

namespace JJ.JewelCad.Application.Tests;

public sealed class RingDesignTemplateLibraryTests
{
    private static RingDesignParameters SolitaireParameters(string name = "Solitaire") =>
        new(
            RingStyleKind.Solitaire,
            Length.From(17.0d, LengthUnit.Millimeters),
            new RingShankParameters(RingShankKind.Straight, Length.From(3.6d, LengthUnit.Millimeters), Length.From(1.8d, LengthUnit.Millimeters)),
            new RingShoulderParameters(RingShoulderKind.Plain, Length.From(6.0d, LengthUnit.Millimeters), Length.From(1.6d, LengthUnit.Millimeters), Length.From(1.4d, LengthUnit.Millimeters), Length.From(2.0d, LengthUnit.Millimeters)),
            new RingHeadParameters(RingHeadKind.Raised, Length.From(1.2d, LengthUnit.Millimeters)),
            new StoneArrangementParameters(StoneArrangementKind.SingleCenter,
                centerStone: new GemstoneParameters(StoneCutKind.Round, Length.From(6.5d, LengthUnit.Millimeters), Length.From(6.5d, LengthUnit.Millimeters), Length.From(3.9d, LengthUnit.Millimeters))),
            "18K yellow gold",
            name);

    private sealed class InMemoryTemplateStore : IRingDesignTemplateStore
    {
        private List<RingDesignTemplate> _items = new();
        public bool ThrowOnLoad;
        public bool ThrowOnSave;
        public IReadOnlyList<string>? ForcedDiagnostics;

        public IReadOnlyList<RingDesignTemplate> LoadAll(out IReadOnlyList<string> loadDiagnostics)
        {
            if (ThrowOnLoad)
            {
                loadDiagnostics = new[] { "simulated store failure" };
                throw new IOException("simulated store failure");
            }
            loadDiagnostics = ForcedDiagnostics ?? Array.Empty<string>();
            return _items.ToArray();
        }

        public void SaveAll(IReadOnlyList<RingDesignTemplate> templates)
        {
            if (ThrowOnSave) throw new IOException("simulated save failure");
            _items = templates.ToList();
        }

        public void Seed(params RingDesignTemplate[] templates) => _items.AddRange(templates);
    }

    private static RingDesignTemplateLibrary CreateLibrary(InMemoryTemplateStore store) => new(store);

    [Fact]
    public void SaveNew_CreatesRetrievableTemplate()
    {
        var store = new InMemoryTemplateStore();
        var library = CreateLibrary(store);

        var saved = library.SaveNew(SolitaireParameters(), "Classic solitaire", "Solitaire");

        Assert.Equal(1, saved.Version);
        var loaded = library.Get(saved.TemplateId);
        Assert.Equal("Classic solitaire", loaded.Name);
        Assert.Equal(RingStyleKind.Solitaire, loaded.Parameters.Style);
    }

    [Fact]
    public void SaveNew_RejectsNullParameters()
    {
        var library = CreateLibrary(new InMemoryTemplateStore());

        Assert.Throws<ArgumentNullException>(() => library.SaveNew(null!, "Name", "Category"));
    }

    [Fact]
    public void List_SearchesAndFiltersByCategory()
    {
        var store = new InMemoryTemplateStore();
        var library = CreateLibrary(store);
        library.SaveNew(SolitaireParameters("A"), "Classic yellow", "Solitaire");
        library.SaveNew(SolitaireParameters("B"), "Rose deluxe", "Solitaire");
        library.SaveNew(SolitaireParameters("C"), "Plain wedding", "Wedding");

        Assert.Equal(2, library.List("solitaire").Count);
        Assert.Single(library.List(null, "Wedding"));
        Assert.Single(library.List("rose"));
        Assert.Empty(library.List("no-such-template"));
    }

    [Fact]
    public void Categories_AreDistinctAndOrdered()
    {
        var store = new InMemoryTemplateStore();
        var library = CreateLibrary(store);
        library.SaveNew(SolitaireParameters("A"), "One", "Solitaire");
        library.SaveNew(SolitaireParameters("B"), "Two", "Wedding");
        library.SaveNew(SolitaireParameters("C"), "Three", "Solitaire");

        Assert.Equal(new[] { "Solitaire", "Wedding" }, library.Categories());
    }

    [Fact]
    public void Rename_BumpsVersion()
    {
        var store = new InMemoryTemplateStore();
        var library = CreateLibrary(store);
        var saved = library.SaveNew(SolitaireParameters(), "Before", "Solitaire");

        var renamed = library.Rename(saved.TemplateId, "After");

        Assert.Equal(saved.Version + 1, renamed.Version);
        Assert.Equal("After", library.Get(saved.TemplateId).Name);
    }

    [Fact]
    public void SaveParameters_StoresNewParametersWithBumpedVersion()
    {
        var store = new InMemoryTemplateStore();
        var library = CreateLibrary(store);
        var saved = library.SaveNew(SolitaireParameters("Before"), "Keep", "Solitaire");

        var updated = library.SaveParameters(saved.TemplateId, SolitaireParameters("After"));

        Assert.Equal(saved.Version + 1, updated.Version);
        Assert.Equal("After", library.Get(saved.TemplateId).Parameters.DisplayName);
    }

    [Fact]
    public void Duplicate_CreatesIndependentCopy()
    {
        var store = new InMemoryTemplateStore();
        var library = CreateLibrary(store);
        var saved = library.SaveNew(SolitaireParameters(), "Original", "Solitaire");

        var copy = library.Duplicate(saved.TemplateId, "Copy");

        Assert.NotEqual(saved.TemplateId, copy.TemplateId);
        Assert.Equal("Copy", copy.Name);
        Assert.Equal(2, library.List().Count);

        library.Remove(copy.TemplateId);
        Assert.Single(library.List());
    }

    [Fact]
    public void Remove_ReturnsFalseForUnknownTemplate()
    {
        var library = CreateLibrary(new InMemoryTemplateStore());

        Assert.False(library.Remove(Guid.NewGuid().ToString("D")));
    }

    [Fact]
    public void Get_UnknownTemplate_ThrowsNotFound()
    {
        var library = CreateLibrary(new InMemoryTemplateStore());
        var id = Guid.NewGuid().ToString("D");

        var exception = Assert.Throws<RingDesignTemplateNotFoundException>(() => library.Get(id));
        Assert.Equal(id, exception.TemplateId);
    }

    [Fact]
    public void LoadWithDiagnostics_PropagatesStoreDiagnostics()
    {
        var store = new InMemoryTemplateStore
        {
            ForcedDiagnostics = new[] { "entry 2 was skipped" }
        };
        store.Seed(new RingDesignTemplate(
            Guid.NewGuid().ToString("D"),
            "Seed",
            "Solitaire",
            RingDesignTemplate.CurrentVersion,
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow,
            null,
            SolitaireParameters()));
        var library = CreateLibrary(store);

        var (templates, diagnostics) = library.LoadWithDiagnostics();

        Assert.Single(templates);
        Assert.Contains("entry 2 was skipped", diagnostics);
    }

    [Fact]
    public void LoadWithDiagnostics_StoreFailure_DegradesToEmptyWithDiagnostic()
    {
        var store = new InMemoryTemplateStore { ThrowOnLoad = true };
        var library = CreateLibrary(store);

        var (templates, diagnostics) = library.LoadWithDiagnostics();

        Assert.Empty(templates);
        Assert.NotEmpty(diagnostics);
    }

    [Fact]
    public void Categories_EmptyWhenStoreFails()
    {
        var library = CreateLibrary(new InMemoryTemplateStore { ThrowOnLoad = true });

        Assert.Empty(library.Categories());
    }
}
