namespace JJ.JewelCad.Domain.Export;

/// <summary>What an export is asked to write.</summary>
public enum ExportScope
{
    /// <summary>Everything in the document.</summary>
    WholeDocument = 0,

    /// <summary>Whatever is currently selected.</summary>
    Selection = 1,

    /// <summary>One named object, found by its identifier.</summary>
    SingleObject = 2,

    /// <summary>A set of objects treated as one assembly: a ring with its setting and stones.</summary>
    Assembly = 3,

    /// <summary>Every design in a batch, one output each.</summary>
    Batch = 4
}

/// <summary>How far along an export is, in a form a progress bar and a user can both read.</summary>
public enum ExportStage
{
    /// <summary>Accepted, nothing started.</summary>
    Queued = 0,

    /// <summary>Checking the path, the format and the scope before touching the document.</summary>
    Validating = 1,

    /// <summary>Building the mesh, when the format needs one.</summary>
    Meshing = 2,

    /// <summary>Writing the file.</summary>
    Writing = 3,

    /// <summary>Reading the file back to confirm it exists and is not empty.</summary>
    Verifying = 4,

    Completed = 5,
    Failed = 6,
    Cancelled = 7,

    /// <summary>Refused before any work: the request could not be satisfied, and nothing was written.</summary>
    Rejected = 8
}

/// <summary>
/// One export request, validated at construction.
///
/// <para><b>Why validation is here and not in the service.</b> An invalid request — a path with no folder, a name with a separator in it, a scope of
/// Selection with nothing selected — is refused before a document is touched. A service that validated late would have already consumed time and,
/// worse, could have written a partial file under the wrong name.</para>
///
/// <para><b>Why the source document is named and not held.</b> A request is data: it names the document, the scope and the output. Holding a live
/// document in it would make the request impossible to log, impossible to replay and impossible to test without Rhino.</para>
/// </summary>
public sealed record ExportRequest
{
    /// <summary>The characters a file name may not contain. Mirrors the set Windows rejects, plus the two separators explicitly.</summary>
    public static readonly char[] InvalidFileNameCharacters = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    public const int MaximumNameLength = 180;

    public string Id { get; }
    public string DocumentId { get; }

    /// <summary>The format the caller asked for, resolved to a catalogue record rather than kept as a string.</summary>
    public ExportFormat Format { get; }

    public ExportScope Scope { get; }

    /// <summary>The exact file the export will write. Never a folder: a folder is chosen by the user, the file name is derived and recorded.</summary>
    public string FilePath { get; }

    /// <summary>The object identifiers a <see cref="ExportScope.SingleObject"/> or <see cref="ExportScope.Assembly"/> export is restricted to.</summary>
    public IReadOnlyList<string> ObjectIds { get; }

    /// <summary>Whether the mesh should be built before writing, for a mesh format.</summary>
    public bool RequiresMeshing => Format.Family == ExportFormatFamily.Mesh;

    /// <summary>A line a manifest can carry: what was written and what it lost.</summary>
    public string Description => $"{Format.DisplayName} — {Scope.ToString().ToLowerInvariant()} — {FilePath}";

    /// <summary>
    /// A request built from a format id and a path.
    ///
    /// <para>The extension is taken from the format rather than accepted from the caller, so a request can never name a format and a mismatched
    /// extension: "STEP" written to a ".stl" is a file that opens in nothing, and it is the kind of mistake a UI can make when a user types a name
    /// and picks a format separately.</para>
    /// </summary>
    public static ExportRequest ForFormat(
        string id,
        string documentId,
        string formatId,
        ExportScope scope,
        string folder,
        string fileNameWithoutExtension,
        IEnumerable<string>? objectIds = null)
    {
        var format = ExportFormats.ById(formatId)
            ?? throw new DomainValidationException(
                $"'{formatId}' is not a format this build knows about.", nameof(formatId));

        if ((folder is null || string.IsNullOrWhiteSpace(folder)))
            throw new DomainValidationException("An export needs a folder to write into.", nameof(folder));

        if ((fileNameWithoutExtension is null || string.IsNullOrWhiteSpace(fileNameWithoutExtension)))
            throw new DomainValidationException("An export needs a file name.", nameof(fileNameWithoutExtension));

        var path = System.IO.Path.Combine(folder, fileNameWithoutExtension.Trim() + "." + format.PrimaryExtension);

        return new ExportRequest(id, documentId, format, scope, path, objectIds);
    }

    public ExportRequest(
        string id,
        string documentId,
        ExportFormat format,
        ExportScope scope,
        string filePath,
        IEnumerable<string>? objectIds = null)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("An export request needs an id.", nameof(id));

        if ((documentId is null || string.IsNullOrWhiteSpace(documentId)))
            throw new DomainValidationException(
                "An export needs a document id. Without one the host cannot know what to write.",
                nameof(documentId));

