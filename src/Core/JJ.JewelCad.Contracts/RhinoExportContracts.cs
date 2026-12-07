namespace JJ.JewelCad.Contracts;

/// <summary>What an export request asks the host to do.</summary>
public enum RhinoExportOperationKind
{
    /// <summary>Report which formats this host has proven, so the desktop shows evidence rather than a wish list.</summary>
    Capabilities = 0,

    /// <summary>Export one file.</summary>
    ExportFile = 1,

    /// <summary>Mesh the document's solids and report what was found, without writing anything.</summary>
    ValidateMeshes = 2,

    /// <summary>Validate the geometry against a process profile's limits.</summary>
    ValidateManufacturing = 3,

    /// <summary>Build and write a production package with a manifest.</summary>
    BuildPackage = 4,

    /// <summary>Check the design fits a platform at an orientation, without slicing.</summary>
    CheckBuildFit = 5,

    /// <summary>Reopen a written 3dm and report what is inside it.</summary>
    VerifyWritten = 6
}

/// <summary>
/// One export request over the wire.
///
/// <para><b>Why the format travels as an id, not an index.</b> Rhino's own file dialog uses an integer index into an internal table nobody can query.
/// Sending an index and hoping it lands on STEP would be the exact failure this phase exists to avoid, and the index changes with installed exporters.
/// The format is sent as the id this build knows, and the host resolves a file extension from it.</para>
/// </summary>
public sealed record RhinoExportRequest
{
    public string DocumentId { get; }
    public RhinoExportOperationKind Operation { get; }

    /// <summary>The full output path. Empty for operations that write nothing.</summary>
    public string FilePath { get; }

    /// <summary>The format id, such as "step" or "stl".</summary>
    public string FormatId { get; }

    /// <summary>Whether to export the whole document or only selected objects.</summary>
    public bool SelectionOnly { get; }

    /// <summary>The objects to export when <see cref="SelectionOnly"/> is set. Empty means the document's current selection.</summary>
    public IReadOnlyList<string> ObjectIds { get; }

    /// <summary>The mesh density preset name: "Draft", "Standard", "High" or "Custom".</summary>
    public string MeshPreset { get; }

    /// <summary>Chord height in millimetres. Zero means use the preset.</summary>
    public double ChordHeightMm { get; }

    /// <summary>Angle tolerance in degrees. Zero means use the preset.</summary>
    public double AngleToleranceDegrees { get; }

    /// <summary>The manufacturing profile to validate against.</summary>
    public RhinoManufacturingProfileDto? Profile { get; }

    /// <summary>The package name, for <see cref="RhinoExportOperationKind.BuildPackage"/>.</summary>
    public string PackageName { get; }

    /// <summary>The package contents to include, as <see cref="RhinoPackageContent"/> names.</summary>
    public IReadOnlyList<string> PackageContents { get; }

    /// <summary>Free-text notes the user wrote for the workshop.</summary>
    public string Notes { get; }

    /// <summary>The orientation in degrees about each axis, for a build-fit check.</summary>
    public double RotationXDegrees { get; }
    public double RotationYDegrees { get; }
    public double RotationZDegrees { get; }

    public RhinoExportRequest(
        string documentId,
        RhinoExportOperationKind operation,
        string? filePath = null,
        string? formatId = null,
        bool selectionOnly = false,
        IEnumerable<string>? objectIds = null,
        string? meshPreset = null,
        double chordHeightMm = 0d,
        double angleToleranceDegrees = 0d,
        RhinoManufacturingProfileDto? profile = null,
        string? packageName = null,
        IEnumerable<string>? packageContents = null,
        string? notes = null,
        double rotationXDegrees = 0d,
        double rotationYDegrees = 0d,
        double rotationZDegrees = 0d)
    {
        if (!Enum.IsDefined(typeof(RhinoExportOperationKind), operation))
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The export operation is unrecognised.");

        DocumentId = documentId ?? string.Empty;
        Operation = operation;
        FilePath = filePath ?? string.Empty;
        FormatId = formatId ?? string.Empty;
        SelectionOnly = selectionOnly;
        ObjectIds = Array.AsReadOnly((objectIds ?? Array.Empty<string>()).ToArray());
        MeshPreset = (meshPreset is null || string.IsNullOrWhiteSpace(meshPreset)) ? "Standard" : meshPreset.Trim();
        ChordHeightMm = chordHeightMm;
        AngleToleranceDegrees = angleToleranceDegrees;
        Profile = profile;
        PackageName = packageName ?? string.Empty;
        PackageContents = Array.AsReadOnly((packageContents ?? Array.Empty<string>()).ToArray());
        Notes = notes ?? string.Empty;
        RotationXDegrees = rotationXDegrees;
        RotationYDegrees = rotationYDegrees;
        RotationZDegrees = rotationZDegrees;
    }
}

