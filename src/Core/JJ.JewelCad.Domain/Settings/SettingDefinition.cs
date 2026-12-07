namespace JJ.JewelCad.Domain;

/// <summary>Which jewellery component a setting belongs to, so regeneration can be scoped.</summary>
public enum SettingComponentRole
{
    CentreStone = 0,
    SideStone = 1,
    AccentStone = 2,
    Halo = 3,
    ChannelRun = 4,
    PaveField = 5,
    Cluster = 6,
    Gallery = 7,
    Unassigned = 8
}

/// <summary>
/// A setting as a first-class, editable design object: stable id, immutable link to a real gemstone, stored
/// configuration, revision history and stale-geometry detection. Never holds Rhino handles — the Rhino layer maps
/// <see cref="Id"/> to object ids and reports back what it actually created.
/// </summary>
public sealed record SettingDefinition
{
    public const int MaximumNameLength = 120;
    public const int MaximumHistoryEntries = 64;

    private SettingDefinition(
        string id,
        string name,
        SettingCategory category,
        SettingStoneReference stone,
        ISettingConfiguration configuration,
        StoneSeatParameters seat,
        SettingDimensions dimensions,
        string? parentComponentId,
        SettingComponentRole componentRole,
        bool isTemplate,
        string? templateId,
        IReadOnlyList<SettingParameterChange> history,
        int revision,
        int generatedRevision)
    {
        Id = id;
        Name = name;
        Category = category;
        Stone = stone;
        Configuration = configuration;
        Seat = seat;
        Dimensions = dimensions;
        ParentComponentId = parentComponentId;
        ComponentRole = componentRole;
        IsTemplate = isTemplate;
        TemplateId = templateId;
        History = history;
        Revision = revision;
        GeneratedRevision = generatedRevision;
    }

    /// <summary>Stable identifier; survives regeneration, editing and component re-parenting.</summary>
    public string Id { get; private init; }
    public string Name { get; private init; }
    public SettingCategory Category { get; private init; }

    /// <summary>Snapshot of the real gemstone this setting was built for (id + geometry signature).</summary>
    public SettingStoneReference Stone { get; private init; }
    public ISettingConfiguration Configuration { get; private init; }
    public StoneSeatParameters Seat { get; private init; }
    public SettingDimensions Dimensions { get; private init; }

    /// <summary>Parent jewellery component id (band, head, pendant body) — null until placed.</summary>
    public string? ParentComponentId { get; private init; }
    public SettingComponentRole ComponentRole { get; private init; }

    /// <summary>True when this setting is a reusable template rather than a placed instance.</summary>
    public bool IsTemplate { get; private init; }

    /// <summary>Id of the template this instance was created from, when applicable.</summary>
    public string? TemplateId { get; private init; }

    /// <summary>Parameter modification trail (bounded, newest last).</summary>
    public IReadOnlyList<SettingParameterChange> History { get; private init; }

    /// <summary>Increments on every successful parameter change; used to detect stale geometry.</summary>
    public int Revision { get; private init; }

    /// <summary>Revision that the last successful generation recorded (set by the engine, never by the UI).</summary>
    public int GeneratedRevision { get; private init; }

    /// <summary>True when parameters changed after the last successful generation.</summary>
    public bool IsGeometryOutdated => Revision > GeneratedRevision;

    public static SettingDefinition Create(
        string name,
        SettingStoneReference stone,
        ISettingConfiguration configuration,
        StoneSeatParameters? seat = null,
        SettingDimensions? dimensions = null,
        string? parentComponentId = null,
        SettingComponentRole componentRole = SettingComponentRole.CentreStone)
    {
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        var normalizedName = ValidateName(name);

        var issues = configuration.Validate();
        if (issues.Count > 0)
            throw new DomainValidationException(issues[0].Message, nameof(configuration));

        var resolvedSeat = (seat ?? StoneSeatParameters.DefaultFor(DefaultSeatMode(configuration.Category))).Validated();
        var resolvedDimensions = dimensions ?? SettingDimensions.Classic;

        return new SettingDefinition(
            Guid.NewGuid().ToString("N"),
            normalizedName,
            configuration.Category,
            stone,
            configuration,
            resolvedSeat,
            resolvedDimensions,
            (parentComponentId is null || string.IsNullOrWhiteSpace(parentComponentId)) ? null : parentComponentId.Trim(),
            componentRole,
            isTemplate: false,
            templateId: null,
            Array.Empty<SettingParameterChange>(),
            revision: 1,
            generatedRevision: 0);
    }