        Format = format ?? throw new DomainValidationException("An export needs a format.", nameof(format));

        if (!Enum.IsDefined(typeof(ExportScope), scope))
            throw new DomainValidationException("The export scope is unsupported.", nameof(scope));

        Scope = scope;
        Id = id.Trim();
        DocumentId = documentId.Trim();
        FilePath = ValidateFilePath(filePath);

        var ids = (objectIds ?? Array.Empty<string>())
            .Where(objectId => !(objectId is null || string.IsNullOrWhiteSpace(objectId)))
            .Select(objectId => objectId.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ObjectIds = Array.AsReadOnly(ids);

        // A scope that names objects but names none is a contradiction the caller should hear about, not a whole-document export in disguise.
        if (scope is ExportScope.SingleObject or ExportScope.Assembly && ObjectIds.Count == 0)
            throw new DomainValidationException(
                $"A {scope.ToString().ToLowerInvariant()} export must name at least one object.",
                nameof(objectIds));

        if (scope == ExportScope.Selection && ObjectIds.Count > 0)
            throw new DomainValidationException(
                "A selection export takes its objects from the document's selection. Naming objects as well would mean two sources of truth " +
                "for what was exported.",
                nameof(objectIds));

        if (scope == ExportScope.Batch && ObjectIds.Count == 0)
            throw new DomainValidationException(
                "A batch export must name the designs it covers.",
                nameof(objectIds));

        // The extension has to agree with the format, or Rhino would resolve a different exporter than the one the user chose and write a
        // file whose contents do not match its name.
        if (!Format.MatchesFileName(FilePath))
            throw new DomainValidationException(
                $"The output '{FilePath}' does not end in {string.Join(" or ", Format.Extensions.Select(extension => "." + extension))}, " +
                $"which is what {Format.DisplayName} needs. Rhino picks its exporter from the extension, so a mismatched name would write a " +
                "different format than the one chosen.",
                nameof(filePath));
    }

    /// <summary>
    /// A path that is safe to write to: absolute, named, and ending in a name rather than a separator.
    ///
    /// <para>Deliberately strict. An export that quietly rewrote the name would give a user a file they did not ask for; an export that accepted a
    /// relative path would write into whatever directory the host happened to be in.</para>
    /// </summary>
    public static string ValidateFilePath(string? filePath)
    {
        if ((filePath is null || string.IsNullOrWhiteSpace(filePath)))
            throw new DomainValidationException("An export needs a file path.", nameof(filePath));

        var cleaned = filePath.Trim();

        if (cleaned.IndexOfAny(new[] { '\r', '\n', '\t', '\0' }) >= 0)
            throw new DomainValidationException("A file path cannot contain control characters.", nameof(filePath));

        if (!System.IO.Path.IsPathRooted(cleaned))
            throw new DomainValidationException(
                $"'{cleaned}' is not an absolute path. An export writes to a folder the user chose, never to the host's current directory.",
                nameof(filePath));

        var directory = System.IO.Path.GetDirectoryName(cleaned);
        if ((directory is null || string.IsNullOrWhiteSpace(directory)))
            throw new DomainValidationException($"'{cleaned}' names no folder to write into.", nameof(filePath));

        var name = System.IO.Path.GetFileName(cleaned);
        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException($"'{cleaned}' ends in a separator, so it names no file.", nameof(filePath));

        if (name.IndexOfAny(InvalidFileNameCharacters) >= 0)
            throw new DomainValidationException(
                $"The file name '{name}' contains a character Windows does not allow in a name. " +
                $"Remove any of: {string.Join(" ", InvalidFileNameCharacters)}",
                nameof(filePath));

        if (name.Length > MaximumNameLength)
            throw new DomainValidationException(
                $"The file name is {name.Length} characters, longer than the {MaximumNameLength} this application will write.",
                nameof(filePath));

        return cleaned;
    }
}

/// <summary>
/// A written file, as it was found on disk afterwards.
///
/// <para><b>Why this is a separate type from the request.</b> A request says what was <i>asked for</i>. This says what <i>exists</i>: a path, a
/// length and a write time, each read back from the file system after the write. Every claim in a manifest comes from this type, never from the
/// request, so a manifest cannot describe a file that failed.</para>
/// </summary>
public sealed record ExportedFile
{
    public string FormatId { get; }
    public string FilePath { get; }
    public long ByteCount { get; }
    public DateTimeOffset WrittenAt { get; }

    /// <summary>The object count the export reported writing, when the host could say. Zero means it did not say, not that it wrote nothing.</summary>
    public int ObjectCount { get; }