/// <summary>
/// A process profile as it travels: numbers and provenance, with no behaviour.
///
/// <para>Mirrors the domain's <see cref="ManufacturingProfile"/> rather than embedding it, because a deserialiser cannot run domain validation. The host
/// rebuilds the domain type and that constructor then refuses an inconsistent profile — a manufacturer-documented profile with no source, for
/// instance — at the point it would be used rather than the point it was parsed.</para>
/// </summary>
public sealed record RhinoManufacturingProfileDto
{
    public string Id { get; }
    public string Name { get; }
    public int Version { get; }

    /// <summary>"ManufacturerDocumented", "UserEntered" or "Unspecified".</summary>
    public string Provenance { get; }

    /// <summary>"JewelleryResin", "WaxPrinting", "CastableResin", "MetalAdditive", "GeneralPurpose" or "Unspecified".</summary>
    public string Category { get; }

    public string MachineName { get; }
    public string Provider { get; }
    public string SourceNote { get; }

    public double? BuildVolumeXmm { get; }
    public double? BuildVolumeYmm { get; }
    public double? BuildVolumeZmm { get; }

    /// <summary>Every limit is nullable. Null reads as not checked; a zero would read as a pass.</summary>
    public double? MinimumWallThicknessMm { get; }
    public double? MinimumFeatureSizeMm { get; }
    public double? MinimumClearanceMm { get; }

    public string PreferredFormatId { get; }
    public string OrientationGuidance { get; }
    public string Notes { get; }

    public RhinoManufacturingProfileDto(
        string id,
        string name,
        int version,
        string provenance,
        string category,
        string? machineName = null,
        string? provider = null,
        string? sourceNote = null,
        double? buildVolumeXmm = null,
        double? buildVolumeYmm = null,
        double? buildVolumeZmm = null,
        double? minimumWallThicknessMm = null,
        double? minimumFeatureSizeMm = null,
        double? minimumClearanceMm = null,
        string? preferredFormatId = null,
        string? orientationGuidance = null,
        string? notes = null)
    {
        Id = id ?? string.Empty;
        Name = name ?? string.Empty;
        Version = version;
        Provenance = (provenance is null || string.IsNullOrWhiteSpace(provenance)) ? "Unspecified" : provenance.Trim();
        Category = (category is null || string.IsNullOrWhiteSpace(category)) ? "Unspecified" : category.Trim();
        MachineName = machineName ?? string.Empty;
        Provider = provider ?? string.Empty;
        SourceNote = sourceNote ?? string.Empty;
        BuildVolumeXmm = buildVolumeXmm;
        BuildVolumeYmm = buildVolumeYmm;
        BuildVolumeZmm = buildVolumeZmm;
        MinimumWallThicknessMm = minimumWallThicknessMm;
        MinimumFeatureSizeMm = minimumFeatureSizeMm;
        MinimumClearanceMm = minimumClearanceMm;
        PreferredFormatId = preferredFormatId ?? string.Empty;
        OrientationGuidance = orientationGuidance ?? string.Empty;
        Notes = notes ?? string.Empty;
    }
}

/// <summary>The package items a user can choose. Kept as names on the wire so an unknown one is refused rather than silently mapped.</summary>
public static class RhinoPackageContent
{
    public const string ExportedModel = "model";
    public const string PrintMesh = "mesh";
    public const string TechnicalDrawing = "drawing";
    public const string ValidationReport = "validation";
    public const string MaterialDescription = "materials";
    public const string ManufacturingNotes = "notes";
    public const string BuildLayout = "layout";

    public static readonly IReadOnlyList<string> All = Array.AsReadOnly(new[]
    {
        ExportedModel, PrintMesh, TechnicalDrawing, ValidationReport, MaterialDescription, ManufacturingNotes, BuildLayout
    });
}

/// <summary>One format's evidence, as the desktop shows it.</summary>
public sealed record RhinoExportFormatStatus
{
    public string FormatId { get; }
    public string DisplayName { get; }

