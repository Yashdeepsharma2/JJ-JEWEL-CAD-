namespace JJ.JewelCad.Domain;

/// <summary>
/// One editable ornament component: a body, a post, a clasp, one link of a chain, one stone holder. Components are
/// the unit of editing, regeneration and undo — a design is a graph of them, never a single opaque blob.
/// </summary>
public sealed class OrnamentComponent
{
    public const int MaximumAttachments = 16;

    public OrnamentComponent(
        string componentId,
        string displayName,
        OrnamentComponentRole role,
        OrnamentSide side,
        IOrnamentConfiguration configuration,
        IReadOnlyList<AttachmentPoint>? attachments = null,
        string? gemstoneId = null,
        string? settingId = null,
        string? parentComponentId = null)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)) || componentId.Length > 80 || !IsStableId(componentId))
            throw new DomainValidationException("A component id must be a stable 32-hex or GUID identifier.", nameof(componentId));
        ComponentId = componentId;
        DisplayName = Guard.Required(displayName, nameof(displayName), 160);
        if (!Enum.IsDefined(typeof(OrnamentComponentRole), role))
            throw new DomainValidationException("The component role is unsupported.", nameof(role));
        Role = role;
        if (!Enum.IsDefined(typeof(OrnamentSide), side))
            throw new DomainValidationException("The component side is unsupported.", nameof(side));
        Side = side;
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));

        var list = attachments ?? Array.Empty<AttachmentPoint>();
        if (list.Count > MaximumAttachments)
            throw new DomainValidationException($"A component supports at most {MaximumAttachments} attachment points.", nameof(attachments));
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attachment in list)
        {
            if (attachment is null) throw new ArgumentException("An attachment point cannot be null.", nameof(attachments));
            if (!names.Add(attachment.Name))
                throw new DomainValidationException($"Two attachment points share the name '{attachment.Name}'.", nameof(attachments));
        }
        Attachments = Array.AsReadOnly(list.ToArray());

        GemstoneId = (gemstoneId is null || string.IsNullOrWhiteSpace(gemstoneId)) ? null : Guard.Required(gemstoneId, nameof(gemstoneId), 80);
        SettingId = (settingId is null || string.IsNullOrWhiteSpace(settingId)) ? null : Guard.Required(settingId, nameof(settingId), 80);
        ParentComponentId = (parentComponentId is null || string.IsNullOrWhiteSpace(parentComponentId)) ? null : Guard.Required(parentComponentId, nameof(parentComponentId), 80);
    }

    /// <summary>Stable across regeneration, saves and Rhino reloads.</summary>
    public string ComponentId { get; }
    public string DisplayName { get; }
    public OrnamentComponentRole Role { get; }
    public OrnamentSide Side { get; }
    public IOrnamentConfiguration Configuration { get; }
    public IReadOnlyList<AttachmentPoint> Attachments { get; }

    /// <summary>The gemstone this component holds, or null. Links into the Phase 07 gemstone engine.</summary>
    public string? GemstoneId { get; }

    /// <summary>The Phase 08 setting that seats the gemstone, or null.</summary>
    public string? SettingId { get; }
    public string? ParentComponentId { get; }

    public OrnamentCategory Category => Configuration.Category;

    public AttachmentPoint? FindAttachment(string name)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name))) return null;
        foreach (var attachment in Attachments)
            if (string.Equals(attachment.Name, name, StringComparison.Ordinal)) return attachment;
        return null;
    }

    /// <summary>Returns a copy with a new configuration, preserving every identity and link.</summary>
    public OrnamentComponent WithConfiguration(IOrnamentConfiguration configuration, string? displayName = null) =>
        new(ComponentId, displayName ?? DisplayName, Role, Side, configuration, Attachments, GemstoneId, SettingId, ParentComponentId);

    public OrnamentComponent WithAttachments(IReadOnlyList<AttachmentPoint> attachments) =>
        new(ComponentId, DisplayName, Role, Side, Configuration, attachments, GemstoneId, SettingId, ParentComponentId);

    public OrnamentComponent WithLinks(string? gemstoneId, string? settingId) =>
        new(ComponentId, DisplayName, Role, Side, Configuration, Attachments, gemstoneId, settingId, ParentComponentId);

    /// <summary>The mirrored twin used for the right-hand member of a pair. Ids are supplied by the caller.</summary>
    public OrnamentComponent MirrorAs(string componentId, string displayName) =>
        new(componentId, displayName, Role, OrnamentSide.Right, Configuration, Attachments.Select(a => a.MirrorX()).ToArray(),
            GemstoneId, SettingId, ParentComponentId);

    internal static bool IsStableId(string value) =>
        Guid.TryParse(value, out _) || (value.Length == 32 && value.All(Uri.IsHexDigit));
}

