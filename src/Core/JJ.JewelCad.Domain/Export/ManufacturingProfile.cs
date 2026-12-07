namespace JJ.JewelCad.Domain.Export;

/// <summary>The kind of production a profile describes.</summary>
public enum ManufacturingCategory
{
    /// <summary>Castable resin printed then investment-cast: the standard jewellery route.</summary>
    JewelleryResin = 0,

    /// <summary>A wax pattern printed for casting.</summary>
    WaxPrinting = 1,

    /// <summary>A resin explicitly rated for casting.</summary>
    CastableResin = 2,

    /// <summary>Direct metal printing, where the piece is the printed part.</summary>
    MetalAdditive = 3,

    /// <summary>A general-purpose FDM or SLA printer, not a jewellery process.</summary>
    GeneralPurpose = 4,

    /// <summary>A provider's own workflow, described only by what the provider published.</summary>
    Custom = 5
}

/// <summary>
/// Where a profile's numbers came from.
///
/// <para><b>The rule this enum exists to enforce.</b> The brief says never to invent printer or casting-machine specifications. The way to make that
/// more than a promise is to make the provenance a required field: a profile cannot be constructed without saying whether its numbers came from a
/// manufacturer's published data sheet, from the user's own entry, or from nothing at all. A profile with <see cref="Unspecified"/> minimums is a
/// permissive placeholder and is labelled as such wherever it appears.</para>
/// </summary>
public enum ProfileProvenance
{
    /// <summary>Numbers taken from a manufacturer's or provider's published specification. <see cref="ManufacturingProfile.SourceNote"/> must say which.</summary>
    ManufacturerDocumented = 0,

    /// <summary>Numbers the user typed for their own machine or provider.</summary>
    UserEntered = 1,

    /// <summary>No numbers known. Every minimum unset, and no validation is claimed from it.</summary>
    Unspecified = 2
}

/// <summary>
/// A manufacturing process profile: the limits a design must respect for one production route.
///
/// <para><b>Every minimum is nullable, and null means unknown rather than zero.</b> A zero minimum wall thickness would pass every design, silently
/// claiming a 0.02 mm wall is fine to cast. A null one makes the validator report the check as not evaluated, which is the honest answer when
/// nobody has said what the limit is.</para>
///
/// <para><b>Why the profile carries a category, an orientation preference and notes.</b> A castable-resin profile and a direct-metal profile have
/// different limits for the same design, and a support-free orientation is a real production concern. The notes field is where a provider's own
/// instructions live, in their words, rather than paraphrased into a number this code invented.</para>
/// </summary>
public sealed record ManufacturingProfile
{
    public const int MaximumNameLength = 120;
    public const int MaximumVersion = 9999;

    public string Id { get; }
    public string Name { get; }
    public int Version { get; }
    public ManufacturingCategory Category { get; }
    public ProfileProvenance Provenance { get; }

    /// <summary>The machine or service this profile describes, in the provider's own naming.</summary>
    public string MachineName { get; }

    /// <summary>The provider, or empty when the user is their own provider.</summary>
    public string Provider { get; }

    /// <summary>Which published document the numbers came from, or an empty string when none is claimed.</summary>
    public string SourceNote { get; }

    // ---- build volume, all nullable for the same reason as the minimums

    public double? BuildVolumeXmm { get; }
    public double? BuildVolumeYmm { get; }
    public double? BuildVolumeZmm { get; }

    // ---- process limits

    public double? MinimumWallThicknessMm { get; }
    public double? MinimumFeatureSizeMm { get; }
    public double? MinimumClearanceMm { get; }

    /// <summary>The mesh settings this profile asks for, so an export for this provider uses the right density.</summary>
    public MeshPreparationSettings MeshSettings { get; }

    /// <summary>The format this provider wants. Null when the profile does not specify one.</summary>
    public string? PreferredFormatId { get; }

    /// <summary>Whether this process wants supports, and roughly which orientation avoids needing them.</summary>
    public string OrientationGuidance { get; }

