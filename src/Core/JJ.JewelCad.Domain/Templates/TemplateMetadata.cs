namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// Everything that identifies a template and describes it to a user, independent of what it generates.
///
/// Separated from the template body on purpose: the browser needs to list, search, filter and version metadata without
/// materialising a geometry recipe for each of 60 templates, and a metadata-only read must never be able to throw
/// because a builder is unavailable.
/// </summary>
public sealed class TemplateMetadata
{
    public const int MaximumIdLength = 64;
    public const int MaximumNameLength = 160;
    public const int MaximumDescriptionLength = 2000;
    public const int MaximumTagCount = 24;
    public const int MaximumTagLength = 40;
    public const int MaximumVersion = 100_000;

    private readonly string[] _tags;
    private readonly TemplateStyle[] _styles;

    public TemplateMetadata(
        string templateId,
        string name,
        TemplateCategory category,
        TemplateKind kind,
        TemplateEngine engine,
        int version,
        string description,
        string author,
        IEnumerable<string>? tags = null,
        IEnumerable<TemplateStyle>? styles = null,
        string? previewReference = null,
        DateTimeOffset? createdAt = null,
        int minimumApplicationVersion = 1,
        bool isBuiltIn = false)
    {
        TemplateId = ValidateId(templateId);
        Name = Guard.Required(name, nameof(name), MaximumNameLength);
        if (!Enum.IsDefined(typeof(TemplateCategory), category))
            throw new DomainValidationException("Template category is unsupported.", nameof(category));
        if (!Enum.IsDefined(typeof(TemplateKind), kind))
            throw new DomainValidationException("Template kind is unsupported.", nameof(kind));
        if (!Enum.IsDefined(typeof(TemplateEngine), engine))
            throw new DomainValidationException("Template engine is unsupported.", nameof(engine));
        if (version < 1 || version > MaximumVersion)
            throw new DomainValidationException(
                $"A template version must be between 1 and {MaximumVersion}.", nameof(version));
        if (minimumApplicationVersion < 1 || minimumApplicationVersion > MaximumVersion)
            throw new DomainValidationException(
                "A minimum application version must be at least 1.", nameof(minimumApplicationVersion));

        Category = category;
        Kind = kind;
        Engine = engine;
        Version = version;
        Description = Guard.Required(description, nameof(description), MaximumDescriptionLength);
        Author = Guard.Required(author, nameof(author), 160);
        PreviewReference = (previewReference is null || string.IsNullOrWhiteSpace(previewReference))
            ? null
            : Guard.Required(previewReference, nameof(previewReference), 256);
        CreatedAt = (createdAt ?? DateTimeOffset.UtcNow).ToUniversalTime();
        MinimumApplicationVersion = minimumApplicationVersion;
        IsBuiltIn = isBuiltIn;

        _tags = NormaliseTags(tags);
        _styles = (styles ?? Array.Empty<TemplateStyle>())
            .Distinct()
            .OrderBy(style => style)
            .ToArray();
        foreach (var style in _styles)
            if (!Enum.IsDefined(typeof(TemplateStyle), style))
                throw new DomainValidationException("Template style is unsupported.", nameof(styles));

        // A workflow template has no engine to drive. Saying otherwise would let the dispatcher route a step list to a
        // geometry builder.
        if (kind == TemplateKind.Workflow && engine != TemplateEngine.ComponentAssembly)
            throw new DomainValidationException(
                "A workflow template produces no geometry of its own and cannot name a geometry engine.",
                nameof(engine));
    }

    /// <summary>Stable lowercase slug. Used for user strings, file names and component links, so it never changes.</summary>
    public string TemplateId { get; }

    public string Name { get; }

    public TemplateCategory Category { get; }

    public TemplateKind Kind { get; }

    public TemplateEngine Engine { get; }

    public int Version { get; }

    public string Description { get; }

    public string Author { get; }

    public IReadOnlyList<string> Tags => Array.AsReadOnly((string[])_tags.Clone());

    public IReadOnlyList<TemplateStyle> Styles => Array.AsReadOnly((TemplateStyle[])_styles.Clone());

    public string? PreviewReference { get; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>The application build number this template needs. A newer template on an older app is refused with a
    /// reason rather than failing halfway through generation.</summary>
    public int MinimumApplicationVersion { get; }

    /// <summary>True for templates shipped inside the application; they cannot be renamed or deleted by a user.</summary>
    public bool IsBuiltIn { get; }

    /// <summary>True when the template's parameters can be edited and regenerated.</summary>
    public bool IsEditable => Kind is TemplateKind.Parametric or TemplateKind.UserCreated or TemplateKind.Assembly;

    /// <summary>A copy at a later version. Refuses a version that does not advance, because reusing a version number is
    /// how a saved project ends up regenerating with different geometry than it was saved with.</summary>
    public TemplateMetadata NextVersion(int newVersion, string? newDescription = null) =>
        new(TemplateId, Name, Category, Kind, Engine, newVersion, newDescription ?? Description, Author, _tags,
            _styles, PreviewReference, CreatedAt, MinimumApplicationVersion, IsBuiltIn);

    /// <summary>A copy under a new identity, for duplication. Resets the version to 1 and clears the built-in flag,
    /// because a duplicate is always the user's own template regardless of what it was copied from.</summary>
    public TemplateMetadata WithIdentity(string templateId, string name) =>
        new(templateId, name, Category, Kind, Engine, 1, Description, Author, _tags, _styles, null,
            DateTimeOffset.UtcNow, MinimumApplicationVersion, isBuiltIn: false);

    public TemplateMetadata WithDescription(string description) =>
        new(TemplateId, Name, Category, Kind, Engine, Version, description, Author, _tags, _styles,
            PreviewReference, CreatedAt, MinimumApplicationVersion, IsBuiltIn);

    private static string[] NormaliseTags(IEnumerable<string>? tags)
    {
        if (tags is null) return Array.Empty<string>();
        var normalised = new List<string>();
        foreach (var tag in tags)
        {
            if ((tag is null || string.IsNullOrWhiteSpace(tag))) continue;
            var trimmed = tag.Trim().ToLowerInvariant();
            if (trimmed.Length > MaximumTagLength)
                throw new DomainValidationException(
                    $"A template tag cannot exceed {MaximumTagLength} characters.", nameof(tags));
            if (!normalised.Contains(trimmed, StringComparer.Ordinal)) normalised.Add(trimmed);
        }
        if (normalised.Count > MaximumTagCount)
            throw new DomainValidationException(
                $"A template cannot carry more than {MaximumTagCount} tags.", nameof(tags));
        return normalised.ToArray();
    }

    private static string ValidateId(string templateId)
    {
        var id = Guard.Required(templateId, nameof(templateId), MaximumIdLength);
        if (id != id.ToLowerInvariant())
            throw new DomainValidationException(
                "A template id must be lowercase; it is used to build user strings and file names.", nameof(templateId));
        foreach (var character in id)
        {
            var allowed = character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.' or '_';
            if (!allowed)
                throw new DomainValidationException(
                    "A template id may contain only lowercase letters, digits, dots, dashes and underscores.",
                    nameof(templateId));
        }
        if (id.StartsWith(".", StringComparison.Ordinal) || id.StartsWith("-", StringComparison.Ordinal))
            throw new DomainValidationException(
                "A template id cannot begin with a dot or a dash.", nameof(templateId));
        return id;
    }

    public override string ToString() => $"{TemplateId}@{Version} ({Category}/{Kind}/{Engine})";
}