/// <summary>
/// A complete ornament design: an ordered set of components plus the declared joins between them. Immutable; every
/// mutation returns a new design so undo and last-valid retention are trivial and never alias.
/// </summary>
public sealed class OrnamentDesign
{
    public const int MaximumComponents = 2048;
    public const int MaximumConnections = 4096;
    public const int MaximumHistory = 500;

    private readonly List<OrnamentOperation> _history = new();

    private OrnamentDesign(
        string designId,
        string name,
        OrnamentCategory category,
        IReadOnlyList<OrnamentComponent> components,
        IReadOnlyList<OrnamentConnection> connections,
        int revision,
        string? notes)
    {
        DesignId = designId;
        Name = name;
        Category = category;
        Components = components;
        Connections = connections;
        Revision = revision;
        Notes = notes;
    }

    public string DesignId { get; }
    public string Name { get; }
    public OrnamentCategory Category { get; }
    public IReadOnlyList<OrnamentComponent> Components { get; }
    public IReadOnlyList<OrnamentConnection> Connections { get; }
    public int Revision { get; }
    public string? Notes { get; }
    public IReadOnlyList<OrnamentOperation> History => _history.AsReadOnly();

    public static OrnamentDesign Create(string name, OrnamentCategory category, string? designId = null, string? notes = null)
    {
        if (!Enum.IsDefined(typeof(OrnamentCategory), category))
            throw new DomainValidationException("The ornament category is unsupported.", nameof(category));
        return new OrnamentDesign(
            (designId is null || string.IsNullOrWhiteSpace(designId)) ? Guid.NewGuid().ToString("N") : ValidateId(designId, nameof(designId)),
            Guard.Required(name, nameof(name), 160),
            category,
            Array.Empty<OrnamentComponent>(),
            Array.Empty<OrnamentConnection>(),
            0,
            (notes is null || string.IsNullOrWhiteSpace(notes)) ? null : Guard.Required(notes, nameof(notes), 512));
    }

    public OrnamentComponent? Find(string componentId)
    {
        foreach (var component in Components)
            if (string.Equals(component.ComponentId, componentId, StringComparison.Ordinal)) return component;
        return null;
    }

    public IReadOnlyList<OrnamentComponent> OnSide(OrnamentSide side) =>
        Array.AsReadOnly(Components.Where(c => c.Side == side).ToArray());