    /// <summary>Process-specific notes, in the provider's or the user's words.</summary>
    public string Notes { get; }

    public DateTimeOffset CreatedAt { get; }

    private ManufacturingProfile(
        string id,
        string name,
        int version,
        ManufacturingCategory category,
        ProfileProvenance provenance,
        string machineName,
        string provider,
        string sourceNote,
        double? buildVolumeXmm,
        double? buildVolumeYmm,
        double? buildVolumeZmm,
        double? minimumWallThicknessMm,
        double? minimumFeatureSizeMm,
        double? minimumClearanceMm,
        MeshPreparationSettings meshSettings,
        string? preferredFormatId,
        string orientationGuidance,
        string notes,
        DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        Version = version;
        Category = category;
        Provenance = provenance;
        MachineName = machineName;
        Provider = provider;
        SourceNote = sourceNote;
        BuildVolumeXmm = buildVolumeXmm;
        BuildVolumeYmm = buildVolumeYmm;
        BuildVolumeZmm = buildVolumeZmm;
        MinimumWallThicknessMm = minimumWallThicknessMm;
        MinimumFeatureSizeMm = minimumFeatureSizeMm;
        MinimumClearanceMm = minimumClearanceMm;
        MeshSettings = meshSettings;
        PreferredFormatId = preferredFormatId;
        OrientationGuidance = orientationGuidance;
        Notes = notes;
        CreatedAt = createdAt;
    }

    public static ManufacturingProfile Create(
        string id,
        string name,
        ManufacturingCategory category,
        ProfileProvenance provenance,
        string? machineName = null,
        string? provider = null,
        string? sourceNote = null,
        double? buildVolumeXmm = null,
        double? buildVolumeYmm = null,
        double? buildVolumeZmm = null,
        double? minimumWallThicknessMm = null,
        double? minimumFeatureSizeMm = null,
        double? minimumClearanceMm = null,
        MeshPreparationSettings? meshSettings = null,
        string? preferredFormatId = null,
        string? orientationGuidance = null,
        string? notes = null,
        int version = 1)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("A manufacturing profile needs an id.", nameof(id));

        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException("A manufacturing profile needs a name.", nameof(name));

        if (name.Trim().Length > MaximumNameLength)
            throw new DomainValidationException(
                $"A profile name is limited to {MaximumNameLength} characters.", nameof(name));

        if (!Enum.IsDefined(typeof(ManufacturingCategory), category))
            throw new DomainValidationException("The manufacturing category is unsupported.", nameof(category));

        if (!Enum.IsDefined(typeof(ProfileProvenance), provenance))
            throw new DomainValidationException("The profile provenance is unsupported.", nameof(provenance));

        if (version < 1 || version > MaximumVersion)
            throw new DomainValidationException($"A profile version is within [1, {MaximumVersion}].", nameof(version));

        // The promise the brief asks for, enforced: a profile that claims documented numbers must name the document.
        if (provenance == ProfileProvenance.ManufacturerDocumented && (sourceNote is null || string.IsNullOrWhiteSpace(sourceNote)))
            throw new DomainValidationException(
                "A profile whose numbers come from a manufacturer must name the document they came from. Without it the numbers are " +
                "indistinguishable from invented ones.",
                nameof(sourceNote));

        // And a profile with no numbers must admit it, rather than carrying a floor of zero that would pass every design.
        var anyLimit = buildVolumeXmm.HasValue || buildVolumeYmm.HasValue || buildVolumeZmm.HasValue ||
                       minimumWallThicknessMm.HasValue || minimumFeatureSizeMm.HasValue || minimumClearanceMm.HasValue;

        if (!anyLimit && provenance != ProfileProvenance.Unspecified)
            throw new DomainValidationException(
                "A profile with no build volume and no minimums carries no information, so its provenance must be stated as unspecified. " +
                "A profile that claims to be documented but constrains nothing would tell a designer their work is fine without checking it.",
                nameof(provenance));

