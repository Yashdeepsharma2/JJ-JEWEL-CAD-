using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>
/// Reusable gemstone catalogue: stable identifiers, save/load/rename/duplicate/edit/remove, search and
/// filtering, duplicate detection, and corruption-tolerant import/export. Persistence is delegated to
/// <see cref="IGemstoneCatalogueStore"/>; this class contains no file or JSON concerns.
/// </summary>
public sealed class GemstoneCatalogue
{
    public const int MaximumEntries = 2_000;
    public const double DuplicateDimensionToleranceMillimeters = 0.05d;

    private readonly IGemstoneCatalogueStore _store;

    public GemstoneCatalogue(IGemstoneCatalogueStore store) =>
        _store = store ?? throw new ArgumentNullException(nameof(store));

    public IReadOnlyList<GemstoneCatalogueEntry> List(string? search = null, GemstoneCategory? category = null, GemstoneShape? shape = null)
    {
        var entries = LoadAll(out _);
        var query = search?.Trim();
        return entries
            .Where(entry => category is null || entry.Definition.Category == category.Value)
            .Where(entry => shape is null || entry.Definition.Shape == shape.Value)
            .Where(entry => query is null || query.Length == 0 || entry.SearchableText.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderBy(entry => entry.Definition.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.UpdatedUtc)
            .ToArray();
    }

    public GemstoneCatalogueEntry Get(string entryId)
    {
        var entry = LoadAll(out _).FirstOrDefault(item => string.Equals(item.Id, entryId, StringComparison.OrdinalIgnoreCase));
        return entry ?? throw new GemstoneCatalogueEntryNotFoundException(entryId);
    }

    /// <summary>Upserts one entry. When allowDuplicate is false and a near-identical entry exists, the candidates are returned instead of saving.</summary>
    public GemstoneCatalogueSaveResult Save(GemstoneCatalogueEntry entry, bool allowDuplicate = false)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));
        entry.ValidateForCatalogue();
        var validation = entry.Definition.Validate();
        if (!validation.IsValid)
            throw new DomainValidationException("The gemstone definition failed validation and was not saved.", nameof(entry));

        var entries = LoadForMutation().ToList();
        var existingIndex = entries.FindIndex(item => string.Equals(item.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
        if (!allowDuplicate)
        {
            // Only *other* entries block a save; re-saving an entry under its own identifier is an update.
            var blocking = FindPotentialDuplicates(entries, entry)
                .Where(candidate => !string.Equals(candidate.Id, entry.Id, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (blocking.Length > 0)
                return new GemstoneCatalogueSaveResult(null, blocking, "A near-identical entry exists. Pass allowDuplicate: true, rename it, or update the existing entry.");
        }
        if (existingIndex >= 0)
            entries[existingIndex] = entry.Touch();
        else
        {
            if (entries.Count >= MaximumEntries)
                throw new InvalidOperationException($"The gemstone catalogue is full ({MaximumEntries} entries).");
            entries.Add(entry);
        }
        _store.SaveAll(entries);
        return new GemstoneCatalogueSaveResult(existingIndex >= 0 ? entries[existingIndex] : entries[entries.Count - 1], Array.Empty<GemstoneCatalogueEntry>(), null);
    }

    public GemstoneCatalogueEntry Rename(string entryId, string name, string? catalogueNotes = null)
    {
        var entry = Get(entryId);
        if ((name is null || string.IsNullOrWhiteSpace(name)) || name.Length > 120)
            throw new DomainValidationException("A gemstone name must contain 1 to 120 characters.", nameof(name));
        var renamed = entry with
        {
            Definition = entry.Definition with { Name = name.Trim() },
            CatalogueNotes = catalogueNotes is null ? entry.CatalogueNotes : ((catalogueNotes is null || string.IsNullOrWhiteSpace(catalogueNotes)) ? null : catalogueNotes.Trim()),
            UpdatedUtc = DateTimeOffset.UtcNow
        };
        var result = Save(renamed, allowDuplicate: true);
        return result.Saved ?? throw new InvalidOperationException("Renaming failed to persist.");
    }

    public GemstoneCatalogueEntry Duplicate(string entryId, string name)
    {
        var entry = Get(entryId);
        var copy = GemstoneCatalogueEntry.FromDefinition(
            entry.Definition with { Id = Guid.NewGuid().ToString("N"), Name = name },
            entry.KnownCaratWeight,
            entry.Colour,
            entry.Transparency,
            entry.RefractiveIndex,
            entry.RefractiveIndexSource,
            entry.DensityGramsPerCubicCentimeter,
            entry.DensitySource,
            entry.IsVerifiedReferenceData,
            entry.CatalogueNotes);
        var result = Save(copy, allowDuplicate: true);
        return result.Saved ?? throw new InvalidOperationException("Duplication failed to persist.");
    }

    public bool Remove(string entryId)
    {
        var entries = LoadForMutation().ToList();
        var removed = entries.RemoveAll(item => string.Equals(item.Id, entryId, StringComparison.OrdinalIgnoreCase)) > 0;
        if (removed) _store.SaveAll(entries);
        return removed;
    }

    /// <summary>Entries considered near-duplicates: same species, shape, cut, and dimensions within tolerance.</summary>
    public IReadOnlyList<GemstoneCatalogueEntry> FindPotentialDuplicates(string entryId)
    {
        var entry = Get(entryId);
        return FindPotentialDuplicates(LoadAll(out _), entry);
    }

    public IReadOnlyList<GemstoneCatalogueEntry> FindPotentialDuplicates(GemstoneCatalogueEntry entry) =>
        FindPotentialDuplicates(LoadAll(out _), entry);

    private static IReadOnlyList<GemstoneCatalogueEntry> FindPotentialDuplicates(IReadOnlyList<GemstoneCatalogueEntry> entries, GemstoneCatalogueEntry candidate)
    {
        var matches = new List<GemstoneCatalogueEntry>();
        var dims = candidate.Definition.Dimensions;
        foreach (var other in entries)
        {
            if (string.Equals(other.Id, candidate.Id, StringComparison.OrdinalIgnoreCase)) continue;
            if (other.Definition.Category != candidate.Definition.Category) continue;
            if (other.Definition.Shape != candidate.Definition.Shape) continue;
            if (other.Definition.Cut != candidate.Definition.Cut) continue;
            var otherDims = other.Definition.Dimensions;
            if (Math.Abs(otherDims.LengthMillimeters - dims.LengthMillimeters) <= DuplicateDimensionToleranceMillimeters &&
                Math.Abs(otherDims.WidthMillimeters - dims.WidthMillimeters) <= DuplicateDimensionToleranceMillimeters &&
                Math.Abs(otherDims.HeightMillimeters - dims.HeightMillimeters) <= DuplicateDimensionToleranceMillimeters)
                matches.Add(other);
        }
        return matches;
    }

    public void Export(string path, IReadOnlyList<GemstoneCatalogueEntry>? entries = null)
    {
        if ((path is null || string.IsNullOrWhiteSpace(path))) throw new DomainValidationException("An export path is required.", nameof(path));
        var selection = entries ?? LoadAll(out _);
        _store.ExportToFile(path, selection);
    }

    public GemstoneCatalogueImportResult Import(string path, GemstoneCatalogueImportMode mode = GemstoneCatalogueImportMode.MergeSkipDuplicates)
    {
        if ((path is null || string.IsNullOrWhiteSpace(path))) throw new DomainValidationException("An import path is required.", nameof(path));
        return _store.ImportFromFile(path, mode);
    }

    /// <summary>Loads entries, skipping corrupted ones, and reports what was skipped. Never throws for data problems.</summary>
    public (IReadOnlyList<GemstoneCatalogueEntry> Entries, IReadOnlyList<string> Diagnostics) LoadWithDiagnostics() =>
        (LoadAll(out var diagnostics), diagnostics);

    private IReadOnlyList<GemstoneCatalogueEntry> LoadForMutation()
    {
        var entries = LoadAll(out var diagnostics);
        if (diagnostics.Count != 0)
            throw new InvalidOperationException("Catalogue load reported skipped/corrupt data. Export/review and explicitly recover before editing; no partial catalogue was written.");
        return entries;
    }

    private IReadOnlyList<GemstoneCatalogueEntry> LoadAll(out IReadOnlyList<string> diagnostics)
    {
        diagnostics = Array.Empty<string>();
        try
        {
            return _store.LoadAll(out diagnostics) ?? Array.Empty<GemstoneCatalogueEntry>();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException or DomainValidationException)
        {
            diagnostics = new[] { $"The gemstone catalogue store could not be read: {exception.GetType().Name}." };
            return Array.Empty<GemstoneCatalogueEntry>();
        }
    }
}

/// <summary>Outcome of one save: either a persisted entry, or the duplicate candidates that blocked the save.</summary>
public sealed record GemstoneCatalogueSaveResult(
    GemstoneCatalogueEntry? Saved,
    IReadOnlyList<GemstoneCatalogueEntry> DuplicateCandidates,
    string? Message)
{
    public bool Succeeded => Saved is not null;
}

/// <summary>Thrown when a catalogue identifier does not resolve inside the library.</summary>
public sealed class GemstoneCatalogueEntryNotFoundException : Exception
{
    public GemstoneCatalogueEntryNotFoundException(string entryId)
        : base($"No gemstone catalogue entry exists with identifier '{entryId}'.") =>
        EntryId = entryId;

    public string EntryId { get; }
}