    /// <summary>Adds a component. Duplicate ids are rejected — ids are the contract with Rhino user strings.</summary>
    public OrnamentDesign Add(OrnamentComponent component, string description = "component.added")
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (Components.Count >= MaximumComponents)
            throw new DomainValidationException($"A design supports at most {MaximumComponents} components.", nameof(component));
        if (Find(component.ComponentId) is not null)
            throw new DomainValidationException($"The component id '{component.ComponentId}' already exists in this design.", nameof(component));
        var next = Components.ToList();
        next.Add(component);
        return With(next, Connections, description);
    }

    /// <summary>Replaces a component in place. The replacement keeps the original id or the call is rejected.</summary>
    public OrnamentDesign Replace(OrnamentComponent component, string description = "component.replaced")
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        var index = IndexOf(component.ComponentId);
        if (index < 0)
            throw new DomainValidationException($"No component '{component.ComponentId}' exists in this design.", nameof(component));
        var next = Components.ToList();
        next[index] = component;
        return With(next, Connections, description);
    }

    /// <summary>Removes a component together with every connection that touched it.</summary>
    public OrnamentDesign Remove(string componentId, string description = "component.removed")
    {
        var index = IndexOf(componentId);
        if (index < 0)
            throw new DomainValidationException($"No component '{componentId}' exists in this design.", nameof(componentId));
        var next = Components.ToList();
        next.RemoveAt(index);
        var keptConnections = Connections.Where(c => !c.Touches(componentId)).ToArray();
        return With(next, keptConnections, description);
    }

    /// <summary>
    /// Declares a join, verifying both attachments exist and can physically meet. This is a geometric check, not a
    /// mechanical-strength certification.
    /// </summary>
    public (OrnamentDesign Design, IReadOnlyList<GeometryValidationIssue> Issues) Connect(OrnamentConnection connection)
    {
        if (connection is null) throw new ArgumentNullException(nameof(connection));
        var issues = new List<GeometryValidationIssue>();
        var from = Find(connection.FromComponentId);
        var to = Find(connection.ToComponentId);
        if (from is null || to is null)
        {
            issues.Add(OrnamentIssues.Error("ornament.connect.missing",
                "A connection references a component that is not part of this design."));
            return (this, issues.AsReadOnly());
        }
        var fromPoint = from.FindAttachment(connection.FromAttachment);
        var toPoint = to.FindAttachment(connection.ToAttachment);
        if (fromPoint is null || toPoint is null)
        {
            issues.Add(OrnamentIssues.Error("ornament.connect.attachment",
                $"A connection references an attachment that does not exist on '{from.DisplayName}' or '{to.DisplayName}'."));
            return (this, issues.AsReadOnly());
        }
        if (!fromPoint.CanJoin(toPoint))
        {
            issues.Add(OrnamentIssues.Error("ornament.connect.gap",
                $"'{fromPoint.Name}' and '{toPoint.Name}' do not meet: the gap is {fromPoint.DistanceTo(toPoint):0.000} mm " +
                "or they do not face each other."));
            return (this, issues.AsReadOnly());
        }
        if (Connections.Count >= MaximumConnections)
        {
            issues.Add(OrnamentIssues.Error("ornament.connect.limit", $"A design supports at most {MaximumConnections} connections."));
            return (this, issues.AsReadOnly());
        }
        foreach (var existing in Connections)
        {
            if (string.Equals(existing.FromComponentId, connection.FromComponentId, StringComparison.Ordinal) &&
                string.Equals(existing.FromAttachment, connection.FromAttachment, StringComparison.Ordinal))
            {
                issues.Add(OrnamentIssues.Error("ornament.connect.duplicate",
                    $"'{fromPoint.Name}' is already joined; an attachment point can only be used once."));
                return (this, issues.AsReadOnly());
            }
        }
        var next = Connections.ToList();
        next.Add(connection);
        return (With(Components, next, "connection.added"), issues.AsReadOnly());
    }

    /// <summary>Every connection whose endpoints both exist and whose attachments physically meet.</summary>
    public IReadOnlyList<GeometryValidationIssue> ValidateConnections()
    {
        var issues = new List<GeometryValidationIssue>();
        foreach (var connection in Connections)
        {
            var from = Find(connection.FromComponentId);
            var to = Find(connection.ToComponentId);
            if (from is null || to is null)
            {
                issues.Add(OrnamentIssues.Error("ornament.connection.orphan",
                    "A connection references a component that no longer exists."));
                continue;
            }
            var fromPoint = from.FindAttachment(connection.FromAttachment);
            var toPoint = to.FindAttachment(connection.ToAttachment);
            if (fromPoint is null || toPoint is null)
            {
                issues.Add(OrnamentIssues.Error("ornament.connection.attachment_lost",
                    $"A connection to '{from.DisplayName}' or '{to.DisplayName}' lost its attachment point."));
                continue;
            }
            if (!fromPoint.CanJoin(toPoint))
                issues.Add(OrnamentIssues.Error("ornament.connection.open",
                    $"The join between '{fromPoint.Name}' and '{toPoint.Name}' has opened: " +
                    $"{fromPoint.DistanceTo(toPoint):0.000} mm apart."));
        }
        return issues.AsReadOnly();
    }

    /// <summary>Components that hold a gemstone but have no phase 08 setting, and vice versa.</summary>
    public IReadOnlyList<GeometryValidationIssue> ValidateStoneLinks()
    {
        var issues = new List<GeometryValidationIssue>();
        foreach (var component in Components)
        {
            if (component.GemstoneId is not null && component.SettingId is null)
                issues.Add(OrnamentIssues.Warning("ornament.stone.unseated",
                    $"'{component.DisplayName}' links gemstone {component.GemstoneId} but no setting seats it."));
            if (component.SettingId is not null && component.GemstoneId is null)
                issues.Add(OrnamentIssues.Warning("ornament.stone.stoneless",
                    $"'{component.DisplayName}' links setting {component.SettingId} but no gemstone."));
        }
        return issues.AsReadOnly();
    }

    /// <summary>Left/right members that are meant to be a pair but do not match in count or role.</summary>
    public IReadOnlyList<GeometryValidationIssue> ValidatePair()
    {
        var issues = new List<GeometryValidationIssue>();
        if (Category != OrnamentCategory.Earring) return issues.AsReadOnly();
        var left = OnSide(OrnamentSide.Left);
        var right = OnSide(OrnamentSide.Right);
        if (left.Count == 0 && right.Count == 0) return issues.AsReadOnly();
        if (left.Count != right.Count)
            issues.Add(OrnamentIssues.Error("ornament.pair.count",
                $"The earring pair is asymmetric: {left.Count} left component(s) and {right.Count} right component(s)."));
        foreach (var role in left.Select(c => c.Role).Distinct())
        {
            var leftCount = left.Count(c => c.Role == role);
            var rightCount = right.Count(c => c.Role == role);
            if (leftCount != rightCount)
                issues.Add(OrnamentIssues.Error("ornament.pair.role",
                    $"The pair has {leftCount} left and {rightCount} right component(s) with role {role}."));
        }
        return issues.AsReadOnly();
    }

    /// <summary>Records an operation in the bounded history. Called by the manager, not by callers.</summary>
    internal void RecordOperation(string kind, string description)
    {
        if (_history.Count >= MaximumHistory) _history.RemoveAt(0);
        _history.Add(new OrnamentOperation(_history.Count == 0 ? 1 : _history[_history.Count - 1].Sequence + 1,
            kind, description, DateTimeOffset.UtcNow));
    }

    internal void SeedHistory(IEnumerable<OrnamentOperation> operations)
    {
        _history.Clear();
        foreach (var operation in operations)
        {
            if (_history.Count >= MaximumHistory) _history.RemoveAt(0);
            _history.Add(operation);
        }
    }

    private int IndexOf(string componentId)
    {
        for (var index = 0; index < Components.Count; index++)
            if (string.Equals(Components[index].ComponentId, componentId, StringComparison.Ordinal)) return index;
        return -1;
    }

    private OrnamentDesign With(IReadOnlyList<OrnamentComponent> components, IReadOnlyList<OrnamentConnection> connections, string description)
    {
        var next = new OrnamentDesign(DesignId, Name, Category, components, connections, Revision + 1, Notes);
        next._history.AddRange(_history);
        next.RecordOperation("design.changed", description);
        return next;
    }

    private static string ValidateId(string designId, string parameterName)
    {
        if (!OrnamentComponent.IsStableId(designId))
            throw new DomainValidationException("A design id must be a stable 32-hex or GUID identifier.", parameterName);
        return designId;
    }
}

/// <summary>One entry in a design's operation log.</summary>
public sealed record OrnamentOperation(long Sequence, string Kind, string Description, DateTimeOffset OccurredAt);