    private ExportedFile(string formatId, string filePath, long byteCount, DateTimeOffset writtenAt, int objectCount)
    {
        FormatId = formatId;
        FilePath = filePath;
        ByteCount = byteCount;
        WrittenAt = writtenAt;
        ObjectCount = objectCount;
    }

    /// <summary>
    /// Records a file that was confirmed to exist with a non-zero length.
    ///
    /// Both conditions are enforced rather than assumed: a zero-byte file is a failed write that would still open as a corrupt document, and a
    /// path with no file behind it is exactly the claim this project's rules forbid.
    /// </summary>
    public static ExportedFile Record(string formatId, string filePath, long byteCount, DateTimeOffset writtenAt, int objectCount = 0)
    {
        if ((formatId is null || string.IsNullOrWhiteSpace(formatId)))
            throw new DomainValidationException("An exported file needs a format id.", nameof(formatId));

        if ((filePath is null || string.IsNullOrWhiteSpace(filePath)))
            throw new DomainValidationException("An exported file needs a path.", nameof(filePath));

        if (byteCount <= 0)
            throw new DomainValidationException(
                $"'{filePath}' was recorded as written but is {byteCount} bytes. An empty file is a failed write and is never counted as an export.",
                nameof(byteCount));

        if (objectCount < 0)
            throw new DomainValidationException("An object count cannot be negative.", nameof(objectCount));

        return new ExportedFile(formatId.Trim(), filePath.Trim(), byteCount, writtenAt, objectCount);
    }

    public string HumanSize => ByteCount switch
    {
        < 1024 => $"{ByteCount} bytes",
        < 1024 * 1024 => $"{ByteCount / 1024d:0.0} KB",
        _ => $"{ByteCount / (1024d * 1024d):0.0} MB"
    };
}

/// <summary>How one export turned out, and everything a report or a manifest needs to say about it honestly.</summary>
public sealed record ExportOutcome
{
    public string RequestId { get; }
    public ExportStage Stage { get; }

    /// <summary>The file, present only when a non-empty file was confirmed on disk.</summary>
    public ExportedFile? File { get; }

    /// <summary>Problems that did not stop the export, such as objects the format could not carry.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Reasons the export did not happen, or did not finish. Empty when <see cref="Stage"/> is Completed.</summary>
    public IReadOnlyList<string> Failures { get; }

    /// <summary>What the caller should know about the format, repeated here so a report is self-contained.</summary>
    public string? FormatLimitation { get; }

    public ExportOutcome(
        string requestId,
        ExportStage stage,
        ExportedFile? file = null,
        IEnumerable<string>? warnings = null,
        IEnumerable<string>? failures = null,
        string? formatLimitation = null)
    {
        RequestId = requestId ?? string.Empty;
        Stage = stage;
        File = file;
        Warnings = Array.AsReadOnly((warnings ?? Array.Empty<string>()).ToArray());
        Failures = Array.AsReadOnly((failures ?? Array.Empty<string>()).ToArray());
        FormatLimitation = (formatLimitation is null || string.IsNullOrWhiteSpace(formatLimitation)) ? null : formatLimitation.Trim();
    }

    /// <summary>Whether the export produced a verified file.</summary>
    public bool Succeeded => Stage == ExportStage.Completed && File is not null;

    /// <summary>Whether anything was written, whatever the outcome.</summary>
    public bool WroteAnything => File is not null;

    /// <summary>A refusal that wrote nothing.</summary>
    public static ExportOutcome Refused(string requestId, string reason, string? limitation = null) =>
        new(requestId, ExportStage.Rejected, failures: new[] { reason }, formatLimitation: limitation);

    /// <summary>
    /// Completion, which requires a file.
    ///
    /// The constructor refuses a Completed outcome with no file, because that is the exact shape of the failure this project is written against:
    /// a message saying an export ran, and nothing on disk.
    /// </summary>
    public static ExportOutcome Completed(string requestId, ExportedFile file, IEnumerable<string>? warnings = null, string? limitation = null)
    {
        if (file is null)
            throw new DomainValidationException(
                "An export cannot be reported as completed without the file it wrote.",
                nameof(file));

        return new ExportOutcome(requestId, ExportStage.Completed, file, warnings, null, limitation);
    }

    public static ExportOutcome Failed(string requestId, string reason, string? limitation = null) =>
        new(requestId, ExportStage.Failed, failures: new[] { reason }, formatLimitation: limitation);

    public static ExportOutcome Cancelled(string requestId, bool mayHaveWrittenPartially) =>
        new(requestId, ExportStage.Cancelled,
            failures: new[]
            {
                mayHaveWrittenPartially
                    ? "The export was cancelled after it had begun writing, so the output file may be incomplete. Check it before using it; " +
                      "this report does not count it as a successful export."
                    : "The export was cancelled before anything was written."
            });
}
