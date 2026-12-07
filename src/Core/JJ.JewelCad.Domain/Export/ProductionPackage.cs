namespace JJ.JewelCad.Domain.Export;

/// <summary>What a production package can contain. Each one is a choice the user makes.</summary>
public enum PackageContent
{
    /// <summary>The editable model, in the best available editable format.</summary>
    EditableModel = 0,

    /// <summary>A mesh for printing or casting.</summary>
    PrintMesh = 1,

    /// <summary>A 2D technical drawing.</summary>
    TechnicalDrawing = 2,

    /// <summary>A manufacturing validation report.</summary>
    ValidationReport = 3,

    /// <summary>A description of the material and stones, for the workshop and for the customer.</summary>
    MaterialDescription = 4,

    /// <summary>Free-text notes the user wrote for the workshop.</summary>
    ManufacturingNotes = 5,

    /// <summary>A build plate layout description, when the design was placed for printing.</summary>
    BuildLayout = 6
}

/// <summary>One file in a package, as it exists on disk.</summary>
public sealed record PackageFile
{
    public string RelativePath { get; }
    public string FormatId { get; }
    public long ByteCount { get; }
    public PackageContent Content { get; }

    private PackageFile(string relativePath, string formatId, long byteCount, PackageContent content)
    {
        RelativePath = relativePath;
        FormatId = formatId;
        ByteCount = byteCount;
        Content = content;
    }

    public static PackageFile Record(string relativePath, string formatId, long byteCount, PackageContent content)
    {
        if ((relativePath is null || string.IsNullOrWhiteSpace(relativePath)))
            throw new DomainValidationException("A package file needs a path inside the package.", nameof(relativePath));

        if ((formatId is null || string.IsNullOrWhiteSpace(formatId)))
            throw new DomainValidationException("A package file needs a format id.", nameof(formatId));

        if (byteCount <= 0)
            throw new DomainValidationException(
                $"'{relativePath}' was recorded in a package but is {byteCount} bytes. An empty file is a failed write and is never packaged.",
                nameof(byteCount));

        var cleaned = relativePath.Trim().Replace('\\', '/');

        // A package is assembled in one folder. A path that climbs out of it would write outside the user's chosen output.
        if (cleaned.StartsWith("/", StringComparison.Ordinal) || cleaned.Contains("..") || cleaned.Contains(':'))
            throw new DomainValidationException(
                $"'{relativePath}' is not a path inside the package. Package contents stay in the folder the user chose.",
                nameof(relativePath));

        return new PackageFile(cleaned, formatId.Trim(), byteCount, content);
    }

    public string HumanSize => ByteCount switch
    {
        < 1024 => $"{ByteCount} bytes",
        < 1024 * 1024 => $"{ByteCount / 1024d:0.0} KB",
        _ => $"{ByteCount / (1024d * 1024d):0.0} MB"
    };
}

/// <summary>
/// A production package: a folder of exports and reports, plus a manifest describing exactly what is in it.
///
/// <para><b>Why the manifest is the package, not a side file.</b> A folder of files sent to a casting service is impossible to audit six months later
/// without knowing which format came from which design, what the units were, what the profile assumed and which checks ran. The manifest is what
/// makes the package a record instead of a zip.</para>
///
/// <para><b>What a package must never contain.</b> The brief forbids confidential or privileged application data. That means no tokens, no connection
/// strings, no user identifiers, no absolute paths from the machine that made it, and no debug output. <see cref="ForbiddenContent"/> is the list this
/// build refuses to package, and <see cref="PackageManifest"/> is written from this type's fields only — never from a document dump.</para>
/// </summary>
public sealed record ProductionPackage
{
    /// <summary>Names and extensions a package must never carry, checked before assembly.</summary>
    public static readonly IReadOnlyList<string> ForbiddenContent = Array.AsReadOnly(new[]
    {
        ".env", ".key", ".pem", ".pfx", ".p12", ".snk", ".user", ".suo", ".log", ".tmp",
        "appsettings.json", "appsettings.development.json", "launchsettings.json"
    });

    public const int MaximumFileCount = 200;

    public string Name { get; }
    public IReadOnlyList<PackageFile> Files { get; }
    public string ManifestJson { get; }
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Whether the package was assembled into an archive. False when the files were written to a folder only.</summary>
    public bool Archived { get; }

    /// <summary>The archive path, when one was written and confirmed on disk.</summary>
    public string? ArchivePath { get; }

    /// <summary>Problems found while verifying contents. A non-empty list means the package is incomplete.</summary>
    public IReadOnlyList<string> IntegrityProblems { get; }

    public ProductionPackage(
        string name,
        IEnumerable<PackageFile>? files = null,
        string? manifestJson = null,
        bool archived = false,
        string? archivePath = null,
        IEnumerable<string>? integrityProblems = null)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException("A production package needs a name.", nameof(name));

        var cleanFiles = (files ?? Array.Empty<PackageFile>()).ToArray();

        if (cleanFiles.Length == 0)
            throw new DomainValidationException(
                "A package with no files is not a package. Choose at least one item to include.",
                nameof(files));

        if (cleanFiles.Length > MaximumFileCount)
            throw new DomainValidationException(
                $"A package holds at most {MaximumFileCount} files.", nameof(files));

        var duplicate = cleanFiles.GroupBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
            throw new DomainValidationException(
                $"Two package items would be written to '{duplicate.Key}'. Rename one before packaging.",
                nameof(files));

