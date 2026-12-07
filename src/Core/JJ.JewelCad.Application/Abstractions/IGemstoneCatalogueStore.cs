using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>How an imported catalogue file combines with the existing library.</summary>
public enum GemstoneCatalogueImportMode
{
    /// <summary>Existing entries keep their identifiers; entries whose identifier or fingerprint already exists are skipped and reported.</summary>
    MergeSkipDuplicates = 0,

    /// <summary>The imported entries replace the whole library. Only use after the user confirms.</summary>
    ReplaceAll = 1
}

/// <summary>Outcome of one catalogue import.</summary>
public sealed record GemstoneCatalogueImportResult(
    int ImportedCount,
    int SkippedCount,
    IReadOnlyList<string> Diagnostics);

/// <summary>Persistence boundary for the gemstone catalogue. Implementations must tolerate corrupted entries.</summary>
public interface IGemstoneCatalogueStore
{
    /// <summary>Loads every stored entry. Valid entries are returned; corrupted entries are reported through diagnostics.</summary>
    public IReadOnlyList<GemstoneCatalogueEntry> LoadAll(out IReadOnlyList<string> loadDiagnostics);

    /// <summary>Atomically replaces the stored catalogue with the supplied entries.</summary>
    public void SaveAll(IReadOnlyList<GemstoneCatalogueEntry> entries);

    /// <summary>Writes the supplied entries to an external file (validated, bounded, atomic).</summary>
    public void ExportToFile(string path, IReadOnlyList<GemstoneCatalogueEntry> entries);

    /// <summary>Reads, validates, and merges/replaces catalogue entries from an external file. Never throws for data problems; problems are reported.</summary>
    public GemstoneCatalogueImportResult ImportFromFile(string path, GemstoneCatalogueImportMode mode);
}
