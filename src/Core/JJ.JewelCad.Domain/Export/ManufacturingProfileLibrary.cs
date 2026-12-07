namespace JJ.JewelCad.Domain.Export;

/// <summary>A profile and the record of how it changed.</summary>
public sealed record ManufacturingProfileVersion
{
    public ManufacturingProfile Profile { get; }
    public int Version => Profile.Version;

    /// <summary>What changed to produce this version, in the user's or the importer's words.</summary>
    public string Note { get; }

    public ManufacturingProfileVersion(ManufacturingProfile profile, string? note = null)
    {
        Profile = profile ?? throw new DomainValidationException("A profile version needs a profile.", nameof(profile));
        Note = (note is null || string.IsNullOrWhiteSpace(note)) ? string.Empty : note.Trim();
    }
}

/// <summary>
/// The store of manufacturing profiles: create, edit, duplicate, select, version.
///
/// <para><b>Why version history rather than overwrite.</b> A design validated against profile v3 was validated against v3's numbers. If the profile is
/// later edited and the old numbers are gone, the earlier validation cannot be re-examined and a report claiming it passed becomes unauditable. The
/// history keeps what each validation was actually measured against.</para>
/// </summary>
public sealed class ManufacturingProfileLibrary
{
    public const int MaximumProfiles = 100;
    public const int MaximumVersionsPerProfile = 50;

    private readonly Dictionary<string, List<ManufacturingProfileVersion>> _history = new(StringComparer.Ordinal);
    private string? _activeProfileId;

    /// <summary>The profile currently selected for new work. Null until one is chosen, which is what the workspace reports as "no process selected".</summary>
    public string? ActiveProfileId => _activeProfileId;

    public ManufacturingProfile? ActiveProfile =>
        _activeProfileId is null ? null : Current(_activeProfileId);

    public IReadOnlyList<ManufacturingProfile> All =>
        _history.Values.Select(versions => versions[versions.Count - 1].Profile).ToArray();

    public int Count => _history.Count;

    /// <summary>Adds a new profile, or records a new version of an existing one.</summary>
    public ManufacturingProfile Save(ManufacturingProfile profile, string? note = null)
    {
        if (profile is null) throw new DomainValidationException("A profile is required.", nameof(profile));

        if (!_history.TryGetValue(profile.Id, out var versions))
        {
            if (_history.Count >= MaximumProfiles)
                throw new DomainValidationException(
                    $"This session holds at most {MaximumProfiles} profiles. Remove one before adding another.",
                    nameof(profile));

            _history[profile.Id] = new List<ManufacturingProfileVersion> { new(profile, note) };
            return profile;
        }

        var current = versions[versions.Count - 1].Profile;

        // A save must advance the version by exactly one, or the history loses the state in between. Same rule the scene library uses, for the
        // same reason: a gap in a version history is indistinguishable from a lost edit.
        if (profile.Version != current.Version + 1)
            throw new DomainValidationException(
                $"Profile '{profile.Name}' arrived at version {profile.Version} but the recorded version is {current.Version}. A save must " +
                "advance the version by exactly one, or the history would lose the state in between.",
                nameof(profile));

        if (versions.Count >= MaximumVersionsPerProfile)
            versions.RemoveAt(0);

        versions.Add(new ManufacturingProfileVersion(profile, note));
        return profile;
    }

    public ManufacturingProfile? Current(string profileId) =>
        _history.TryGetValue(profileId, out var versions) ? versions[versions.Count - 1].Profile : null;

    public IReadOnlyList<ManufacturingProfileVersion> History(string profileId) =>
        _history.TryGetValue(profileId, out var versions)
            ? Array.AsReadOnly(versions.ToArray())
            : Array.Empty<ManufacturingProfileVersion>();

    /// <summary>Selects the profile new work is validated against.</summary>
    public ManufacturingProfile Select(string profileId)
    {
        var profile = Current(profileId) ?? throw new DomainValidationException(
            $"No manufacturing profile has the id '{profileId}'.", nameof(profileId));

        _activeProfileId = profile.Id;
        return profile;
    }

    public bool Remove(string profileId)
    {
        var removed = _history.Remove(profileId);

        if (removed && string.Equals(_activeProfileId, profileId, StringComparison.Ordinal))
            _activeProfileId = null;

        return removed;
    }

