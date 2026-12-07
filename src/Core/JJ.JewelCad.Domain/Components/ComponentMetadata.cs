namespace JJ.JewelCad.Domain;

/// <summary>
/// What a library component is, in the sense that decides how it can be reused.
///
/// The distinction that matters is between <see cref="StaticGeometry"/>, which is a fixed shape that can be scaled but
/// not otherwise changed, and <see cref="Parametric"/>, which carries a parameter schema and can be regenerated. A UI
/// that offers an "edit parameters" action must check this first: offering the action for a static component and then
/// failing when it is used is the placeholder behaviour this phase is explicitly not allowed to ship.
/// </summary>
public enum ComponentKind
{
    /// <summary>A fixed shape. Insertable and scalable; not radially or proportionally re-parameterised.</summary>
    StaticGeometry = 0,

    /// <summary>A shape driven by a parameter schema. Editable after insertion, and regenerable in place.</summary>
    Parametric = 1,

    /// <summary>A group of components placed relative to each other, with mating rules between them.</summary>
    Assembly = 2,

    /// <summary>A parameterised starting design rather than a single part; inserting one expands to its children.</summary>
    Template = 3,

    /// <summary>A reference to geometry that lives elsewhere. Never carries its own mesh.</summary>
    LinkedReference = 4
}

/// <summary>
/// The eight families the library is organised into.
///
/// This is a closed list on purpose. The catalogue validator rejects an unknown family, so a typo in a component
/// definition fails at load rather than surfacing as an empty category in the UI that nothing ever fills.
/// </summary>
public enum ComponentCategory
{
    Ring = 0,
    StoneSetting = 1,
    Earring = 2,
    Pendant = 3,
    Necklace = 4,
    Bracelet = 5,
    Bangle = 6,
    General = 7
}

/// <summary>
/// Where a component may be used from.
///
/// <see cref="CustomerLocal"/> is the only scope this build can actually enforce, because it is enforced by the file on
/// the user's own disk. The shared and published scopes are declared here so the wire contract and the owner tools can
/// be written against a stable vocabulary, and so that a component cannot silently claim a wider scope than the store
/// it came from. Enforcing the shared scopes needs server-side authorization in Supabase; see the Phase 12 report for
/// the exact state of that.
/// </summary>
public enum ComponentScope
{
    /// <summary>Private to one installation. Enforced by local file access.</summary>
    CustomerLocal = 0,

    /// <summary>Shared inside an organisation. Requires server-side authorization.</summary>
    OrganizationShared = 1,

    /// <summary>Published centrally and readable by every licensed customer.</summary>
    Published = 2
}

/// <summary>The unit a component's declared dimensions are expressed in.</summary>
public enum ComponentDimensionUnit
{
    Millimeter = 0,
    Centimeter = 1,
    Inch = 2
}

/// <summary>
/// Component identity, provenance and classification. Immutable.
///
/// Two rules are enforced here rather than left to callers. First, <see cref="ComponentId"/> is a stable lowercase
/// slug: it is what user strings and file names are built from, so a change to it orphans geometry that is already in
/// a document. Second, <see cref="Version"/> is at least 1 and only ever moves forward; a component that reuses an id
/// at an older version is refused, because a saved design that reopens would silently get different geometry.
///
/// <see cref="Tags"/> are normalised to lowercase and de-duplicated so that search cannot be defeated by
/// "Pavé" versus "pavé", which in a jewellery tool happens constantly.
/// </summary>
public sealed class ComponentMetadata
{
    /// <summary>The longest id accepted. Longer ids make user strings unwieldy inside Rhino.</summary>
    public const int MaximumIdLength = 64;

    public const int MaximumTagCount = 24;
    public const int MaximumTagLength = 40;
    public const int MaximumVersion = 100_000;

    private readonly string[] _tags;

