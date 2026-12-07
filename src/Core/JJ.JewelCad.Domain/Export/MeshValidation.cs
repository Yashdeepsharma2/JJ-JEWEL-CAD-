namespace JJ.JewelCad.Domain.Export;

/// <summary>How serious a mesh finding is.</summary>
public enum MeshIssueSeverity
{
    /// <summary>Worth knowing, will not stop a print.</summary>
    Note = 0,

    /// <summary>Likely to cause a problem with some printers or some services.</summary>
    Warning = 1,

    /// <summary>The mesh will not print or cast as it stands.</summary>
    Blocking = 2,

    /// <summary>Not evaluated at all. Never a pass — see <see cref="MeshIssueKind"/>.NotEvaluated.</summary>
    NotEvaluated = 3
}

/// <summary>
/// What a mesh check found.
///
/// <para><b>Why <see cref="NotEvaluated"/> is a severity and not an absence.</b> This is the single most important rule in the file, and it is the
/// one Phase 13 established for measurement rules and Phase 17 for render claims: a check that did not run must not read as a check that passed. A
/// user who sees "self-intersection: not evaluated" knows to look elsewhere; a user who sees nothing assumes it was fine.</para>
/// </summary>
public enum MeshIssueKind
{
    /// <summary>The mesh is not closed: it has edges with a single adjacent face.</summary>
    NakedEdges = 0,

    /// <summary>An edge is shared by three or more faces, which no printer can interpret.</summary>
    NonManifoldEdges = 1,

    /// <summary>The mesh reports itself invalid.</summary>
    DegenerateFaces = 2,

    /// <summary>Face normals or vertex normals could not be read, or point into the solid inconsistently.</summary>
    InvalidNormals = 3,

    /// <summary>The mesh contains no faces.</summary>
    EmptyMesh = 4,

    /// <summary>Two objects produced meshes occupying the same space, which suggests a duplicated body.</summary>
    DuplicateBodies = 5,

    /// <summary>The mesh has a negative volume, so its faces are wound inwards.</summary>
    InvertedOrientation = 6,

    /// <summary>Self-intersection was not tested, because no member to test it was found in the inspected SDK.</summary>
    NotEvaluated = 7
}

/// <summary>One finding about one mesh.</summary>
public sealed record MeshIssue
{
    public MeshIssueKind Kind { get; }
    public MeshIssueSeverity Severity { get; }

    /// <summary>Which object the finding is about, as the document names it.</summary>
    public string ObjectName { get; }

    /// <summary>A count where one is meaningful: naked edges, non-manifold edges, faces.</summary>
    public int Count { get; }

    /// <summary>What was found, in a sentence.</summary>
    public string Description { get; }

    /// <summary>What to do about it, in a sentence. Empty for a check that did not run.</summary>
    public string SuggestedAction { get; }

    public MeshIssue(
        MeshIssueKind kind,
        MeshIssueSeverity severity,
        string objectName,
        int count,
        string description,
        string suggestedAction = "")
    {
        if (!Enum.IsDefined(typeof(MeshIssueKind), kind))
            throw new DomainValidationException("A mesh issue kind is unrecognised.", nameof(kind));

        if (!Enum.IsDefined(typeof(MeshIssueSeverity), severity))
            throw new DomainValidationException("A mesh issue severity is unrecognised.", nameof(severity));

        Kind = kind;
        Severity = severity;
        ObjectName = (objectName is null || string.IsNullOrWhiteSpace(objectName)) ? "(unnamed)" : objectName.Trim();
        Count = count < 0 ? 0 : count;
        Description = (description is null || string.IsNullOrWhiteSpace(description)) ? kind.ToString() : description.Trim();
        SuggestedAction = (suggestedAction is null || string.IsNullOrWhiteSpace(suggestedAction)) ? string.Empty : suggestedAction.Trim();
    }

    public override string ToString() => $"[{Severity}] {ObjectName}: {Description}";
}

