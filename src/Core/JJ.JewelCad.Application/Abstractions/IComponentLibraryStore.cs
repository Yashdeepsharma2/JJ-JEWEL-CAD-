using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>How an imported component package combines with the existing library.</summary>
public enum ComponentImportMode
{
    /// <summary>
    /// Adds components the library does not have. A component already present at the same version is skipped and
    /// reported; one present at a lower version is upgraded.
    /// </summary>
    MergeSkipDuplicates = 0,

    /// <summary>
    /// Replaces the whole library. Only after an explicit confirmation, because this deletes the user's own parts.
    /// </summary>
    ReplaceAll = 1
}

/// <summary>One component skipped during an import, with the reason. Reported rather than silently counted.</summary>
public sealed record ComponentImportSkip(string ComponentId, int Version, string Reason);

/// <summary>The outcome of importing a package.</summary>
public sealed record ComponentImportResult(
    int ImportedCount,
    int UpgradedCount,
    int SkippedCount,
    IReadOnlyList<ComponentImportSkip> Skips,
    IReadOnlyList<string> Diagnostics)
{
    public bool Succeeded => Diagnostics.All(diagnostic =>
        !diagnostic.StartsWith("error", StringComparison.OrdinalIgnoreCase));

    public static ComponentImportResult Failed(string message) =>
        new(0, 0, 0, Array.Empty<ComponentImportSkip>(), new[] { $"error: {message}" });
}

/// <summary>
/// A serialisable record of one library component.
///
/// Geometry is stored as a builder kind plus its parameters, not as raw triangles. That is the single most important
/// decision in this file: a triangle dump cannot be re-parameterised, cannot be validated against the builders the
/// application actually ships, and cannot be checked for "is this the component I think it is". Storing the recipe
/// means an imported file is validated by actually building it, so a corrupted or hostile package cannot put a mesh
/// into the library that no code can explain.
/// </summary>
public sealed record ComponentLibraryEntry(
    string ComponentId,
    string Name,
    ComponentCategory Category,
    ComponentKind Kind,
    int Version,
    string Description,
    string Author,
    IReadOnlyList<string> Tags,
    ComponentDimensionUnit Unit,
    string? Material,
    string? PreviewReference,
    DateTimeOffset CreatedAt,
    ComponentScope Scope,
    string BuilderKind,
    IReadOnlyDictionary<string, double> NumericParameters,
    IReadOnlyList<string> Dependencies);

/// <summary>
/// Where the component library lives.
///
/// The contract is deliberately narrow and every member is honest about failure. <see cref="LoadAll"/> reports problems
/// through diagnostics instead of throwing, because a single corrupted entry must not cost the user the rest of their
/// library. <see cref="SaveAll"/> is atomic. Import validates the whole package before it touches the live library, so a
/// bad file cannot damage what is already there.
/// </summary>
public interface IComponentLibraryStore
{
    /// <summary>Loads every stored entry. Corrupted entries are reported through diagnostics and skipped.</summary>
    public IReadOnlyList<ComponentLibraryEntry> LoadAll(out IReadOnlyList<string> diagnostics);

    /// <summary>Atomically replaces the stored library.</summary>
    public void SaveAll(IReadOnlyList<ComponentLibraryEntry> entries);

    /// <summary>Writes an export package. Validated and bounded; never overwrites the live library file.</summary>
    public void ExportToFile(string path, IReadOnlyList<ComponentLibraryEntry> entries);

    /// <summary>
    /// Reads and validates a package, then merges or replaces. Never throws for a data problem; problems are reported
    /// in the result. The live library is untouched unless the entire package validates.
    /// </summary>
    public ComponentImportResult ImportFromFile(string path, ComponentImportMode mode);

    /// <summary>Copies the live library to a timestamped backup and returns its path.</summary>
    public string Backup();

    /// <summary>Restores from a backup file. The current library is preserved as a new backup before the restore.</summary>
    public ComponentImportResult RestoreFrom(string backupPath);
}