    /// <summary>
    /// Rehydrates a stored setting with its original id and revisions (deserialization only — never for new designs,
    /// so ids stay stable across save/restore and undo).
    /// </summary>
    public static SettingDefinition Restore(
        string id, string name, SettingStoneReference stone, ISettingConfiguration configuration,
        StoneSeatParameters seat, SettingDimensions dimensions, string? parentComponentId,
        SettingComponentRole componentRole, bool isTemplate, string? templateId, int revision, int generatedRevision)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id))) throw new DomainValidationException("A restored setting requires an id.", nameof(id));
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (seat is null) throw new ArgumentNullException(nameof(seat));
        if (dimensions is null) throw new ArgumentNullException(nameof(dimensions));
        if (revision < 1) throw new DomainValidationException("A restored revision must be positive.", nameof(revision));

        return new SettingDefinition(
            id.Trim(),
            ValidateName(name),
            configuration.Category,
            stone,
            configuration,
            seat,
            dimensions,
            (parentComponentId is null || string.IsNullOrWhiteSpace(parentComponentId)) ? null : parentComponentId.Trim(),
            componentRole,
            isTemplate,
            (templateId is null || string.IsNullOrWhiteSpace(templateId)) ? null : templateId,
            Array.Empty<SettingParameterChange>(),
            revision,
            generatedRevision < 0 ? 0 : generatedRevision);
    }

    /// <summary>Creates a reusable template from an existing setting (same geometry rules, no placement).</summary>
    public SettingDefinition AsTemplate(string name)
    {
        var templateName = ValidateName(name);
        return this with
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = templateName,
            ParentComponentId = null,
            ComponentRole = SettingComponentRole.Unassigned,
            IsTemplate = true,
            TemplateId = Id,
            History = Array.Empty<SettingParameterChange>(),
            Revision = 1,
            GeneratedRevision = 0
        };
    }

    /// <summary>Instantiates a placed setting from a template against a (possibly different) real stone.</summary>
    public SettingDefinition Instantiate(SettingStoneReference stone, string name, string? parentComponentId, SettingComponentRole role)
    {
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        return this with
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = ValidateName(name),
            Stone = stone,
            ParentComponentId = (parentComponentId is null || string.IsNullOrWhiteSpace(parentComponentId)) ? null : parentComponentId.Trim(),
            ComponentRole = role,
            IsTemplate = false,
            TemplateId = IsTemplate ? Id : TemplateId,
            History = Array.Empty<SettingParameterChange>(),
            Revision = 1,
            GeneratedRevision = 0
        };
    }

    /// <summary>
    /// Applies a parameter change. Invalid configurations are rejected outright so the last valid model survives.
    /// </summary>
    public SettingDefinition WithConfiguration(ISettingConfiguration configuration, string changeDescription, string source = "user")
    {
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (configuration.Category != Category)
            throw new DomainValidationException("A setting cannot change its family; create a new setting instead.", nameof(configuration));
        var issues = configuration.Validate();
        if (issues.Count > 0) throw new DomainValidationException(issues[0].Message, nameof(configuration));
        return this with
        {
            Configuration = configuration,
            History = Append(changeDescription, source),
            Revision = Revision + 1
        };
    }

    public SettingDefinition WithSeat(StoneSeatParameters seat, string changeDescription, string source = "user")
    {
        var validated = (seat ?? throw new ArgumentNullException(nameof(seat))).Validated();
        return this with { Seat = validated, History = Append(changeDescription, source), Revision = Revision + 1 };
    }

    public SettingDefinition WithDimensions(SettingDimensions dimensions, string changeDescription, string source = "user")
    {
        if (dimensions is null) throw new ArgumentNullException(nameof(dimensions));
        return this with { Dimensions = dimensions, History = Append(changeDescription, source), Revision = Revision + 1 };
    }

    /// <summary>Re-targets the setting at a newer snapshot of a stone and marks the previous generation as stale.</summary>
    public SettingDefinition WithStone(SettingStoneReference stone, string changeDescription, string source = "catalogue")
    {
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        return this with { Stone = stone, History = Append(changeDescription, source), Revision = Revision + 1 };
    }

    public SettingDefinition WithParent(string? parentComponentId, SettingComponentRole role) => this with
    {
        ParentComponentId = (parentComponentId is null || string.IsNullOrWhiteSpace(parentComponentId)) ? null : parentComponentId.Trim(),
        ComponentRole = role
    };

    /// <summary>Records that geometry for the current revision was produced successfully.</summary>
    public SettingDefinition MarkGenerated() => this with { GeneratedRevision = Revision };

    /// <summary>True when the stored stone snapshot no longer matches the live gemstone.</summary>
    public bool IsStoneOutdated(SettingStoneReference? liveStone) => Stone.DiffersFrom(liveStone) is not null;

    /// <summary>Reason the geometry must be regenerated, or null when it is current.</summary>
    public string? RegenerationReason(SettingStoneReference? liveStone)
    {
        var stoneReason = Stone.DiffersFrom(liveStone);
        if (stoneReason is not null) return stoneReason;
        return IsGeometryOutdated ? "setting parameters changed after generation" : null;
    }

    /// <summary>Structural validation independent of geometry generation.</summary>
    public GeometryValidationResult Validate()
    {
        var issues = new List<GeometryValidationIssue>(Configuration.Validate());
        foreach (var issue in Seat.ValidatedSafe()) issues.Add(issue);
        if ((ParentComponentId is null || string.IsNullOrWhiteSpace(ParentComponentId)) && !IsTemplate)
            issues.Add(new GeometryValidationIssue("setting.parent.missing",
                "A placed setting must belong to a parent jewellery component.", GeometryValidationSeverity.Warning));
        if (Revision < 1)
            issues.Add(new GeometryValidationIssue("setting.revision", "Revision must be positive.", GeometryValidationSeverity.Error));
        return new GeometryValidationResult(issues);
    }

    private IReadOnlyList<SettingParameterChange> Append(string description, string source)
    {
        var history = new List<SettingParameterChange>(History)
        {
            new(Revision + 1, (description is null || string.IsNullOrWhiteSpace(description)) ? "parameter changed" : description.Trim(),
                (source is null || string.IsNullOrWhiteSpace(source)) ? "user" : source.Trim(), DateTimeOffset.UtcNow)
        };
        if (history.Count > MaximumHistoryEntries) history.RemoveRange(0, history.Count - MaximumHistoryEntries);
        return history.AsReadOnly();
    }

    private static StoneSeatMode DefaultSeatMode(SettingCategory category) => category switch
    {
        SettingCategory.Bezel => StoneSeatMode.FullBezel,
        SettingCategory.Channel => StoneSeatMode.ChannelGroove,
        _ => StoneSeatMode.GirdleBearings
    };

    private static string ValidateName(string name)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name))) throw new DomainValidationException("A setting requires a name.", nameof(name));
        var trimmed = name.Trim();
        if (trimmed.Length > MaximumNameLength)
            throw new DomainValidationException($"A setting name may not exceed {MaximumNameLength} characters.", nameof(name));
        foreach (var character in trimmed)
            if (char.IsControl(character))
                throw new DomainValidationException("A setting name may not contain control characters.", nameof(name));
        return trimmed;
    }
}

/// <summary>One stored parameter modification.</summary>
public sealed record SettingParameterChange(int Revision, string Description, string Source, DateTimeOffset OccurredAt);

internal static class StoneSeatParametersExtensions
{
    public static IReadOnlyList<GeometryValidationIssue> ValidatedSafe(this StoneSeatParameters seat)
    {
        try
        {
            seat.Validated();
            return Array.Empty<GeometryValidationIssue>();
        }
        catch (DomainValidationException exception)
        {
            return new[] { new GeometryValidationIssue("setting.seat.invalid", exception.Message, GeometryValidationSeverity.Error) };
        }
    }
}
