namespace JJ.JewelCad.Domain.Export;

/// <summary>What the workspace should tell a user about one format, right now, on this machine.</summary>
public enum FormatReadiness
{
    /// <summary>Never exported to in this session. Nothing is known. Not a failure — an absence of evidence.</summary>
    Untested = 0,

    /// <summary>An export returned success and a non-empty file was found on disk.</summary>
    Verified = 1,

    /// <summary>An export was attempted and did not produce a file. The reason travels with the row.</summary>
    Failed = 2,

    /// <summary>The format cannot be written at all here, and the row says why.</summary>
    Unavailable = 3
}

/// <summary>
/// One row of the export format matrix: a format, what it is good for, and what this machine has actually proven about it.
///
/// <para><b>Why the evidence column exists.</b> It would be a single line of code to print a table of formats with ticks beside them. It would also be
/// a claim: a tick beside STEP says this build writes STEP. The brief forbids that claim without a successful test, so the tick is not a constant — it
/// is the recorded result of an export that returned success and left a non-empty file. A format nobody has tried shows
/// <see cref="FormatReadiness.Untested"/>, which is the truth.</para>
/// </summary>
public sealed record FormatMatrixRow
{
    public string FormatId { get; }
    public string DisplayName { get; }
    public ExportFormatFamily Family { get; }
    public FormatReadiness Readiness { get; }

    /// <summary>When the format was last proven or last failed, if it has been tried.</summary>
    public DateTimeOffset? LastTestedAt { get; }

    /// <summary>The bytes written on the last successful export, when there was one.</summary>
    public long? LastByteCount { get; }

    /// <summary>The reason the last attempt failed, or why the format is unavailable.</summary>
    public string? Detail { get; }

    /// <summary>What this format cannot do, in a sentence a user reads before choosing it.</summary>
    public string Limitation { get; }

    public FormatMatrixRow(
        ExportFormat format,
        FormatReadiness readiness,
        string? detail = null,
        DateTimeOffset? lastTestedAt = null,
        long? lastByteCount = null)
    {
        if (format is null) throw new DomainValidationException("A matrix row needs a format.", nameof(format));

        if (!Enum.IsDefined(typeof(FormatReadiness), readiness))
            throw new DomainValidationException("The format readiness is unrecognised.", nameof(readiness));

        FormatId = format.Id;
        DisplayName = format.DisplayName;
        Family = format.Family;
        Limitation = format.Limitation;
        Readiness = readiness;
        Detail = (detail is null || string.IsNullOrWhiteSpace(detail)) ? null : detail.Trim();
        LastTestedAt = lastTestedAt;
        LastByteCount = lastByteCount;
    }

    /// <summary>Whether a user may reasonably expect this format to work here, on the evidence.</summary>
    public bool IsExpectedToWork => Readiness == FormatReadiness.Verified;

    /// <summary>Whether the format keeps editable geometry rather than triangles.</summary>
    public bool IsEditableModel => Family == ExportFormatFamily.EditableModel;

    /// <summary>The word for the readiness, chosen to be readable beside a filename in a list.</summary>
    public string ReadinessLabel => Readiness switch
    {
        FormatReadiness.Verified => "verified on this machine",
        FormatReadiness.Failed => "failed on this machine",
        FormatReadiness.Unavailable => "not available here",
        _ => "not yet tested"
    };

    public string FamilyLabel => Family switch
    {
        ExportFormatFamily.EditableModel => "editable CAD",
        ExportFormatFamily.Mesh => "mesh only",
        ExportFormatFamily.Drawing => "2D drawing",
        _ => "package"
    };
}

/// <summary>
/// The whole matrix: every format the build knows about, each with its own evidence.
///
/// <para><b>The distinction the UI must preserve.</b> The brief requires that native editable CAD is never confused with mesh-only exchange. That
/// distinction is structural here: <see cref="EditableRows"/> and <see cref="MeshRows"/> are separate queries, and
/// <see cref="ExplainHandoff"/> returns a sentence that says which kind of file a recipient is getting. A vendor sent an STL cannot resize a ring; a
/// vendor sent a STEP can.</para>
/// </summary>
public sealed record ExportFormatMatrix
{
    public IReadOnlyList<FormatMatrixRow> Rows { get; }

    public ExportFormatMatrix(IEnumerable<FormatMatrixRow>? rows = null)
    {
        Rows = Array.AsReadOnly((rows ?? Array.Empty<FormatMatrixRow>()).ToArray());
    }

    /// <summary>A matrix where every format is untested. The state before anything has been exported.</summary>
    public static ExportFormatMatrix Untested() =>
        new(ExportFormats.All.Select(format => new FormatMatrixRow(format, FormatReadiness.Untested)));

    /// <summary>Formats that keep editable geometry: 3DM, STEP, IGES, SAT.</summary>
    public IReadOnlyList<FormatMatrixRow> EditableRows =>
        Rows.Where(row => row.Family == ExportFormatFamily.EditableModel).ToArray();

    /// <summary>Formats that are triangles and nothing else: STL, OBJ, 3MF.</summary>
    public IReadOnlyList<FormatMatrixRow> MeshRows =>
        Rows.Where(row => row.Family == ExportFormatFamily.Mesh).ToArray();

    public IReadOnlyList<FormatMatrixRow> DrawingRows =>
        Rows.Where(row => row.Family == ExportFormatFamily.Drawing).ToArray();

    public IReadOnlyList<FormatMatrixRow> Verified => Rows.Where(row => row.Readiness == FormatReadiness.Verified).ToArray();

    public FormatMatrixRow? ById(string? formatId) =>
        (formatId is null || string.IsNullOrWhiteSpace(formatId))
            ? null
            : Rows.FirstOrDefault(row => string.Equals(row.FormatId, formatId, StringComparison.Ordinal));

    /// <summary>
    /// The best editable format available, for a user who has not chosen one.
    ///
    /// Returns null rather than guessing when nothing editable has been verified, because defaulting to a format that then fails is worse than asking
    /// the user to try one.
    /// </summary>
    public FormatMatrixRow? BestVerifiedEditable =>
        Verified.FirstOrDefault(row => row.FormatId == ExportFormats.ThreeDmId)
        ?? Verified.FirstOrDefault(row => row.Family == ExportFormatFamily.EditableModel);

    /// <summary>One sentence to show beside a format choice, saying what the recipient will be able to do.</summary>
    public static string ExplainHandoff(string formatId)
    {
        var format = ExportFormats.ById(formatId);

        if (format is null) return "This format is not one this build knows about.";

        return format.Family switch
        {
            ExportFormatFamily.EditableModel =>
                $"{format.DisplayName} keeps the actual surfaces and curves. Anyone with a CAD program can open it and change the design.",
            ExportFormatFamily.Mesh =>
                $"{format.DisplayName} records triangles only. It will print or cast, and it cannot be resized, have a stone moved, or be edited " +
                "as a solid. If the recipient may need to change the design, send an editable format as well.",
            ExportFormatFamily.Drawing =>
                $"{format.DisplayName} is a 2D drawing: dimensions and outlines, not a model. It is what a bench jeweller reads from, and it will not " +
                "print.",
            _ => $"{format.DisplayName} is a bundled deliverable."
        };
    }

    /// <summary>How many formats have been proven, out of how many exist. A line for a status bar, phrased so a low number does not read as a fault.</summary>
    public string CoverageLine =>
        $"{Verified.Count} of {Rows.Count} formats verified on this machine. " +
        "A format shows as verified only after an export produced a non-empty file.";
}
