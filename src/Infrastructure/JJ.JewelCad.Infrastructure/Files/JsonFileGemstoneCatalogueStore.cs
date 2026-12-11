using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>
/// Local JSON file store for the gemstone catalogue. The file is bounded, written atomically
/// (temporary file + replace), and every entry is validated on load: corrupted entries are reported
/// as diagnostics and skipped instead of failing the whole catalogue. Unknown JSON fields are ignored
/// (forward compatibility); semantic values are always validated. Exports never contain user secrets.
/// </summary>
public sealed class JsonFileGemstoneCatalogueStore : IGemstoneCatalogueStore
{
    public const int CurrentSchemaVersion = 1;
    private const long MaximumFileBytes = 8L * 1024 * 1024;
    private const int MaximumEntries = GemstoneCatalogue.MaximumEntries;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        MaxDepth = 24
    };

    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonFileGemstoneCatalogueStore(string path) =>
        _path = string.IsNullOrWhiteSpace(path)
            ? throw new ArgumentException("Gemstone catalogue path is required.", nameof(path))
            : Path.GetFullPath(path);

    public IReadOnlyList<GemstoneCatalogueEntry> LoadAll(out IReadOnlyList<string> loadDiagnostics)
    {
        _gate.Wait();
        try
        {
            var diagnostics = new List<string>();
            var entries = LoadCore(_path, isLiveCatalogue: true, diagnostics) ?? new List<GemstoneCatalogueEntry>();
            loadDiagnostics = diagnostics;
            return entries;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void SaveAll(IReadOnlyList<GemstoneCatalogueEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        if (entries.Count > MaximumEntries)
            throw new InvalidOperationException($"The gemstone catalogue is capped at {MaximumEntries} entries.");

        _gate.Wait();
        try
        {
            var document = BuildDocument(entries);
            WriteAtomically(_path, document);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void ExportToFile(string path, IReadOnlyList<GemstoneCatalogueEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        if (entries.Count > MaximumEntries)
            throw new InvalidOperationException($"The gemstone catalogue export is capped at {MaximumEntries} entries.");
        if (string.IsNullOrWhiteSpace(path))
            throw new DomainValidationException("An export path is required.", nameof(path));
        var target = Path.GetFullPath(path);
        if (string.Equals(target, _path, StringComparison.OrdinalIgnoreCase))
            throw new DomainValidationException("Exporting onto the live catalogue file is refused.", nameof(path));

        var document = BuildDocument(entries);
        WriteAtomically(target, document);
    }

    public GemstoneCatalogueImportResult ImportFromFile(string path, GemstoneCatalogueImportMode mode)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new DomainValidationException("An import path is required.", nameof(path));
        if (!Enum.IsDefined(typeof(GemstoneCatalogueImportMode), mode)) throw new DomainValidationException("Unsupported catalogue import mode.");
        var target = Path.GetFullPath(path);
        if (string.Equals(target, _path, StringComparison.OrdinalIgnoreCase)) throw new DomainValidationException("Cannot import the live catalogue onto itself.");

        var diagnostics = new List<string>();
        var imported = LoadCore(target, isLiveCatalogue: false, diagnostics);
        if (imported is null)
            return new GemstoneCatalogueImportResult(0, 0, diagnostics);

        _gate.Wait();
        try
        {
            var existing = mode == GemstoneCatalogueImportMode.ReplaceAll || !File.Exists(_path)
                ? new List<GemstoneCatalogueEntry>() : LoadCore(_path, isLiveCatalogue: false, diagnostics);
            if (existing is null)
            {
                diagnostics.Add("gemstone-catalogue.merge_refused: Existing catalogue could not be read; original file preserved.");
                return new GemstoneCatalogueImportResult(0, 0, diagnostics);
            }
            var merged = existing.ToList();

            var importedCount = 0;
            var skipped = 0;
            var seenIds = new HashSet<string>(merged.Select(entry => entry.Id), StringComparer.OrdinalIgnoreCase);
            var fingerprints = new HashSet<string>(merged.Select(Fingerprint), StringComparer.Ordinal);
            foreach (var entry in imported)
            {
                if (merged.Count >= MaximumEntries)
                {
                    skipped++;
                    diagnostics.Add($"gemstone-catalogue.import_capped: The catalogue is full ({MaximumEntries} entries); the rest were skipped.");
                    break;
                }
                if (mode == GemstoneCatalogueImportMode.MergeSkipDuplicates)
                {
                    if (!seenIds.Add(entry.Id))
                    {
                        skipped++;
                        diagnostics.Add($"gemstone-catalogue.import_duplicate_id: Entry '{entry.Definition.Name}' was skipped — its identifier already exists.");
                        continue;
                    }
                    if (!fingerprints.Add(Fingerprint(entry)))
                    {
                        skipped++;
                        diagnostics.Add($"gemstone-catalogue.import_duplicate_entry: Entry '{entry.Definition.Name}' was skipped — a near-identical entry already exists.");
                        continue;
                    }
                }
                else
                {
                    seenIds.Add(entry.Id);
                    fingerprints.Add(Fingerprint(entry));
                }
                // Imported attestations are untrusted. Only a new local review can re-attest a reference.
                merged.Add(entry with { IsVerifiedReferenceData = false });
                importedCount++;
            }

            var document = BuildDocument(merged);
            WriteAtomically(_path, document);
            if (importedCount > 0)
                diagnostics.Add($"gemstone-catalogue.import_complete: {importedCount} entr{(importedCount == 1 ? "y" : "ies")} imported, {skipped} skipped.");
            return new GemstoneCatalogueImportResult(importedCount, skipped, diagnostics);
        }
        finally
        {
            _gate.Release();
        }
    }

    // ---------- core load (shared by the live catalogue, exports, and imports) ----------

    /// <summary>
    /// Parses a catalogue file. For the live catalogue a damaged file is preserved aside and an empty
    /// list is returned so the app stays usable; for imports a null return means "nothing usable".
    /// </summary>

    private List<GemstoneCatalogueEntry>? LoadCore(string filePath, bool isLiveCatalogue, List<string> diagnostics)
    {
        if (!File.Exists(filePath)) return isLiveCatalogue ? new List<GemstoneCatalogueEntry>() : null;

        var info = new FileInfo(filePath);
        if (info.Length > MaximumFileBytes)
        {
            diagnostics.Add("gemstone-catalogue.library_too_large: The catalogue file exceeds the 8 MB safety limit and was not loaded.");
            return isLiveCatalogue ? new List<GemstoneCatalogueEntry>() : null;
        }
        if (info.Length < 1)
        {
            diagnostics.Add("gemstone-catalogue.empty_file: The catalogue file is empty and was ignored.");
            return isLiveCatalogue ? new List<GemstoneCatalogueEntry>() : null;
        }

        GemstoneCatalogueFileDto? document;
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
            document = JsonSerializer.Deserialize<GemstoneCatalogueFileDto>(stream, JsonOptions);
        }
        catch (JsonException)
        {
            if (isLiveCatalogue) PreserveCorruptFile(filePath);
            diagnostics.Add("gemstone-catalogue.corrupt_file: The catalogue file was not valid JSON; original payload omitted.");
            return isLiveCatalogue ? new List<GemstoneCatalogueEntry>() : null;
        }

        if (document is null)
        {
            diagnostics.Add("gemstone-catalogue.empty_document: The catalogue file did not contain a document.");
            return isLiveCatalogue ? new List<GemstoneCatalogueEntry>() : null;
        }
        if (document.SchemaVersion > CurrentSchemaVersion)
        {
            diagnostics.Add("gemstone-catalogue.newer_version: The catalogue was written by a newer application version and was not loaded.");
            return isLiveCatalogue ? new List<GemstoneCatalogueEntry>() : null;
        }
        if (document.SchemaVersion != CurrentSchemaVersion)
        {
            diagnostics.Add("gemstone-catalogue.unsupported_version: The catalogue schema version is unsupported.");
            return isLiveCatalogue ? new List<GemstoneCatalogueEntry>() : null;
        }

        var loaded = new List<GemstoneCatalogueEntry>(Math.Min(document.Entries?.Length ?? 0, MaximumEntries));
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = document.Entries ?? Array.Empty<GemstoneEntryDto>();
        for (var index = 0; index < Math.Min(entries.Length, MaximumEntries); index++)
        {
            var entry = entries[index];
            try
            {
                var parsed = ParseEntry(entry);
                if (!seenIds.Add(parsed.Id))
                    throw new DomainValidationException("A catalogue entry identifier appears twice.", nameof(entry));
                loaded.Add(parsed);
            }
            catch (Exception exception) when (exception is DomainValidationException or ArgumentException or InvalidOperationException or JsonException)
            {
                diagnostics.Add($"gemstone-catalogue.entry_skipped: Entry {index + 1} was skipped ({exception.Message}).");
            }
        }
        if (entries.Length > MaximumEntries)
            diagnostics.Add($"gemstone-catalogue.library_capped: Only the first {MaximumEntries} entries were loaded.");

        return loaded;
    }

    private void PreserveCorruptFile(string filePath)
    {
        try
        {
            var backup = filePath + ".corrupt-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
            File.Move(filePath, backup, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            /* The catalogue still loads empty; availability beats tidiness. */
        }
    }

    private static GemstoneCatalogueFileDto BuildDocument(IReadOnlyList<GemstoneCatalogueEntry> entries) =>
        new()
        {
            SchemaVersion = CurrentSchemaVersion,
            ExportedUtc = DateTimeOffset.UtcNow,
            Entries = entries.Select(ToDto).ToArray()
        };

    private static void WriteAtomically(string targetPath, GemstoneCatalogueFileDto document)
    {
        var directory = Path.GetDirectoryName(targetPath)!;
        Directory.CreateDirectory(directory);
        var temporary = targetPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, document, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            if (new FileInfo(temporary).Length > MaximumFileBytes)
            {
                File.Delete(temporary);
                throw new InvalidOperationException("The serialized catalogue exceeds the 8 MB safety limit.");
            }
            File.Move(temporary, targetPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { /* best effort */ }
        }
    }

    private static string Fingerprint(GemstoneCatalogueEntry entry)
    {
        var d = entry.Definition.Dimensions;
        var c = entry.Definition.CutParameters;
        var text = string.Join("|",
            entry.Definition.Category, entry.Definition.Shape, entry.Definition.Cut,
            d.LengthMillimeters.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            d.WidthMillimeters.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            d.HeightMillimeters.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            c.TablePercentage.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            c.CrownHeightPercentage.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            c.PavilionDepthPercentage.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
            entry.Definition.MaterialPresetId ?? string.Empty);
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        try
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty);
        }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
    }

    // ---------- domain <-> file DTO mapping (string-typed enums for cross-version stability) ----------

    private const int MaximumOutlinePoints = 256;

    private static GemstoneEntryDto ToDto(GemstoneCatalogueEntry entry)
    {
        if (entry is null) throw new DomainValidationException("Catalogue entry is missing.");
        entry.ValidateForCatalogue();
        var definition = entry.Definition;
        return new GemstoneEntryDto
        {
            Id = entry.Id,
            Version = entry.Version,
            Name = definition.Name,
            Category = definition.Category.ToString(),
            Shape = definition.Shape.ToString(),
            Cut = definition.Cut.ToString(),
            LengthMillimeters = definition.Dimensions.LengthMillimeters,
            WidthMillimeters = definition.Dimensions.WidthMillimeters,
            HeightMillimeters = definition.Dimensions.HeightMillimeters,
            TablePercentage = definition.CutParameters.TablePercentage,
            CrownHeightPercentage = definition.CutParameters.CrownHeightPercentage,
            CrownAngleDegrees = definition.CutParameters.CrownAngleDegrees,
            PavilionDepthPercentage = definition.CutParameters.PavilionDepthPercentage,
            PavilionAngleDegrees = definition.CutParameters.PavilionAngleDegrees,
            GirdleThicknessPercentage = definition.CutParameters.GirdleThicknessPercentage,
            CuletPercentage = definition.CutParameters.CuletPercentage,
            MainFacetCount = definition.CutParameters.Facets.MainFacetCount,
            StarFacetCount = definition.CutParameters.Facets.StarFacetCount,
            BezelFacetCount = definition.CutParameters.Facets.BezelFacetCount,
            UpperGirdleFacetCount = definition.CutParameters.Facets.UpperGirdleFacetCount,
            LowerGirdleFacetCount = definition.CutParameters.Facets.LowerGirdleFacetCount,
            CuletFacetCount = definition.CutParameters.Facets.CuletFacetCount,
            MaterialPresetId = definition.MaterialPresetId,
            DefinitionNotes = definition.Notes,
            OutlineX = definition.CustomOutline?.Select(point => point.X).ToArray(),
            OutlineY = definition.CustomOutline?.Select(point => point.Y).ToArray(),
            KnownCaratWeight = entry.KnownCaratWeight,
            Colour = entry.Colour,
            Transparency = entry.Transparency,
            RefractiveIndex = entry.RefractiveIndex,
            RefractiveIndexSource = entry.RefractiveIndexSource,
            DensityGramsPerCubicCentimeter = entry.DensityGramsPerCubicCentimeter,
            DensitySource = entry.DensitySource,
            IsVerifiedReferenceData = entry.IsVerifiedReferenceData,
            CatalogueNotes = entry.CatalogueNotes,
            CreatedUtc = entry.CreatedUtc,
            UpdatedUtc = entry.UpdatedUtc
        };
    }

    private static GemstoneCatalogueEntry ParseEntry(GemstoneEntryDto? dto)
    {
        if (dto is null)
            throw new DomainValidationException("A catalogue entry is missing.", nameof(dto));
        if (!Guid.TryParse(dto.Id, out _))
            throw new DomainValidationException("A catalogue entry identifier is not a GUID.", nameof(dto.Id));
        if (dto.Version < 1 || dto.Version > GemstoneCatalogueEntry.CurrentVersion)
            throw new DomainValidationException("A catalogue entry version is unsupported.", nameof(dto.Version));
        if (!Enum.TryParse<GemstoneCategory>(dto.Category, ignoreCase: false, out var category) || !Enum.IsDefined(typeof(GemstoneCategory), category))
            throw new DomainValidationException("A catalogue entry category is unsupported.", nameof(dto.Category));
        if (!Enum.TryParse<GemstoneShape>(dto.Shape, ignoreCase: false, out var shape) || !Enum.IsDefined(typeof(GemstoneShape), shape))
            throw new DomainValidationException("A catalogue entry shape is unsupported.", nameof(dto.Shape));
        if (!Enum.TryParse<GemstoneCut>(dto.Cut, ignoreCase: false, out var cut) || !Enum.IsDefined(typeof(GemstoneCut), cut))
            throw new DomainValidationException("A catalogue entry cut is unsupported.", nameof(dto.Cut));

        var dimensions = GemstoneDimensions.FromMillimeters(dto.LengthMillimeters, dto.WidthMillimeters, dto.HeightMillimeters);
        var facets = new FacetArrangement(dto.MainFacetCount, dto.StarFacetCount, dto.BezelFacetCount,
            dto.UpperGirdleFacetCount, dto.LowerGirdleFacetCount, dto.CuletFacetCount);
        var cutParameters = new GemstoneCutParameters(
            dto.TablePercentage, dto.CrownHeightPercentage, dto.CrownAngleDegrees,
            dto.PavilionDepthPercentage, dto.PavilionAngleDegrees,
            dto.GirdleThicknessPercentage, dto.CuletPercentage, facets);

        IReadOnlyList<OutlinePoint>? outline = null;
        if (shape == GemstoneShape.Custom)
        {
            if (dto.OutlineX is null || dto.OutlineY is null || dto.OutlineX.Length != dto.OutlineY.Length ||
                dto.OutlineX.Length is < 3 or > MaximumOutlinePoints)
                throw new DomainValidationException("A custom-shape catalogue entry requires 3 to 256 outline points.", nameof(dto.OutlineX));
            outline = dto.OutlineX.Zip(dto.OutlineY, (x, y) => new OutlinePoint(x, y)).ToArray();
            outline = GemstoneOutline.ValidateCustom(outline);
        }

        var definition = new GemstoneDefinition(
            Guid.NewGuid().ToString("N"), // ids are catalogue-level, not definition-level
            dto.Name ?? throw new DomainValidationException("A catalogue entry requires a name.", nameof(dto.Name)),
            category,
            shape,
            cut,
            dimensions,
            cutParameters,
            dto.MaterialPresetId,
            outline,
            dto.DefinitionNotes);

        var now = DateTimeOffset.UtcNow;
        var entry = new GemstoneCatalogueEntry(
            dto.Id!,
            dto.Version,
            definition,
            dto.KnownCaratWeight,
            dto.Colour,
            dto.Transparency,
            dto.RefractiveIndex,
            dto.RefractiveIndexSource,
            dto.DensityGramsPerCubicCentimeter,
            dto.DensitySource ?? throw new DomainValidationException("A catalogue entry requires a recorded density source.", nameof(dto.DensitySource)),
            dto.IsVerifiedReferenceData,
            dto.CatalogueNotes,
            dto.CreatedUtc == default ? now : dto.CreatedUtc,
            dto.UpdatedUtc == default ? now : dto.UpdatedUtc);

        var definitionValidation = definition.Validate();
        if (!definitionValidation.IsValid)
            throw new DomainValidationException(
                "A catalogue entry failed definition validation (" + (definitionValidation.Errors.FirstOrDefault()?.Code ?? "unknown") + ").", nameof(dto));
        entry.ValidateForCatalogue();
        return entry;
    }

    private sealed class GemstoneCatalogueFileDto
    {
        public int SchemaVersion { get; set; }
        public DateTimeOffset? ExportedUtc { get; set; }
        public GemstoneEntryDto[]? Entries { get; set; }
    }

    private sealed class GemstoneEntryDto
    {
        public string? Id { get; set; }
        public int Version { get; set; }
        public string? Name { get; set; }
        public string? Category { get; set; }
        public string? Shape { get; set; }
        public string? Cut { get; set; }
        public double LengthMillimeters { get; set; }
        public double WidthMillimeters { get; set; }
        public double HeightMillimeters { get; set; }
        public double TablePercentage { get; set; }
        public double CrownHeightPercentage { get; set; }
        public double CrownAngleDegrees { get; set; }
        public double PavilionDepthPercentage { get; set; }
        public double PavilionAngleDegrees { get; set; }
        public double GirdleThicknessPercentage { get; set; }
        public double CuletPercentage { get; set; }
        public int MainFacetCount { get; set; }
        public int StarFacetCount { get; set; }
        public int BezelFacetCount { get; set; }
        public int UpperGirdleFacetCount { get; set; }
        public int LowerGirdleFacetCount { get; set; }
        public int CuletFacetCount { get; set; }
        public string? MaterialPresetId { get; set; }
        public string? DefinitionNotes { get; set; }
        public double[]? OutlineX { get; set; }
        public double[]? OutlineY { get; set; }
        public double? KnownCaratWeight { get; set; }
        public string? Colour { get; set; }
        public string? Transparency { get; set; }
        public double? RefractiveIndex { get; set; }
        public string? RefractiveIndexSource { get; set; }
        public double DensityGramsPerCubicCentimeter { get; set; }
        public string? DensitySource { get; set; }
        public bool IsVerifiedReferenceData { get; set; }
        public string? CatalogueNotes { get; set; }
        public DateTimeOffset CreatedUtc { get; set; }
        public DateTimeOffset UpdatedUtc { get; set; }
    }
}
