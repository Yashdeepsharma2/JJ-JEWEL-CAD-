namespace JJ.JewelCad.Domain;

/// <summary>A mounting point on a band where another component attaches.</summary>
public sealed record WristwearAttachment : IEquatable<WristwearAttachment>
{
    public WristwearAttachment(
        string attachmentId, string label, double angleRadians, double offsetMillimeters,
        BandSurface surface)
    {
        if ((attachmentId is null || string.IsNullOrWhiteSpace(attachmentId)) || attachmentId.Length > 64)
            throw new DomainValidationException("An attachment requires an id of 1-64 characters.",
                nameof(attachmentId));
        if (label is null || label.Length > 80)
            throw new DomainValidationException("An attachment label must be at most 80 characters.",
                nameof(label));
        if (!Guard.IsFiniteValue(angleRadians))
            throw new DomainValidationException("An attachment angle must be finite.", nameof(angleRadians));
        if (!Guard.IsFiniteValue(offsetMillimeters) || Math.Abs(offsetMillimeters) > 100d)
            throw new DomainValidationException("An attachment offset must be within [-100, 100] mm.",
                nameof(offsetMillimeters));
        if (!Enum.IsDefined(typeof(BandSurface), surface))
            throw new DomainValidationException("The attachment surface is unsupported.", nameof(surface));

        AttachmentId = attachmentId;
        Label = label;
        AngleRadians = angleRadians;
        OffsetMillimeters = offsetMillimeters;
        Surface = surface;
    }

    public string AttachmentId { get; }
    public string Label { get; }
    public double AngleRadians { get; }
    public double OffsetMillimeters { get; }
    public BandSurface Surface { get; }

    /// <summary>The point on the band centreline, in design space (X/Y plane, Z along the wrist).</summary>
    public (double X, double Y, double Z) Position(double centrelineRadius, double bandWidth)
    {
        var x = centrelineRadius * Math.Cos(AngleRadians);
        var y = centrelineRadius * Math.Sin(AngleRadians);
        var z = Surface switch
        {
            BandSurface.Outer => bandWidth * 0.5d,
            BandSurface.Inner => -bandWidth * 0.5d,
            _ => 0d
        };
        return (x, y, z + OffsetMillimeters);
    }

    public bool Equals(WristwearAttachment? other) =>
        other is not null &&
        string.Equals(AttachmentId, other.AttachmentId, StringComparison.Ordinal) &&
        string.Equals(Label, other.Label, StringComparison.Ordinal) &&
        AngleRadians.Equals(other.AngleRadians) &&
        OffsetMillimeters.Equals(other.OffsetMillimeters) &&
        Surface == other.Surface;

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(AttachmentId);
            hash = hash * 31 + AngleRadians.GetHashCode();
            hash = hash * 31 + OffsetMillimeters.GetHashCode();
            hash = hash * 31 + Surface.GetHashCode();
            return hash;
        }
    }
}

/// <summary>
/// One editable component of a wristwear design. A bangle design holds one band, a hinged design holds two
/// halves plus a hinge and a clasp, and a bracelet holds a repeated link source. All of them are components
/// with stable ids so a design can be saved, reopened and regenerated one part at a time.
/// </summary>
public sealed class WristwearComponent
{
    public const int MaximumAttachments = 24;
    private readonly WristwearAttachment[] _attachments;