    /// <summary>"EditableModel", "Mesh", "Drawing" or "Package".</summary>
    public string Family { get; }

    /// <summary>"Untested", "Verified", "Failed" or "Unavailable".</summary>
    public string Readiness { get; }

    public string Detail { get; }
    public string Limitation { get; }
    public long? LastByteCount { get; }

    public RhinoExportFormatStatus(
        string formatId,
        string displayName,
        string family,
        string readiness,
        string? detail = null,
        string? limitation = null,
        long? lastByteCount = null)
    {
        FormatId = formatId ?? string.Empty;
        DisplayName = displayName ?? string.Empty;
        Family = family ?? string.Empty;
        Readiness = readiness ?? "Untested";
        Detail = detail ?? string.Empty;
        Limitation = limitation ?? string.Empty;
        LastByteCount = lastByteCount;
    }
}

/// <summary>One file an export produced, read back from disk.</summary>
public sealed record RhinoExportedFileDto
{
    public string FormatId { get; }
    public string FilePath { get; }
    public long ByteCount { get; }
    public int ObjectCount { get; }
    public string WrittenAtUtc { get; }

    public RhinoExportedFileDto(string formatId, string filePath, long byteCount, int objectCount, string writtenAtUtc)
    {
        FormatId = formatId ?? string.Empty;
        FilePath = filePath ?? string.Empty;
        ByteCount = byteCount;
        ObjectCount = objectCount;
        WrittenAtUtc = writtenAtUtc ?? string.Empty;
    }
}

/// <summary>One mesh finding, flattened for the wire.</summary>
public sealed record RhinoMeshIssueDto
{
    public string Kind { get; }
    public string Severity { get; }
    public string ObjectName { get; }
    public int Count { get; }
    public string Description { get; }
    public string SuggestedAction { get; }

    public RhinoMeshIssueDto(string kind, string severity, string objectName, int count, string description, string? suggestedAction = null)
    {
        Kind = kind ?? string.Empty;
        Severity = severity ?? string.Empty;
        ObjectName = objectName ?? string.Empty;
        Count = count;
        Description = description ?? string.Empty;
        SuggestedAction = suggestedAction ?? string.Empty;
    }
}

/// <summary>What the host found when it validated the meshes.</summary>
public sealed record RhinoMeshValidationDto
{
    public int ObjectCount { get; }
    public int FaceCount { get; }
    public int VertexCount { get; }
    public double VolumeCubicMillimetres { get; }
    public IReadOnlyList<string> ChecksRun { get; }
    public IReadOnlyList<string> SkippedChecks { get; }
    public IReadOnlyList<RhinoMeshIssueDto> Issues { get; }

    /// <summary>Whether a printer could accept this as it stands. False when any check did not run.</summary>
    public bool IsPrintable { get; }

    public string Summary { get; }

    public RhinoMeshValidationDto(
        int objectCount,
        int faceCount,
        int vertexCount,
        double volumeCubicMillimetres,
        IEnumerable<string>? checksRun = null,
        IEnumerable<string>? skippedChecks = null,
        IEnumerable<RhinoMeshIssueDto>? issues = null,
        bool isPrintable = false,
        string? summary = null)
    {
        ObjectCount = objectCount;
        FaceCount = faceCount;
        VertexCount = vertexCount;
        VolumeCubicMillimetres = volumeCubicMillimetres;
        ChecksRun = Array.AsReadOnly((checksRun ?? Array.Empty<string>()).ToArray());
        SkippedChecks = Array.AsReadOnly((skippedChecks ?? Array.Empty<string>()).ToArray());
        Issues = Array.AsReadOnly((issues ?? Array.Empty<RhinoMeshIssueDto>()).ToArray());
        IsPrintable = isPrintable;
        Summary = summary ?? string.Empty;
    }
}

/// <summary>One manufacturing finding, flattened for the wire.</summary>
public sealed record RhinoManufacturingFindingDto
{
    public string CheckName { get; }

    /// <summary>"Passed", "Failed", "NotSupportedBySdk", "NoLimitInProfile" or "NotEvaluated".</summary>
    public string Result { get; }

    public string Severity { get; }
    public string Subject { get; }
    public string Description { get; }
    public double? MeasuredMm { get; }
    public double? LimitMm { get; }
    public string SuggestedAction { get; }