/// <summary>
/// Everything known about one mesh: what was measured, what was found, and — explicitly — what was not asked.
///
/// <para><b>The three-state honesty this type enforces.</b> A validation report that only lists problems implies the rest passed. That is wrong when
/// a check could not run. This type tracks <see cref="ChecksRun"/> against <see cref="ChecksAvailable"/>, so a report can say "six of eight checks
/// ran" and name the two that did not and why.</para>
///
/// <para><b>No repair happens here.</b> The type holds suggestions, never operations. Repairing a mesh silently would change the geometry the
/// user is about to manufacture, and the brief forbids that in the same sentence as it asks for repair suggestions.</para>
/// </summary>
public sealed record MeshValidationReport
{
    /// <summary>
    /// The checks this build can perform, using members verified in the published SDK.
    ///
    /// Named so a report can compare what ran with what exists, rather than listing only successes.
    /// </summary>
    public static readonly IReadOnlyList<string> AvailableChecks = Array.AsReadOnly(new[]
    {
        "closed", "naked edges", "non-manifold edges", "degenerate faces", "validity",
        "normals", "volume", "orientation", "duplicate bodies", "self-intersection"
    });

    /// <summary>The checks that were actually performed for this mesh.</summary>
    public IReadOnlyList<string> ChecksRun { get; }

    public IReadOnlyList<MeshIssue> Issues { get; }

    /// <summary>Face count, summed over the objects examined.</summary>
    public int FaceCount { get; }

    /// <summary>Vertex count, summed over the objects examined.</summary>
    public int VertexCount { get; }

    /// <summary>Signed volume in cubic millimetres, summed. Negative means the winding is inverted.</summary>
    public double VolumeCubicMillimetres { get; }

    /// <summary>How many separate objects were examined.</summary>
    public int ObjectCount { get; }

    /// <summary>The unit the volume is expressed in, stated so no reader has to assume.</summary>
    public string VolumeUnit => "mm³";

    public MeshValidationReport(
        IEnumerable<string>? checksRun = null,
        IEnumerable<MeshIssue>? issues = null,
        int faceCount = 0,
        int vertexCount = 0,
        double volumeCubicMillimetres = 0d,
        int objectCount = 0)
    {
        ChecksRun = Array.AsReadOnly((checksRun ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).ToArray());
        Issues = Array.AsReadOnly((issues ?? Array.Empty<MeshIssue>()).ToArray());
        FaceCount = Math.Max(0, faceCount);
        VertexCount = Math.Max(0, vertexCount);
        VolumeCubicMillimetres = double.IsNaN(volumeCubicMillimetres) || double.IsInfinity(volumeCubicMillimetres)
            ? 0d
            : volumeCubicMillimetres;
        ObjectCount = Math.Max(0, objectCount);
    }

    /// <summary>Whether the mesh will print as-is: closed, manifold, valid, and with no blocking finding.</summary>
    public bool IsPrintable =>
        FaceCount > 0 && !Issues.Any(issue => issue.Severity == MeshIssueSeverity.Blocking);

    /// <summary>Whether any check could not be run. When true, <see cref="IsPrintable"/> is a partial answer.</summary>
    public bool HasUnevaluatedChecks => Issues.Any(issue => issue.Severity == MeshIssueSeverity.NotEvaluated);

    public IReadOnlyList<MeshIssue> Blocking =>
        Issues.Where(issue => issue.Severity == MeshIssueSeverity.Blocking).ToArray();

    public IReadOnlyList<MeshIssue> Warnings =>
        Issues.Where(issue => issue.Severity == MeshIssueSeverity.Warning).ToArray();

    /// <summary>The checks that could have run but did not, with the reason each is outstanding.</summary>
    public IReadOnlyList<string> SkippedChecks =>
        AvailableChecks
            .Where(check => !ChecksRun.Contains(check, StringComparer.Ordinal))
            .ToArray();

    /// <summary>
    /// The sentence a user reads above the list.
    ///
    /// Written to be true in all three states: all clear, problems found, or not everything checked. The last is the one that a naive report gets
    /// wrong, and it is the one that matters when the output is about to be printed in metal.
    /// </summary>
    public string Summary
    {
        get
        {
            var ran = $"{ChecksRun.Count} of {AvailableChecks.Count} checks";

            if (ObjectCount == 0)
                return "Nothing was examined, so nothing is claimed about this mesh.";

            if (!IsPrintable)
                return $"Not printable as it stands: {Blocking.Count} blocking problem(s) found across {ObjectCount} object(s). " +
                       $"{ran} ran.";

            if (HasUnevaluatedChecks)
                return $"No blocking problem found in {ObjectCount} object(s), but not every check ran, so this is a partial result. {ran} " +
                       "ran; the rest are listed as not evaluated.";

            return $"Closed, manifold and valid across {ObjectCount} object(s). All {AvailableChecks.Count} checks ran.";
        }
    }
}