        RequirePositive(buildVolumeXmm, nameof(buildVolumeXmm), "a build volume side");
        RequirePositive(buildVolumeYmm, nameof(buildVolumeYmm), "a build volume side");
        RequirePositive(buildVolumeZmm, nameof(buildVolumeZmm), "a build volume side");
        RequirePositive(minimumWallThicknessMm, nameof(minimumWallThicknessMm), "a minimum wall thickness");
        RequirePositive(minimumFeatureSizeMm, nameof(minimumFeatureSizeMm), "a minimum feature size");
        RequirePositive(minimumClearanceMm, nameof(minimumClearanceMm), "a minimum clearance");

        if (preferredFormatId is not null && ExportFormats.ById(preferredFormatId) is null)
            throw new DomainValidationException(
                $"The preferred format '{preferredFormatId}' is not one this build knows.", nameof(preferredFormatId));

        return new ManufacturingProfile(
            id.Trim(),
            name.Trim(),
            version,
            category,
            provenance,
            Clean(machineName),
            Clean(provider),
            Clean(sourceNote),
            buildVolumeXmm,
            buildVolumeYmm,
            buildVolumeZmm,
            minimumWallThicknessMm,
            minimumFeatureSizeMm,
            minimumClearanceMm,
            meshSettings ?? MeshPreparationSettings.ForPreset(MeshDensityPreset.Standard),
            Clean(preferredFormatId),
            Clean(orientationGuidance),
            Clean(notes),
            DateTimeOffset.UtcNow);
    }

    /// <summary>Whether this profile states enough to place a model on a platform.</summary>
    public bool HasBuildVolume => BuildVolumeXmm.HasValue && BuildVolumeYmm.HasValue && BuildVolumeZmm.HasValue;

    /// <summary>Whether this profile states enough to check any geometry at all.</summary>
    public bool HasAnyMinimum => MinimumWallThicknessMm.HasValue || MinimumFeatureSizeMm.HasValue || MinimumClearanceMm.HasValue;

    public string BuildVolumeDescription => HasBuildVolume
        ? $"{BuildVolumeXmm:0.#} × {BuildVolumeYmm:0.#} × {BuildVolumeZmm:0.#} mm"
        : "not stated";

    /// <summary>The provenance in words, so no screen can show a user-entered number as a manufacturer's.</summary>
    public string ProvenanceDescription => Provenance switch
    {
        ProfileProvenance.ManufacturerDocumented => $"From {SourceNote}",
        ProfileProvenance.UserEntered => "Entered by the user; not a manufacturer's published figure",
        _ => "Not specified. This profile constrains nothing."
    };

    public ManufacturingProfile WithVersion(int version) => Create(
        Id, Name, Category, Provenance, MachineName, Provider, SourceNote,
        BuildVolumeXmm, BuildVolumeYmm, BuildVolumeZmm,
        MinimumWallThicknessMm, MinimumFeatureSizeMm, MinimumClearanceMm,
        MeshSettings, PreferredFormatId, OrientationGuidance, Notes, version);

    /// <summary>A copy under a new identity, for duplicating a profile the user then edits.</summary>
    public ManufacturingProfile DuplicatedAs(string newId, string newName, int version = 1) => Create(
        newId, newName, Category, Provenance, MachineName, Provider, SourceNote,
        BuildVolumeXmm, BuildVolumeYmm, BuildVolumeZmm,
        MinimumWallThicknessMm, MinimumFeatureSizeMm, MinimumClearanceMm,
        MeshSettings, PreferredFormatId, OrientationGuidance, Notes, version);

    private static string Clean(string? value) => (value is null || string.IsNullOrWhiteSpace(value)) ? string.Empty : value.Trim();

    private static void RequirePositive(double? value, string name, string what)
    {
        if (!value.HasValue) return;

        if (double.IsNaN(value.Value) || double.IsInfinity(value.Value) || value.Value <= 0d)
            throw new DomainValidationException($"{char.ToUpperInvariant(what[0])}{what.Substring(1)} must be greater than zero.", name);
    }
}