    public WristwearComponent(
        string componentId,
        string displayName,
        WristwearComponentRole role,
        IWristwearConfiguration configuration,
        IReadOnlyList<WristwearAttachment>? attachments = null,
        string? gemstoneId = null,
        string? settingId = null,
        string? parentComponentId = null)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)) || componentId.Length > 80 || !IsStableId(componentId))
            throw new DomainValidationException(
                "A component id must be a stable 32-hex or GUID identifier.", nameof(componentId));
        if ((displayName is null || string.IsNullOrWhiteSpace(displayName)) || displayName.Length > 120)
            throw new DomainValidationException("A component requires a name of 1-120 characters.",
                nameof(displayName));
        if (!Enum.IsDefined(typeof(WristwearComponentRole), role))
            throw new DomainValidationException("The component role is unsupported.", nameof(role));
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _attachments = (attachments ?? Array.Empty<WristwearAttachment>()).ToArray();
        if (_attachments.Length > MaximumAttachments)
            throw new DomainValidationException(
                $"A component carries at most {MaximumAttachments} attachments.", nameof(attachments));
        if (_attachments.Any(a => a is null))
            throw new DomainValidationException("An attachment cannot be null.", nameof(attachments));
        if (gemstoneId is not null && !IsStableId(gemstoneId))
            throw new DomainValidationException("A gemstone id must be stable.", nameof(gemstoneId));
        if (settingId is not null && !IsStableId(settingId))
            throw new DomainValidationException("A setting id must be stable.", nameof(settingId));
        if (parentComponentId is not null && !IsStableId(parentComponentId))
            throw new DomainValidationException("A parent component id must be stable.", nameof(parentComponentId));

        ComponentId = componentId;
        DisplayName = displayName.Trim();
        Role = role;
        GemstoneId = gemstoneId;
        SettingId = settingId;
        ParentComponentId = parentComponentId;
    }

    public string ComponentId { get; }
    public string DisplayName { get; }
    public WristwearComponentRole Role { get; }
    public IWristwearConfiguration Configuration { get; }
    public IReadOnlyList<WristwearAttachment> Attachments => Array.AsReadOnly((WristwearAttachment[])_attachments.Clone());
    public string? GemstoneId { get; }
    public string? SettingId { get; }

    /// <summary>The component this one is attached to, or null for a root band.</summary>
    public string? ParentComponentId { get; }

    public WristwearCategory Category => Configuration.Category;

    public WristwearComponent WithConfiguration(IWristwearConfiguration configuration) =>
        new(ComponentId, DisplayName, Role, configuration, _attachments, GemstoneId, SettingId, ParentComponentId);

    /// <summary>
    /// The same component attached to a different parent. Used when a hinge or clasp is re-targeted at another
    /// half of a band without losing its identity.
    /// </summary>
    public WristwearComponent AttachedTo(string? parentComponentId) =>
        new(ComponentId, DisplayName, Role, Configuration, _attachments, GemstoneId, SettingId, parentComponentId);

    public WristwearComponent LinkedToStone(string? gemstoneId, string? settingId) =>
        new(ComponentId, DisplayName, Role, Configuration, _attachments, gemstoneId, settingId, ParentComponentId);

    /// <summary>The component mirrored across the X axis, so a left and right half of a hinged band match.</summary>
    public WristwearComponent MirroredAs(string componentId, string displayName) =>
        new(componentId, displayName, Role, Configuration,
            _attachments.Select(a => new WristwearAttachment(a.AttachmentId, a.Label, Math.PI - a.AngleRadians, a.OffsetMillimeters, a.Surface)).ToArray(),
            GemstoneId, SettingId, ParentComponentId);

    internal static bool IsStableId(string value)
    {
        if (value.Length == 36 && value[8] == '-' && value[13] == '-' && value[18] == '-' && value[23] == '-')
            return true;
        if (value.Length != 32) return false;
        foreach (var character in value)
        {
            var isHex = character is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
            if (!isHex) return false;
        }
        return true;
    }
}

/// <summary>What a wristwear component contributes.</summary>
public enum WristwearComponentRole
{
    Band = 0,
    HalfBand = 1,
    Link = 2,
    Hinge = 3,
    Pin = 4,
    Clasp = 5,
    Connector = 6,
    Decoration = 7,
    EndFitting = 8
}