    public RhinoManufacturingFindingDto(
        string checkName,
        string result,
        string severity,
        string subject,
        string description,
        double? measuredMm = null,
        double? limitMm = null,
        string? suggestedAction = null)
    {
        CheckName = checkName ?? string.Empty;
        Result = result ?? string.Empty;
        Severity = severity ?? string.Empty;
        Subject = subject ?? string.Empty;
        Description = description ?? string.Empty;
        MeasuredMm = measuredMm;
        LimitMm = limitMm;
        SuggestedAction = suggestedAction ?? string.Empty;
    }
}

/// <summary>A manufacturing validation, as the desktop shows it.</summary>
public sealed record RhinoManufacturingValidationDto
{
    public string DesignName { get; }
    public string ProfileId { get; }
    public string ProfileName { get; }
    public int ProfileVersion { get; }
    public string ProfileProvenance { get; }
    public IReadOnlyList<RhinoManufacturingFindingDto> Findings { get; }
    public int ObjectCount { get; }

    /// <summary>The refusal that travels with every report. Never omitted.</summary>
    public string GuaranteeRefusal { get; }

    public RhinoManufacturingValidationDto(
        string designName,
        string profileId,
        string profileName,
        int profileVersion,
        string profileProvenance,
        IEnumerable<RhinoManufacturingFindingDto>? findings = null,
        int objectCount = 0,
        string? guaranteeRefusal = null)
    {
        DesignName = designName ?? string.Empty;
        ProfileId = profileId ?? string.Empty;
        ProfileName = profileName ?? string.Empty;
        ProfileVersion = profileVersion;
        ProfileProvenance = profileProvenance ?? string.Empty;
        Findings = Array.AsReadOnly((findings ?? Array.Empty<RhinoManufacturingFindingDto>()).ToArray());
        ObjectCount = objectCount;
        GuaranteeRefusal = (guaranteeRefusal is null || string.IsNullOrWhiteSpace(guaranteeRefusal))
            ? "This report describes geometry measured against limits you or a provider supplied. It is not a guarantee that a piece will " +
              "cast, print, hold a stone, or survive wear, and it is not a manufacturing approval or certification. Confirm every limit against " +
              "the actual process and provider before production."
            : guaranteeRefusal;
    }
}

/// <summary>One file inside a package.</summary>
public sealed record RhinoPackageFileDto
{
    public string RelativePath { get; }
    public string FormatId { get; }
    public long ByteCount { get; }
    public string Content { get; }

    public RhinoPackageFileDto(string relativePath, string formatId, long byteCount, string content)
    {
        RelativePath = relativePath ?? string.Empty;
        FormatId = formatId ?? string.Empty;
        ByteCount = byteCount;
        Content = content ?? string.Empty;
    }
}

/// <summary>A production package, as the desktop shows it.</summary>
public sealed record RhinoProductionPackageDto
{
    public string Name { get; }
    public IReadOnlyList<RhinoPackageFileDto> Files { get; }
    public string ManifestJson { get; }
    public string ArchivePath { get; }

    /// <summary>Problems found while verifying contents. Non-empty means the package is incomplete.</summary>
    public IReadOnlyList<string> IntegrityProblems { get; }

    public bool IsComplete { get; }
    public long TotalBytes { get; }

    public RhinoProductionPackageDto(
        string name,
        IEnumerable<RhinoPackageFileDto>? files = null,
        string? manifestJson = null,
        string? archivePath = null,
        IEnumerable<string>? integrityProblems = null,
        bool isComplete = false)
    {
        Name = name ?? string.Empty;
        Files = Array.AsReadOnly((files ?? Array.Empty<RhinoPackageFileDto>()).ToArray());
        ManifestJson = manifestJson ?? string.Empty;
        ArchivePath = archivePath ?? string.Empty;
        IntegrityProblems = Array.AsReadOnly((integrityProblems ?? Array.Empty<string>()).ToArray());
        IsComplete = isComplete;
        TotalBytes = Files.Sum(file => file.ByteCount);
    }
}

/// <summary>What a build-fit check found. A layout, not a sliced job.</summary>
public sealed record RhinoBuildFitDto
{
    public double SizeXmm { get; }
    public double SizeYmm { get; }
    public double SizeZmm { get; }

    public double PlatformWidthMm { get; }
    public double PlatformDepthMm { get; }
    public double PlatformHeightMm { get; }

    public bool Fits { get; }
    public string Detail { get; }

    /// <summary>The refusal that stops a layout being read as a finished print.</summary>
    public string SlicingRefusal { get; }