    /// <summary>Duplicates a profile under a new identity, starting its own version history.</summary>
    public ManufacturingProfile Duplicate(string profileId, string newId, string newName)
    {
        var source = Current(profileId) ?? throw new DomainValidationException(
            $"No manufacturing profile has the id '{profileId}'.", nameof(profileId));

        if (_history.ContainsKey(newId))
            throw new DomainValidationException($"A profile already has the id '{newId}'.", nameof(newId));

        var copy = source.DuplicatedAs(newId, newName);
        Save(copy, $"Copied from '{source.Name}' version {source.Version}.");

        return copy;
    }

    /// <summary>
    /// Records a user-entered profile from raw values, labelling it as user-entered.
    ///
    /// This is the path a user takes when their provider is not in the shipped set: they type what their documentation says and the profile is
    /// marked as their entry, never as a manufacturer figure this build vouched for.
    /// </summary>
    public ManufacturingProfile AddUserProfile(
        string id,
        string name,
        ManufacturingCategory category,
        double? buildX = null,
        double? buildY = null,
        double? buildZ = null,
        double? minimumWallThickness = null,
        double? minimumFeature = null,
        double? minimumClearance = null,
        string? machineName = null,
        string? provider = null,
        string? notes = null)
    {
        var profile = ManufacturingProfile.Create(
            id, name, category, ProfileProvenance.UserEntered,
            machineName, provider,
            sourceNote: "Entered by the user in this application.",
            buildVolumeXmm: buildX, buildVolumeYmm: buildY, buildVolumeZmm: buildZ,
            minimumWallThicknessMm: minimumWallThickness,
            minimumFeatureSizeMm: minimumFeature,
            minimumClearanceMm: minimumClearance,
            notes: notes);

        return Save(profile, "Created from user-entered values.");
    }
}

/// <summary>The shipped profiles: what a jeweller can choose before they enter their own.</summary>
public static class ManufacturingProfiles
{
    /// <summary>
    /// A permissive profile for a user who has not entered their process yet.
    ///
    /// Every minimum is null and the provenance says so. It exists so the workspace has a selectable starting state that honestly constrains nothing,
    /// rather than a default that looks authoritative and is invented.
    /// </summary>
    public const string UnspecifiedId = "jj.profile.unspecified";

    /// <summary>
    /// A generic castable-resin starting point.
    ///
    /// <para>Its minimums are <b>not</b> presented as any particular machine's specification — they are deliberately null, and the notes say a user
    /// must substitute their provider's published figures. Shipping invented numbers here would be exactly the thing the brief forbids, so the
    /// profile ships as a shell with guidance rather than as a false specific.</para>
    /// </summary>
    public const string CastableResinShellId = "jj.profile.castable-resin.template";

    public static IReadOnlyList<ManufacturingProfile> Shipped => Array.AsReadOnly(new[]
    {
        ManufacturingProfile.Create(
            UnspecifiedId,
            "No process selected",
            ManufacturingCategory.Custom,
            ProfileProvenance.Unspecified,
            notes: "Nothing is constrained. Geometry checks will report every limit as not evaluated rather than as a pass.",
            orientationGuidance: "Not applicable.",
            version: 1),

        ManufacturingProfile.Create(
            CastableResinShellId,
            "Castable resin — enter your provider's figures",
            ManufacturingCategory.CastableResin,
            ProfileProvenance.Unspecified,
            meshSettings: MeshPreparationSettings.ForPreset(MeshDensityPreset.Standard),
            preferredFormatId: ExportFormats.StlId,
            orientationGuidance:
                "Print so that surfaces that will be polished face away from the platform, and so that supports attach to a surface that " +
                "will be cut away or hidden. For a ring, standing the band on its edge keeps supports off the outer face.",
            notes:
                "This is a template, not a specification. Your casting service publishes its own minimum wall thickness, minimum feature size " +
                "and support rules; enter them here before relying on any check. No printer or resin figure has been assumed by this application.",
            version: 1)
    });

    /// <summary>
    /// A permissive, user-entered profile for a provider whose documentation the user has to hand.
    ///
    /// Deliberately not prefilled with numbers: the values are the user's to supply from their own service's data.
    /// </summary>
    public static ManufacturingProfile CreateUserTemplate(string id, string name, ManufacturingCategory category) =>
        ManufacturingProfile.Create(
            id, name, category, ProfileProvenance.UserEntered,
            sourceNote: "Entered by the user in this application.");
}