        Name = name.Trim();
        Files = Array.AsReadOnly(cleanFiles);
        ManifestJson = (manifestJson is null || string.IsNullOrWhiteSpace(manifestJson)) ? "{}" : manifestJson;
        CreatedAt = DateTimeOffset.UtcNow;
        Archived = archived;
        ArchivePath = (archivePath is null || string.IsNullOrWhiteSpace(archivePath)) ? null : archivePath.Trim();
        IntegrityProblems = Array.AsReadOnly((integrityProblems ?? Array.Empty<string>()).ToArray());
    }

    public long TotalBytes => Files.Sum(file => file.ByteCount);

    /// <summary>Whether the package is complete: files present, no integrity problem, and an archive where one was claimed.</summary>
    public bool IsComplete =>
        Files.Count > 0 &&
        IntegrityProblems.Count == 0 &&
        (!Archived || ArchivePath is not null);

    /// <summary>Whether a file name may be packaged at all.</summary>
    public static bool IsAllowedFileName(string fileName)
    {
        if ((fileName is null || string.IsNullOrWhiteSpace(fileName))) return false;

        var lowered = fileName.ToLowerInvariant();

        if (lowered.EndsWith(".log", StringComparison.Ordinal) || lowered.EndsWith(".tmp", StringComparison.Ordinal)) return false;

        return !ForbiddenContent.Any(forbidden =>
            lowered.Equals(forbidden, StringComparison.Ordinal) ||
            lowered.EndsWith(forbidden, StringComparison.Ordinal));
    }

    public string Summary
    {
        get
        {
            var archived = Archived
                ? (ArchivePath is null ? ", archive claimed but not confirmed" : ", archived")
                : ", folder only";

            var problems = IntegrityProblems.Count > 0
                ? $" {IntegrityProblems.Count} integrity problem(s): the package is incomplete."
                : " Contents verified.";

            return $"{Files.Count} file(s), {TotalBytes / 1024d:0.0} KB total{archived}.{problems}";
        }
    }
}

/// <summary>Builds the manifest text from typed data, so nothing unstructured can leak into a package.</summary>
public static class PackageManifest
{
    /// <summary>
    /// Writes a manifest.
    ///
    /// <para><b>Why this is hand-built JSON rather than a serializer.</b> A serializer over a document graph would carry whatever the graph happens
    /// to hold, including anything a future field adds. Building the text from an explicit field list means a new secret on a model cannot appear in
    /// a package by accident — it has to be added here, deliberately, in a diff someone reviews.</para>
    /// </summary>
    public static string Build(
        ProductionPackage package,
        string designName,
        string units,
        ManufacturingValidationReport? validation,
        IReadOnlyDictionary<string, string>? materialDescriptions = null,
        string? notes = null)
    {
        if (package is null) throw new DomainValidationException("A manifest needs a package.", nameof(package));

        var lines = new List<string>
        {
            "{",
            $"  \"package\": {Quote(package.Name)},",
            $"  \"created\": {Quote(package.CreatedAt.ToString("O"))},",
            $"  \"design\": {Quote(designName)},",
            $"  \"units\": {Quote((units is null || string.IsNullOrWhiteSpace(units)) ? "millimetres" : units)},",
            $"  \"archived\": {(package.Archived ? "true" : "false")},",
            "  \"files\": ["
        };

        for (var i = 0; i < package.Files.Count; i++)
        {
            var file = package.Files[i];
            var comma = i == package.Files.Count - 1 ? string.Empty : ",";

            lines.Add($"    {{ \"path\": {Quote(file.RelativePath)}, \"format\": {Quote(file.FormatId)}, " +
                      $"\"bytes\": {file.ByteCount}, \"content\": {Quote(file.Content.ToString())} }}{comma}");
        }

        lines.Add("  ],");

        lines.Add($"  \"refusal\": {Quote(ManufacturingValidationReport.GuaranteeRefusal)},");

        if (validation is not null)
        {
            lines.Add($"  \"validation\": {{ \"profile\": {Quote(validation.ProfileName)}, \"version\": {validation.ProfileVersion}, " +
                      $"\"provenance\": {Quote(validation.ProfileProvenance.ToString())}, \"passed\": {validation.Passed.Count}, " +
                      $"\"failed\": {validation.Failed.Count}, \"notChecked\": {validation.NotChecked.Count} }},");
        }
        else
        {
            lines.Add("  \"validation\": null,");
        }

        if (materialDescriptions is { Count: > 0 })
        {
            lines.Add("  \"materials\": [");

            var entries = materialDescriptions.ToArray();
            for (var i = 0; i < entries.Length; i++)
            {
                var comma = i == entries.Length - 1 ? string.Empty : ",";
                lines.Add($"    {{ \"component\": {Quote(entries[i].Key)}, \"description\": {Quote(entries[i].Value)} }}{comma}");
            }

            lines.Add("  ],");
        }

        lines.Add($"  \"notes\": {Quote(notes ?? string.Empty)}");
        lines.Add("}");

        return string.Join("\n", lines);
    }

    /// <summary>
    /// A JSON string, escaped.
    ///
    /// Hand-written because the manifest must not depend on a serializer being configured correctly, and because a quote in a design name must not
    /// be able to break the file a manufacturer reads.
    /// </summary>
    private static string Quote(string? value)
    {
        if (value is null) return "null";

        var escaped = value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t");

        return "\"" + escaped + "\"";
    }
}