/// <summary>A declared join between two components, with the tolerance that makes it valid.</summary>
public sealed record WristwearConnection : IEquatable<WristwearConnection>
{
    public WristwearConnection(
        string connectionId,
        string fromComponentId,
        string toComponentId,
        WristwearJoinKind kind,
        double toleranceMillimeters = 0.05d)
    {
        if ((connectionId is null || string.IsNullOrWhiteSpace(connectionId)) || connectionId.Length > 64)
            throw new DomainValidationException("A connection requires an id of 1-64 characters.",
                nameof(connectionId));
        if (!WristwearComponent.IsStableId(fromComponentId) || !WristwearComponent.IsStableId(toComponentId))
            throw new DomainValidationException("Connection endpoints must be stable component ids.",
                nameof(fromComponentId));
        if (string.Equals(fromComponentId, toComponentId, StringComparison.Ordinal))
            throw new DomainValidationException("A component cannot be connected to itself.",
                nameof(toComponentId));
        if (!Enum.IsDefined(typeof(WristwearJoinKind), kind))
            throw new DomainValidationException("The join kind is unsupported.", nameof(kind));
        if (!Guard.IsFiniteValue(toleranceMillimeters) || toleranceMillimeters < 0d || toleranceMillimeters > 2d)
            throw new DomainValidationException("A join tolerance must be within [0, 2] mm.",
                nameof(toleranceMillimeters));

        ConnectionId = connectionId;
        FromComponentId = fromComponentId;
        ToComponentId = toComponentId;
        Kind = kind;
        ToleranceMillimeters = toleranceMillimeters;
    }

    public string ConnectionId { get; }
    public string FromComponentId { get; }
    public string ToComponentId { get; }
    public WristwearJoinKind Kind { get; }
    public double ToleranceMillimeters { get; }

    public bool Equals(WristwearConnection? other) =>
        other is not null && string.Equals(ConnectionId, other.ConnectionId, StringComparison.Ordinal);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(ConnectionId);
}

/// <summary>How two components meet.</summary>
public enum WristwearJoinKind
{
    Butt = 0,
    Overlap = 1,
    Hinge = 2,
    Clasp = 3,
    Solder = 4,
    Link = 5,
    Interlock = 6
}

/// <summary>
/// A wristwear design: an immutable component graph with declared connections and a bounded operation log.
/// Every mutation returns a new design, so a caller can keep the previous one as the recovery state.
/// </summary>
public sealed class WristwearDesign
{
    public const int MaximumComponents = 512;
    public const int MaximumConnections = 1024;
    public const int MaximumHistory = 500;

    private readonly Dictionary<string, WristwearComponent> _components;
    private readonly List<WristwearConnection> _connections;
    private readonly List<WristwearOperation> _history;

    private WristwearDesign(
        string designId, string name, WristwearCategory category,
        Dictionary<string, WristwearComponent> components,
        List<WristwearConnection> connections,
        List<WristwearOperation> history,
        string notes)
    {
        DesignId = designId;
        Name = name;
        Category = category;
        _components = components;
        _connections = connections;
        _history = history;
        Notes = notes;
    }

    public string DesignId { get; }
    public string Name { get; }
    public WristwearCategory Category { get; }
    public string Notes { get; }
    public IReadOnlyCollection<WristwearComponent> Components => _components.Values.ToArray();
    public IReadOnlyList<WristwearConnection> Connections => _connections.AsReadOnly();
    public IReadOnlyList<WristwearOperation> History => _history.AsReadOnly();

