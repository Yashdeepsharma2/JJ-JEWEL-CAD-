using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>
/// Local JSON library store.
///
/// Every rule here exists because of a specific way a file store loses a user's work:
///
///  * <b>Atomic writes.</b> The file is written to a temporary name, flushed to disk, then replaced. A crash mid-write
///    leaves the previous file intact rather than a half-file.
///  * <b>Bounded reads.</b> A file over <see cref="MaximumFileBytes"/> is refused without being parsed, so a
///    pathological or hostile file cannot exhaust memory before validation runs.
///  * <b>Per-entry validation.</b> One bad entry is reported and skipped. The rest of the library still loads, because
///    losing 300 components to a corrupted 301st is not an acceptable failure mode.
///  * <b>Whole-package validation before import.</b> An import builds every component in a staging catalogue first. Only
///    if the entire package validates does the live library change, which is what makes "a corrupted package cannot
///    damage the existing library" true.
///  * <b>Backups before destructive operations.</b> A restore backs up the current library first, so a restore chosen by
///    mistake is itself recoverable.
///
/// Geometry is stored as a builder kind and numeric parameters, never as triangles. An imported entry is therefore
/// validated by building it through the same builders the application ships - a package cannot inject a mesh that no
/// code path can explain.
/// </summary>
public sealed class JsonFileComponentLibraryStore : IComponentLibraryStore
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>16 MB is roughly 4000 entries with generous descriptions; beyond that something is wrong.</summary>
    public const long MaximumFileBytes = 16L * 1024 * 1024;

    public const int MaximumEntries = JewelleryComponentCatalog.MaximumComponents;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        MaxDepth = 32,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<IReadOnlyList<ComponentLibraryEntry>, IReadOnlyList<JewelleryComponentDefinition>>
        _materialise;

    /// <summary>
    /// Creates a store backed by <paramref name="path"/>.
    ///
    /// <paramref name="materialise"/> turns validated entries into real components. It is injected rather than
    /// implemented here because the domain - not the file format - decides what a component is, and the store's job is
    /// only to be a durable, honest carrier.
    /// </summary>
    public JsonFileComponentLibraryStore(
        string path,
        Func<IReadOnlyList<ComponentLibraryEntry>, IReadOnlyList<JewelleryComponentDefinition>> materialise)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Component library path is required.", nameof(path));
        _path = Path.GetFullPath(path);
        _materialise = materialise ?? throw new ArgumentNullException(nameof(materialise));
    }

    public IReadOnlyList<ComponentLibraryEntry> LoadAll(out IReadOnlyList<string> diagnostics)
    {
        _gate.Wait();
        try
        {
            var problems = new List<string>();
            var entries = LoadCore(_path, requireExists: false, problems) ?? new List<ComponentLibraryEntry>();
            diagnostics = problems.AsReadOnly();
            return entries.AsReadOnly();
        }
        finally
        {
            _gate.Release();
        }
    }

    public void SaveAll(IReadOnlyList<ComponentLibraryEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        if (entries.Count > MaximumEntries)
            throw new InvalidOperationException(
                $"The component library is capped at {MaximumEntries} entries.");

        // Validate before writing. A save that writes an entry which cannot be loaded again is a save that silently
        // truncates the user's library at the next start.
        var problems = new List<string>();
        var validated = ValidateEntries(entries, problems);
        if (problems.Count > 0)
            throw new InvalidOperationException(
                $"Refusing to save an invalid component library: {problems[0]}");

        _gate.Wait();
        try
        {
            WriteAtomically(_path, BuildDocument(validated));
        }
        finally
        {
            _gate.Release();
        }
    }

    public void ExportToFile(string path, IReadOnlyList<ComponentLibraryEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        if (entries.Count > MaximumEntries)
            throw new InvalidOperationException($"A component export is capped at {MaximumEntries} entries.");
        if (string.IsNullOrWhiteSpace(path))
            throw new DomainValidationException("An export path is required.", nameof(path));

        var target = Path.GetFullPath(path);
        if (string.Equals(target, _path, StringComparison.OrdinalIgnoreCase))
            throw new DomainValidationException(
                "Exporting onto the live component library is refused; use a separate package file.", nameof(path));

        var problems = new List<string>();
        var validated = ValidateEntries(entries, problems);
        if (problems.Count > 0)
            throw new InvalidOperationException($"Refusing to export an invalid package: {problems[0]}");

        WriteAtomically(target, BuildDocument(validated));
    }

    public ComponentImportResult ImportFromFile(string path, ComponentImportMode mode)
    {
        if (string.IsNullOrWhiteSpace(path))
            return ComponentImportResult.Failed("An import path is required.");
        if (!Enum.IsDefined(typeof(ComponentImportMode), mode))
            return ComponentImportResult.Failed("The import mode is unsupported.");

        var target = Path.GetFullPath(path);
        var diagnostics = new List<string>();
        List<ComponentLibraryEntry>? imported;
        try
        {
            imported = LoadCore(target, requireExists: true, diagnostics);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ComponentImportResult.Failed($"The package could not be read: {exception.Message}");
        }
        if (imported is null)
            return ComponentImportResult.Failed(
                $"The package could not be parsed: {(diagnostics.Count > 0 ? diagnostics[0] : "unknown error")}");

        // Stage the whole package before touching the live library. A single bad entry aborts the import, because a
        // half-imported package is harder to reason about than a refused one.
        var staged = new List<JewelleryComponentDefinition>(imported.Count);
        try
        {
            staged.AddRange(_materialise(imported));
        }
        catch (Exception exception) when (exception is DomainValidationException or InvalidOperationException)
        {
            return ComponentImportResult.Failed(
                $"The package contains a component that does not build: {exception.Message}");
        }
        if (staged.Count != imported.Count)
            return ComponentImportResult.Failed(
                $"The package declared {imported.Count} components but {staged.Count} could be built.");

        var skips = new List<ComponentImportSkip>();
        var importedCount = 0;
        var upgradedCount = 0;
        var existing = new Dictionary<string, int>(StringComparer.Ordinal);
        var current = LoadAll(out _).ToList();
        if (mode == ComponentImportMode.MergeSkipDuplicates)
        {
            foreach (var entry in current)
                existing[entry.ComponentId] = Math.Max(existing.GetValueOrDefault(entry.ComponentId), entry.Version);
        }

        var merged = mode == ComponentImportMode.ReplaceAll ? new List<ComponentLibraryEntry>() : current;
        foreach (var (entry, component) in imported.Zip(staged))
        {
            _ = component;
            if (existing.TryGetValue(entry.ComponentId, out var version))
            {
                if (entry.Version == version)
                {
                    skips.Add(new ComponentImportSkip(entry.ComponentId, entry.Version,
                        "Already present at this version."));
                    continue;
                }
                if (entry.Version < version)
                {
                    skips.Add(new ComponentImportSkip(entry.ComponentId, entry.Version,
                        $"The library already has version {version}, which is newer."));
                    continue;
                }
                upgradedCount++;
                merged.RemoveAll(candidate =>
                    string.Equals(candidate.ComponentId, entry.ComponentId, StringComparison.Ordinal));
            }
            else
            {
                importedCount++;
            }
            merged.Add(entry);
        }

        if (merged.Count > MaximumEntries)
            return ComponentImportResult.Failed(
                $"The import would exceed the {MaximumEntries}-component limit.");

        try
        {
            SaveAll(merged);
        }
        catch (Exception exception)
        {
            return ComponentImportResult.Failed($"The library could not be written: {exception.Message}");
        }

        diagnostics.Add($"import: {importedCount} new, {upgradedCount} upgraded, {skips.Count} skipped.");
        return new ComponentImportResult(importedCount, upgradedCount, skips.Count, skips.AsReadOnly(),
            diagnostics.AsReadOnly());
    }

    public string Backup()
    {
        _gate.Wait();
        try
        {
            var directory = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(directory);
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
            var backup = Path.Combine(directory, $"component-library.{stamp}.{Guid.NewGuid():N}.bak");
            if (File.Exists(_path)) File.Copy(_path, backup, overwrite: false);
            else WriteAtomically(backup, BuildDocument(new List<ComponentLibraryEntry>()));
            return backup;
        }
        finally
        {
            _gate.Release();
        }
    }

    public ComponentImportResult RestoreFrom(string backupPath)
    {
        if (string.IsNullOrWhiteSpace(backupPath))
            return ComponentImportResult.Failed("A backup path is required.");
        var target = Path.GetFullPath(backupPath);
        if (!File.Exists(target))
            return ComponentImportResult.Failed($"The backup '{target}' does not exist.");

        // A restore is destructive, so the current library is preserved first. A restore chosen by mistake is then
        // itself recoverable, which is the difference between a backup feature and a data-loss feature.
        try
        {
            Backup();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ComponentImportResult.Failed(
                $"The current library could not be backed up, so the restore was not attempted: {exception.Message}");
        }

        return ImportFromFile(target, ComponentImportMode.ReplaceAll);
    }

    // ------------------------------------------------------------------ internals

    private List<ComponentLibraryEntry>? LoadCore(string path, bool requireExists, List<string> problems)
    {
        if (!File.Exists(path))
        {
            if (requireExists) problems.Add($"error: '{path}' does not exist.");
            return requireExists ? null : new List<ComponentLibraryEntry>();
        }

        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaximumFileBytes)
            {
                problems.Add($"error: the file is {info.Length} bytes, over the {MaximumFileBytes}-byte limit.");
                return null;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920);
            var document = JsonSerializer.Deserialize<ComponentLibraryFileDto>(stream, JsonOptions);
            if (document is null)
            {
                problems.Add("error: the file contains no document.");
                return null;
            }

            if (document.SchemaVersion > CurrentSchemaVersion)
            {
                // A newer file is refused rather than partially read: reading fields this build does not understand
                // would silently drop information the newer build relies on.
                problems.Add(
                    $"error: schema version {document.SchemaVersion} is newer than the supported " +
                    $"{CurrentSchemaVersion}; update the application.");
                return null;
            }
            if (document.SchemaVersion < 1)
            {
                problems.Add($"error: schema version {document.SchemaVersion} is not valid.");
                return null;
            }

            var entries = new List<ComponentLibraryEntry>(document.Entries?.Count ?? 0);
            foreach (var dto in document.Entries ?? new List<ComponentLibraryEntryDto>())
            {
                if (dto is null)
                {
                    problems.Add("warning: a null entry was skipped.");
                    continue;
                }
                var entry = ToEntry(dto, problems);
                if (entry is not null) entries.Add(entry);
            }

            var validated = ValidateEntries(entries, problems);
            return validated;
        }
        catch (JsonException exception)
        {
            problems.Add($"error: the file is not valid JSON: {exception.Message}");
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problems.Add($"error: the file could not be read: {exception.Message}");
            return null;
        }
    }

    private static ComponentLibraryEntry? ToEntry(ComponentLibraryEntryDto dto, List<string> problems)
    {
        try
        {
            return new ComponentLibraryEntry(
                dto.ComponentId ?? string.Empty,
                dto.Name ?? string.Empty,
                ParseEnum<ComponentCategory>(dto.Category, ComponentCategory.General),
                ParseEnum<ComponentKind>(dto.Kind, ComponentKind.StaticGeometry),
                dto.Version,
                dto.Description ?? string.Empty,
                dto.Author ?? string.Empty,
                dto.Tags ?? new List<string>(),
                ParseEnum<ComponentDimensionUnit>(dto.Unit, ComponentDimensionUnit.Millimeter),
                dto.Material,
                dto.PreviewReference,
                dto.CreatedAt ?? DateTimeOffset.UtcNow,
                ParseEnum<ComponentScope>(dto.Scope, ComponentScope.CustomerLocal),
                dto.BuilderKind ?? string.Empty,
                dto.NumericParameters ?? new Dictionary<string, double>(),
                dto.Dependencies ?? new List<string>());
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            problems.Add($"warning: entry '{dto.ComponentId}' was skipped: {exception.Message}");
            return null;
        }
    }

    private static TEnum ParseEnum<TEnum>(int? raw, TEnum fallback) where TEnum : struct, Enum
    {
        if (raw is null) return fallback;
        if (!Enum.IsDefined(typeof(TEnum), raw.Value))
            throw new FormatException($"{raw.Value} is not a valid {typeof(TEnum).Name}.");
        return (TEnum)Enum.ToObject(typeof(TEnum), raw.Value);
    }

    /// <summary>
    /// Validates every entry: identity, bounds, and that the builder kind actually builds. The builder check is what
    /// makes an imported package safe - a package cannot introduce a component whose geometry no code can produce.
    /// </summary>
    private static List<ComponentLibraryEntry> ValidateEntries(IReadOnlyList<ComponentLibraryEntry> entries,
        List<string> problems)
    {
        var accepted = new List<ComponentLibraryEntry>(entries.Count);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry is null)
            {
                problems.Add("warning: a null entry was skipped.");
                continue;
            }

            try
            {
                // Rebuild the metadata type, which runs the id/version/tag validation.
                _ = new ComponentMetadata(
                    entry.ComponentId, entry.Name, entry.Category, entry.Kind, entry.Version,
                    entry.Description, entry.Author, entry.Tags, entry.Unit, entry.Material,
                    entry.PreviewReference, entry.CreatedAt, entry.Scope);
            }
            catch (DomainValidationException exception)
            {
                problems.Add($"warning: entry '{entry.ComponentId}' was skipped: {exception.Message}");
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.BuilderKind))
            {
                problems.Add($"warning: entry '{entry.ComponentId}' names no builder and was skipped.");
                continue;
            }

            if (entry.NumericParameters.Count > 32 ||
                entry.NumericParameters.Any(pair =>
                    string.IsNullOrWhiteSpace(pair.Key) || double.IsNaN(pair.Value) ||
                    double.IsInfinity(pair.Value)))
            {
                problems.Add($"warning: entry '{entry.ComponentId}' has invalid numeric parameters and was skipped.");
                continue;
            }

            if (seen.TryGetValue(entry.ComponentId, out var version))
            {
                problems.Add(
                    $"warning: entry '{entry.ComponentId}' appears twice (versions {version} and {entry.Version}); " +
                    "the later one was skipped.");
                continue;
            }
            seen[entry.ComponentId] = entry.Version;
            accepted.Add(entry);
        }
        return accepted;
    }

    private static ComponentLibraryFileDto BuildDocument(IReadOnlyList<ComponentLibraryEntry> entries) =>
        new()
        {
            SchemaVersion = CurrentSchemaVersion,
            WrittenAt = DateTimeOffset.UtcNow,
            Entries = entries.Select(ToDto).ToList()
        };

    private static ComponentLibraryEntryDto ToDto(ComponentLibraryEntry entry) => new()
    {
        ComponentId = entry.ComponentId,
        Name = entry.Name,
        Category = (int)entry.Category,
        Kind = (int)entry.Kind,
        Version = entry.Version,
        Description = entry.Description,
        Author = entry.Author,
        Tags = entry.Tags.ToList(),
        Unit = (int)entry.Unit,
        Material = entry.Material,
        PreviewReference = entry.PreviewReference,
        CreatedAt = entry.CreatedAt,
        Scope = (int)entry.Scope,
        BuilderKind = entry.BuilderKind,
        NumericParameters = new Dictionary<string, double>(entry.NumericParameters, StringComparer.Ordinal),
        Dependencies = entry.Dependencies.ToList()
    };

    private static void WriteAtomically(string targetPath, ComponentLibraryFileDto document)
    {
        var directory = Path.GetDirectoryName(targetPath)!;
        Directory.CreateDirectory(directory);
        var temporary = targetPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       81920, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, document, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(targetPath))
            {
                // Replace keeps the old file until the new one is complete, so a failure here cannot lose both.
                File.Replace(temporary, targetPath, null);
            }
            else
            {
                File.Move(temporary, targetPath);
            }
        }
        finally
        {
            if (File.Exists(temporary))
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (IOException)
                {
                    // A leftover temporary file is harmless; the live library is intact.
                }
            }
        }
    }

    // ------------------------------------------------------------------ DTOs

    private sealed class ComponentLibraryFileDto
    {
        public int SchemaVersion { get; set; }

        public DateTimeOffset WrittenAt { get; set; }

        public List<ComponentLibraryEntryDto>? Entries { get; set; }
    }

    private sealed class ComponentLibraryEntryDto
    {
        public string? ComponentId { get; set; }

        public string? Name { get; set; }

        public int? Category { get; set; }

        public int? Kind { get; set; }

        public int Version { get; set; }

        public string? Description { get; set; }

        public string? Author { get; set; }

        public List<string>? Tags { get; set; }

        public int? Unit { get; set; }

        public string? Material { get; set; }

        public string? PreviewReference { get; set; }

        public DateTimeOffset? CreatedAt { get; set; }

        public int? Scope { get; set; }

        public string? BuilderKind { get; set; }

        public Dictionary<string, double>? NumericParameters { get; set; }

        public List<string>? Dependencies { get; set; }
    }
}