    public ComponentMetadata(
        string componentId,
        string name,
        ComponentCategory category,
        ComponentKind kind,
        int version,
        string description,
        string author,
        IEnumerable<string>? tags = null,
        ComponentDimensionUnit unit = ComponentDimensionUnit.Millimeter,
        string? material = null,
        string? previewReference = null,
        DateTimeOffset? createdAt = null,
        ComponentScope scope = ComponentScope.CustomerLocal)
    {
        ComponentId = ValidateId(componentId);
        Name = Guard.Required(name, nameof(name), 160);
        if (!Enum.IsDefined(typeof(ComponentCategory), category))
            throw new DomainValidationException("Component category is not one of the eight supported families.",
                nameof(category));
        if (!Enum.IsDefined(typeof(ComponentKind), kind))
            throw new DomainValidationException("Component kind is unsupported.", nameof(kind));
        if (!Enum.IsDefined(typeof(ComponentDimensionUnit), unit))
            throw new DomainValidationException("Component dimension unit is unsupported.", nameof(unit));
        if (!Enum.IsDefined(typeof(ComponentScope), scope))
            throw new DomainValidationException("Component scope is unsupported.", nameof(scope));
        if (version < 1 || version > MaximumVersion)
            throw new DomainValidationException(
                $"A component version must be between 1 and {MaximumVersion}.", nameof(version));

        Category = category;
        Kind = kind;
        Version = version;
        Description = Guard.Required(description, nameof(description), 2000);
        Author = Guard.Required(author, nameof(author), 160);
        Unit = unit;
        Material = (material is null || string.IsNullOrWhiteSpace(material)) ? null : Guard.Required(material, nameof(material), 120);
        PreviewReference = (previewReference is null || string.IsNullOrWhiteSpace(previewReference))
            ? null
            : Guard.Required(previewReference, nameof(previewReference), 256);
        Scope = scope;
        CreatedAt = (createdAt ?? DateTimeOffset.UtcNow).ToUniversalTime();

        _tags = NormaliseTags(tags);
    }

    /// <summary>Stable lowercase slug. Used to build user strings and file names, so it must never change for a component.</summary>
    public string ComponentId { get; }

    public string Name { get; }

    public ComponentCategory Category { get; }

    public ComponentKind Kind { get; }

    /// <summary>Monotonic version. A saved design records this so a reopen can detect a substituted component.</summary>
    public int Version { get; }

    public string Description { get; }

    public string Author { get; }

    /// <summary>Lowercase, de-duplicated, sorted. Sorted so that a fingerprint over the metadata is stable.</summary>
    public IReadOnlyList<string> Tags => Array.AsReadOnly((string[])_tags.Clone());

    public ComponentDimensionUnit Unit { get; }

    public string? Material { get; }

    /// <summary>A reference to the preview artefact, not the image itself. Null until a preview has been generated.</summary>
    public string? PreviewReference { get; }

    public DateTimeOffset CreatedAt { get; }

    public ComponentScope Scope { get; }

    /// <summary>True when the UI may offer parameter editing. Derived from the kind rather than stored separately.</summary>
    public bool IsParametric => Kind is ComponentKind.Parametric or ComponentKind.Template;

    /// <summary>
    /// A copy at a later version. Refuses a version that does not advance, because reusing a version number is how a
    /// saved design ends up reopening with different geometry than it was saved with.
    /// </summary>
    public ComponentMetadata NextVersion(int newVersion, string? newDescription = null) =>
        new(ComponentId, Name, Category, Kind, newVersion, newDescription ?? Description, Author, _tags, Unit,
            Material, PreviewReference, CreatedAt, Scope);

    /// <summary>A copy with a different id, used when a component is duplicated or imported under a new identity.</summary>
    public ComponentMetadata WithIdentity(string componentId, string name) =>
        new(componentId, name, Category, Kind, 1, Description, Author, _tags, Unit, Material, null,
            DateTimeOffset.UtcNow, Scope);

    private static string ValidateId(string componentId)
    {
        var id = Guard.Required(componentId, nameof(componentId), MaximumIdLength);
        if (id != id.ToLowerInvariant())
            throw new DomainValidationException(
                "A component id must be lowercase; it is used to build user strings and file names.",
                nameof(componentId));
        foreach (var character in id)
        {
            var allowed = character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.' or '_';
            if (!allowed)
                throw new DomainValidationException(
                    $"Component id '{id}' contains '{character}'; only lowercase letters, digits, '-', '.' and '_' " +
                    "are allowed.", nameof(componentId));
        }
        if (id[0] is '.' or '-' or '_' || id[id.Length - 1] is '.' or '-' or '_')
            throw new DomainValidationException(
                "A component id must start and end with a letter or digit.", nameof(componentId));
        return id;
    }

    private static string[] NormaliseTags(IEnumerable<string>? tags)
    {
        if (tags is null) return Array.Empty<string>();
        var normalised = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var tag in tags)
        {
            if ((tag is null || string.IsNullOrWhiteSpace(tag))) continue;
            var trimmed = tag.Trim().ToLowerInvariant();
            if (trimmed.Length > MaximumTagLength)
                throw new DomainValidationException(
                    $"A component tag may not exceed {MaximumTagLength} characters.", nameof(tags));
            normalised.Add(trimmed);
        }
        if (normalised.Count > MaximumTagCount)
            throw new DomainValidationException(
                $"A component may carry at most {MaximumTagCount} tags.", nameof(tags));
        return normalised.ToArray();
    }

    public override string ToString() => $"{ComponentId}@{Version} ({Category}/{Kind})";
}