    public RhinoBuildFitDto(
        double sizeXmm,
        double sizeYmm,
        double sizeZmm,
        double platformWidthMm,
        double platformDepthMm,
        double platformHeightMm,
        bool fits,
        string? detail = null,
        string? slicingRefusal = null)
    {
        SizeXmm = sizeXmm;
        SizeYmm = sizeYmm;
        SizeZmm = sizeZmm;
        PlatformWidthMm = platformWidthMm;
        PlatformDepthMm = platformDepthMm;
        PlatformHeightMm = platformHeightMm;
        Fits = fits;
        Detail = detail ?? string.Empty;
        SlicingRefusal = (slicingRefusal is null || string.IsNullOrWhiteSpace(slicingRefusal))
            ? "This checks whether the design fits a build volume. It is not a sliced print job: no slicing was performed, and no printer " +
              "file was produced. Use your printer's own software to slice and to predict supports and print time."
            : slicingRefusal;
    }
}

/// <summary>What a written file contained when it was reopened.</summary>
public sealed record RhinoFileVerificationDto
{
    public string FilePath { get; }
    public int ObjectCount { get; }
    public double SizeXmm { get; }
    public double SizeYmm { get; }
    public double SizeZmm { get; }
    public bool Reopened { get; }
    public string? Error { get; }

    public RhinoFileVerificationDto(
        string filePath,
        int objectCount,
        double sizeXmm,
        double sizeYmm,
        double sizeZmm,
        bool reopened,
        string? error = null)
    {
        FilePath = filePath ?? string.Empty;
        ObjectCount = objectCount;
        SizeXmm = sizeXmm;
        SizeYmm = sizeYmm;
        SizeZmm = sizeZmm;
        Reopened = reopened;
        Error = (error is null || string.IsNullOrWhiteSpace(error)) ? null : error.Trim();
    }
}

/// <summary>Everything an export request can answer with.</summary>
public sealed record RhinoExportResult
{
    public bool Succeeded { get; }
    public string Operation { get; }

    /// <summary>Why the request did not succeed. Empty when <see cref="Succeeded"/>.</summary>
    public string FailureReason { get; }

    /// <summary>Warnings that did not stop the work: format limitations, objects a format could not carry.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The format catalogue with its evidence, for <see cref="RhinoExportOperationKind.Capabilities"/>.</summary>
    public IReadOnlyList<RhinoExportFormatStatus> Formats { get; }

    /// <summary>The file written, when one was written and confirmed.</summary>
    public RhinoExportedFileDto? File { get; }

    /// <summary>The mesh validation, when the operation asked for one.</summary>
    public RhinoMeshValidationDto? MeshValidation { get; }

    /// <summary>The manufacturing validation, when the operation asked for one.</summary>
    public RhinoManufacturingValidationDto? ManufacturingValidation { get; }

    /// <summary>The package, when one was built.</summary>
    public RhinoProductionPackageDto? Package { get; }

    /// <summary>The build-fit result, when one was checked.</summary>
    public RhinoBuildFitDto? BuildFit { get; }

    /// <summary>The reopen result, when a written file was verified.</summary>
    public RhinoFileVerificationDto? Verification { get; }

    public RhinoExportResult(
        bool succeeded,
        string operation,
        string? failureReason = null,
        IEnumerable<string>? warnings = null,
        IEnumerable<RhinoExportFormatStatus>? formats = null,
        RhinoExportedFileDto? file = null,
        RhinoMeshValidationDto? meshValidation = null,
        RhinoManufacturingValidationDto? manufacturingValidation = null,
        RhinoProductionPackageDto? package = null,
        RhinoBuildFitDto? buildFit = null,
        RhinoFileVerificationDto? verification = null)
    {
        Succeeded = succeeded;
        Operation = operation ?? string.Empty;
        FailureReason = failureReason ?? string.Empty;
        Warnings = Array.AsReadOnly((warnings ?? Array.Empty<string>()).ToArray());
        Formats = Array.AsReadOnly((formats ?? Array.Empty<RhinoExportFormatStatus>()).ToArray());
        File = file;
        MeshValidation = meshValidation;
        ManufacturingValidation = manufacturingValidation;
        Package = package;
        BuildFit = buildFit;
        Verification = verification;
    }

    public static RhinoExportResult Failed(string operation, string reason, IEnumerable<string>? warnings = null) =>
        new(false, operation, reason, warnings);
}