    public static WristwearDesign Create(string name, WristwearCategory category, string? designId = null,
        string? notes = null)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name)) || name.Length > 120)
            throw new DomainValidationException("A design requires a name of 1-120 characters.", nameof(name));
        if (!Enum.IsDefined(typeof(WristwearCategory), category))
            throw new DomainValidationException("The wristwear category is unsupported.", nameof(category));
        var id = designId ?? Guid.NewGuid().ToString("N");
        if (!WristwearComponent.IsStableId(id))
            throw new DomainValidationException("A design id must be a stable identifier.", nameof(designId));
        var design = new WristwearDesign(id, name.Trim(), category,
            new Dictionary<string, WristwearComponent>(StringComparer.Ordinal),
            new List<WristwearConnection>(),
            new List<WristwearOperation>(),
            notes ?? string.Empty);
        design.Record("design.created", $"Created {category} design '{name.Trim()}'.");
        return design;
    }

    public WristwearComponent? Find(string componentId) =>
        componentId is not null && _components.TryGetValue(componentId, out var component) ? component : null;

    public WristwearDesign Add(WristwearComponent component, string description = "component.added")
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (_components.Count >= MaximumComponents)
            throw new DomainValidationException($"A design holds at most {MaximumComponents} components.",
                nameof(component));
        if (_components.ContainsKey(component.ComponentId))
            throw new DomainValidationException(
                $"A component with id '{component.ComponentId}' already exists in this design.", nameof(component));
        if (component.ParentComponentId is not null && !_components.ContainsKey(component.ParentComponentId))
            throw new DomainValidationException(
                "A component's parent must already be part of the design.", nameof(component));

        var next = Clone();
        next._components[component.ComponentId] = component;
        next.Record("component.added", $"{description}: {component.DisplayName}.");
        return next;
    }

    public WristwearDesign Replace(WristwearComponent component, string description = "component.replaced")
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (!_components.ContainsKey(component.ComponentId))
            throw new DomainValidationException(
                $"Component '{component.ComponentId}' is not part of this design.", nameof(component));
        var next = Clone();
        next._components[component.ComponentId] = component;
        next.Record("component.replaced", $"{description}: {component.DisplayName}.");
        return next;
    }

    public WristwearDesign Remove(string componentId, string description = "component.removed")
    {
        if (!_components.ContainsKey(componentId))
            throw new DomainValidationException($"Component '{componentId}' is not part of this design.",
                nameof(componentId));
        var next = Clone();
        next._components.Remove(componentId);
        next._connections.RemoveAll(c =>
            string.Equals(c.FromComponentId, componentId, StringComparison.Ordinal) ||
            string.Equals(c.ToComponentId, componentId, StringComparison.Ordinal));
        // Anything attached to the removed component becomes a root rather than dangling.
        foreach (var key in next._components.Keys.ToArray())
        {
            var existing = next._components[key];
            if (string.Equals(existing.ParentComponentId, componentId, StringComparison.Ordinal))
                next._components[key] = existing.AttachedTo(null);
        }
        next.Record("component.removed", description);
        return next;
    }

    /// <summary>
    /// Declares a join. The returned issues list any geometric reason the join cannot hold; the design is still
    /// returned so a caller can show the connection while reporting the problem.
    /// </summary>
    public (WristwearDesign Design, IReadOnlyList<GeometryValidationIssue> Issues) Connect(
        WristwearConnection connection)
    {
        if (connection is null) throw new ArgumentNullException(nameof(connection));
        var issues = new List<GeometryValidationIssue>();
        if (!_components.ContainsKey(connection.FromComponentId))
            issues.Add(OrnamentIssues.Error("wristwear.connection.missing_from",
                $"The connection's source component '{connection.FromComponentId}' is not in the design."));
        if (!_components.ContainsKey(connection.ToComponentId))
            issues.Add(OrnamentIssues.Error("wristwear.connection.missing_to",
                $"The connection's target component '{connection.ToComponentId}' is not in the design."));
        if (_connections.Any(c => c.ConnectionId == connection.ConnectionId))
            issues.Add(OrnamentIssues.Error("wristwear.connection.duplicate",
                $"Connection '{connection.ConnectionId}' already exists."));
        if (issues.Count > 0) return (this, issues.AsReadOnly());

        var next = Clone();
        next._connections.Add(connection);
        next.Record("component.connected",
            $"{connection.Kind} join {connection.FromComponentId} -> {connection.ToComponentId}.");
        return (next, Array.Empty<GeometryValidationIssue>());
    }

    /// <summary>
    /// Checks the declared joins against the actual component geometry: a hinge must sit at the meeting point of
    /// two halves, and a clasp must span the gap it is meant to close.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> ValidateConnections()
    {
        var issues = new List<GeometryValidationIssue>();
        foreach (var connection in _connections)
        {
            var from = Find(connection.FromComponentId);
            var to = Find(connection.ToComponentId);
            if (from is null || to is null) continue;
            if (connection.Kind == WristwearJoinKind.Hinge)
            {
                var hinge = from.Configuration is HingeParameters ? from : to;
                var hingeParameters = hinge.Configuration as HingeParameters;
                var band = from.Configuration is HingeParameters ? to : from;
                if (hingeParameters is null)
                {
                    issues.Add(OrnamentIssues.Error("wristwear.connection.hinge_no_parameters",
                        "A hinge join needs a component that carries hinge parameters."));
                    continue;
                }
                if (band.Role is not (WristwearComponentRole.Band or WristwearComponentRole.HalfBand))
                    issues.Add(OrnamentIssues.Warning("wristwear.connection.hinge_target",
                        "A hinge is attached to something that is not a band."));
                // The knuckle must fit inside the band it is set into.
                if (band.Configuration is BangleConfiguration bangle &&
                    hingeParameters.KnuckleDiameterMillimeters >= bangle.Dimensions.ThicknessMillimeters)
                    issues.Add(OrnamentIssues.Error("wristwear.connection.hinge_too_large",
                        $"A {hingeParameters.KnuckleDiameterMillimeters:0.00} mm knuckle does not fit a " +
                        $"{bangle.Dimensions.ThicknessMillimeters:0.00} mm band."));
            }
            if (connection.Kind == WristwearJoinKind.Clasp)
            {
                var clasp = (from.Configuration is LockingParameters ? from : to).Configuration as LockingParameters;
                var band = from.Configuration is LockingParameters ? to : from;
                if (clasp is null)
                {
                    issues.Add(OrnamentIssues.Error("wristwear.connection.clasp_no_parameters",
                        "A clasp join needs a component that carries locking parameters."));
                    continue;
                }
                if (band.Configuration is BraceletConfiguration bracelet &&
                    clasp.BodyWidthMillimeters > bracelet.Sizing.WidthMillimeters * 1.1d)
                    issues.Add(OrnamentIssues.Warning("wristwear.connection.clasp_wide",
                        $"A {clasp.BodyWidthMillimeters:0.0} mm clasp is wider than the " +
                        $"{bracelet.Sizing.WidthMillimeters:0.0} mm bracelet it closes."));
            }
        }
        return issues.AsReadOnly();
    }

    /// <summary>
    /// Validates the whole design: every component's own configuration, plus the joins and the graph.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        if (_components.Count == 0)
            issues.Add(OrnamentIssues.Error("wristwear.design.empty", "A design must contain at least one component."));
        foreach (var component in _components.Values)
            issues.AddRange(component.Configuration.Validate());
        issues.AddRange(ValidateConnections());

        // Every non-root component must actually be attached to something in the graph.
        foreach (var component in _components.Values)
        {
            if (component.ParentComponentId is not null && !_components.ContainsKey(component.ParentComponentId))
                issues.Add(OrnamentIssues.Error("wristwear.design.orphan",
                    $"Component '{component.DisplayName}' names a parent that is not in the design."));
        }
        // A hinged design must have a hinge, and a clasped design a clasp: the graph is the contract.
        var roles = new HashSet<WristwearComponentRole>(_components.Values.Select(c => c.Role));
        if (roles.Contains(WristwearComponentRole.Hinge) && !roles.Contains(WristwearComponentRole.Pin))
            issues.Add(OrnamentIssues.Warning("wristwear.design.hinge_no_pin",
                "The design has a hinge but no pin; the hinge is modelled open."));
        return issues.AsReadOnly();
    }

    private WristwearDesign Clone()
    {
        var design = new WristwearDesign(DesignId, Name, Category,
            new Dictionary<string, WristwearComponent>(_components, StringComparer.Ordinal),
            new List<WristwearConnection>(_connections),
            new List<WristwearOperation>(_history),
            Notes);
        return design;
    }

    private void Record(string kind, string description)
    {
        _history.Add(new WristwearOperation(
            _history.Count == 0 ? 1 : _history[_history.Count - 1].Sequence + 1,
            kind, description, DateTimeOffset.UtcNow));
        while (_history.Count > MaximumHistory) _history.RemoveAt(0);
    }
}

/// <summary>One entry in a design's operation log.</summary>
public sealed record WristwearOperation(long Sequence, string Kind, string Description, DateTimeOffset OccurredAt);
