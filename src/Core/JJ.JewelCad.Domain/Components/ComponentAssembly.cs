namespace JJ.JewelCad.Domain;

/// <summary>How one component is placed relative to its parent inside an assembly.</summary>
public sealed record ComponentPlacement(
    double OffsetXMillimeters,
    double OffsetYMillimeters,
    double OffsetZMillimeters,
    double RotationXRadians,
    double RotationYRadians,
    double RotationZRadians,
    double Scale = 1d)
{
    public static ComponentPlacement At(double x, double y, double z) => new(x, y, z, 0d, 0d, 0d);

    public static ComponentPlacement Origin { get; } = new(0d, 0d, 0d, 0d, 0d, 0d);

    public string? Validate()
    {
        if (!Finite(OffsetXMillimeters) || !Finite(OffsetYMillimeters) || !Finite(OffsetZMillimeters))
            return "A placement offset must be finite.";
        if (!Finite(RotationXRadians) || !Finite(RotationYRadians) || !Finite(RotationZRadians))
            return "A placement rotation must be finite.";
        if (!Finite(Scale) || Scale <= 0d)
            return "A placement scale must be finite and greater than zero.";
        // A scale far from 1 is almost always a units mistake (inches against millimetres), so it is refused rather
        // than baked into a design that then measures wrong.
        if (Scale is < 0.01d or > 100d)
            return $"A placement scale of {Scale:0.####} is outside the supported range [0.01, 100] and is most " +
                   "likely a unit error.";
        return null;
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>One placed component inside an assembly.</summary>
public sealed class AssemblyNode
{
    public AssemblyNode(
        string nodeId,
        JewelleryComponentDefinition component,
        ComponentPlacement placement,
        IEnumerable<AssemblyConnection>? connections = null,
        IReadOnlyDictionary<string, ParametricParameterValue>? parameterValues = null,
        string? parentNodeId = null)
    {
        NodeId = Guard.Required(nodeId, nameof(nodeId), 80);
        if (NodeId != NodeId.ToLowerInvariant() || NodeId.Any(character =>
                character is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.' or '_')))
            throw new DomainValidationException(
                "An assembly node id must be a lowercase slug.", nameof(nodeId));
        Component = component ?? throw new ArgumentNullException(nameof(component));
        Placement = placement ?? throw new ArgumentNullException(nameof(placement));
        var placementError = placement.Validate();
        if (placementError is not null) throw new DomainValidationException(placementError, nameof(placement));
        Connections = Array.AsReadOnly((connections ?? Array.Empty<AssemblyConnection>()).ToArray());
        ParameterValues = parameterValues is null
            ? null
            : new System.Collections.ObjectModel.ReadOnlyDictionary<string, ParametricParameterValue>(
                parameterValues.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        ParentNodeId = (parentNodeId is null || string.IsNullOrWhiteSpace(parentNodeId)) ? null : parentNodeId.Trim().ToLowerInvariant();
        if (ParentNodeId is not null && string.Equals(ParentNodeId, NodeId, StringComparison.Ordinal))
            throw new DomainValidationException("A node cannot be its own parent.", nameof(parentNodeId));
    }

    public string NodeId { get; }

    public JewelleryComponentDefinition Component { get; }

    public ComponentPlacement Placement { get; }

    /// <summary>Connections from this node's anchors to other nodes' anchors. Only the owning node lists them.</summary>
    public IReadOnlyList<AssemblyConnection> Connections { get; }

    /// <summary>Edited parameter values, or null to use the component's defaults.</summary>
    public IReadOnlyDictionary<string, ParametricParameterValue>? ParameterValues { get; }

    public string? ParentNodeId { get; }

    /// <summary>The mesh for this node at its parameters, in local coordinates.</summary>
    public SettingMesh BuildLocalMesh() =>
        ParameterValues is null || !Component.IsParametric
            ? Component.BuildMesh()
            : Component.BuildAt(ParameterValues);

    public string ComponentId => Component.Metadata.ComponentId;
}

/// <summary>
/// A mating between two anchors on two nodes.
///
/// The connection records which anchor of which node meets which anchor of which node, and is declared once, on the
/// lower-id node, so an assembly cannot contain the same mating twice pointing in opposite directions.
/// </summary>
public sealed record AssemblyConnection(string ThisAnchor, string OtherNodeId, string OtherAnchor)
{
    public string? Validate()
    {
        if ((ThisAnchor is null || string.IsNullOrWhiteSpace(ThisAnchor))) return "A connection needs a local anchor.";
        if ((OtherNodeId is null || string.IsNullOrWhiteSpace(OtherNodeId))) return "A connection needs a target node.";
        if ((OtherAnchor is null || string.IsNullOrWhiteSpace(OtherAnchor))) return "A connection needs a target anchor.";
        return null;
    }
}

/// <summary>The outcome of validating an assembly.</summary>
public sealed record AssemblyValidationResult(
    IReadOnlyList<GeometryValidationIssue> Issues,
    int ConnectedNodeCount,
    int DisconnectedNodeCount,
    int CollisionCount)
{
    public bool IsValid => Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

    public int ErrorCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error);

    public int WarningCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Warning);
}

/// <summary>
/// A reusable assembly of placed components.
///
/// The assembly is validated rather than trusted, and it checks the three things that actually go wrong when a bench
/// assembles a piece:
///
///  * <b>Mating compatibility.</b> A pin may only meet a socket, a bail's eye may only meet a chain end. This is checked
///    against the anchors' declared kinds, so it is caught when the assembly is built rather than when it is inserted.
///  * <b>Disconnection.</b> Every node except the root must be reachable from the root through connections. A node that
///    floats free is reported by name, because "the assembly has a problem" is not actionable.
///  * <b>Collision.</b> Two nodes whose bounding boxes overlap by more than a tolerance are reported. This is a
///    bounding-box test, not a true interference test, and it is labelled as such: it produces false positives where
///    parts interlock deliberately (a bail through a link), so overlaps are warnings that can be acknowledged, while the
///    mating and disconnection checks are errors that cannot.
/// </summary>
public sealed class ComponentAssembly
{
    public const int MaximumNodes = 256;

    private readonly Dictionary<string, AssemblyNode> _nodes;

    public ComponentAssembly(
        string assemblyId,
        string name,
        IEnumerable<AssemblyNode> nodes,
        string? rootNodeId = null,
        string? description = null)
    {
        AssemblyId = Guard.Required(assemblyId, nameof(assemblyId), 80);
        if (AssemblyId != ComponentMetadataSlug(AssemblyId))
            throw new DomainValidationException(
                "An assembly id must be a lowercase slug.", nameof(assemblyId));
        Name = Guard.Required(name, nameof(name), 160);
        Description = (description is null || string.IsNullOrWhiteSpace(description)) ? null : Guard.Required(description, nameof(description), 2000);

        var list = nodes?.ToArray() ?? throw new ArgumentNullException(nameof(nodes));
        if (list.Length is < 1 or > MaximumNodes)
            throw new DomainValidationException($"An assembly has between 1 and {MaximumNodes} nodes.", nameof(nodes));
        _nodes = new Dictionary<string, AssemblyNode>(StringComparer.Ordinal);
        foreach (var node in list)
        {
            if (node is null) throw new DomainValidationException("An assembly cannot contain a null node.", nameof(nodes));
            if (_nodes.ContainsKey(node.NodeId))
                throw new DomainValidationException(
                    $"Assembly node id '{node.NodeId}' appears more than once.", nameof(nodes));
            _nodes.Add(node.NodeId, node);
        }

        RootNodeId = (rootNodeId is null || (rootNodeId is null || string.IsNullOrWhiteSpace(rootNodeId)))
            ? list[0].NodeId
            : rootNodeId.Trim().ToLowerInvariant();
        if (!_nodes.ContainsKey(RootNodeId))
            throw new DomainValidationException(
                $"The assembly root '{RootNodeId}' is not one of its nodes.", nameof(rootNodeId));

        // Parent references must resolve and must not form a cycle, or the assembly cannot be walked at all.
        foreach (var node in _nodes.Values)
        {
            if (node.ParentNodeId is { } parent && !_nodes.ContainsKey(parent))
                throw new DomainValidationException(
                    $"Node '{node.NodeId}' names parent '{parent}', which is not in the assembly.", nameof(nodes));
        }
        DetectCycle();
    }

    public string AssemblyId { get; }

    public string Name { get; }

    public string? Description { get; }

    public string RootNodeId { get; }

    public IReadOnlyCollection<AssemblyNode> Nodes => _nodes.Values.ToArray();

    public AssemblyNode? Node(string nodeId) =>
        nodeId is not null && _nodes.TryGetValue(nodeId.Trim().ToLowerInvariant(), out var node) ? node : null;

    /// <summary>Children of a node, in id order so a render and a test see the same sequence.</summary>
    public IReadOnlyList<AssemblyNode> ChildrenOf(string nodeId) =>
        _nodes.Values
            .Where(node => string.Equals(node.ParentNodeId, nodeId, StringComparison.Ordinal))
            .OrderBy(node => node.NodeId, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Nodes in depth-first order from the root. Used to place children after their parents.</summary>
    public IReadOnlyList<AssemblyNode> DepthFirst()
    {
        var order = new List<AssemblyNode>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        void Walk(string id)
        {
            if (!visited.Add(id)) return;
            var node = Node(id);
            if (node is null) return;
            order.Add(node);
            foreach (var child in ChildrenOf(id)) Walk(child.NodeId);
        }
        Walk(RootNodeId);
        return order;
    }

    /// <summary>The components this assembly needs. Drives the dependency check on delete.</summary>
    public IReadOnlyList<string> ComponentDependencies() =>
        _nodes.Values.Select(node => node.ComponentId).Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal).ToArray();

    /// <summary>
    /// Places every node's mesh in assembly coordinates, keyed by node id. The transform is applied to real vertices,
    /// so the result is what gets inserted and what the collision check measures.
    /// </summary>
    public IReadOnlyDictionary<string, SettingMesh> BuildPlacedMeshes()
    {
        var placed = new Dictionary<string, SettingMesh>(StringComparer.Ordinal);
        foreach (var node in _nodes.Values)
        {
            var local = node.BuildLocalMesh();
            var transformed = Transform(local, node.Placement);
            if (node.ParentNodeId is { } parentId)
            {
                // Apply the parent transform as well, so a nested placement is relative to its parent rather than to
                // the assembly origin. This is what makes nested assemblies compose.
                var parentChain = new List<ComponentPlacement>();
                var current = parentId;
                while (current is not null)
                {
                    var parent = Node(current);
                    if (parent is null) break;
                    parentChain.Add(parent.Placement);
                    current = parent.ParentNodeId;
                }
                foreach (var parentPlacement in parentChain)
                    transformed = Transform(transformed, parentPlacement);
            }
            placed[node.NodeId] = transformed;
        }
        return placed;
    }

    /// <summary>The assembly's overall bounding box over every placed node.</summary>
    public (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) Bounds()
    {
        var placed = BuildPlacedMeshes();
        var minX = double.MaxValue; var minY = double.MaxValue; var minZ = double.MaxValue;
        var maxX = double.MinValue; var maxY = double.MinValue; var maxZ = double.MinValue;
        foreach (var mesh in placed.Values)
        {
            var bounds = mesh.Bounds();
            minX = Math.Min(minX, bounds.MinX); minY = Math.Min(minY, bounds.MinY);
            minZ = Math.Min(minZ, bounds.MinZ);
            maxX = Math.Max(maxX, bounds.MaxX); maxY = Math.Max(maxY, bounds.MaxY);
            maxZ = Math.Max(maxZ, bounds.MaxZ);
        }
        return (minX, minY, minZ, maxX, maxY, maxZ);
    }

    /// <summary>
    /// Validates the assembly. Mating and disconnection are errors; bounding-box overlap is a warning, because
    /// deliberate interlock looks the same as a collision to a bounding-box test.
    /// </summary>
    public AssemblyValidationResult Validate(double collisionToleranceMillimeters = 0.05d)
    {
        var issues = new List<GeometryValidationIssue>();
        var placed = BuildPlacedMeshes();

        // 1. Connections must resolve and must be compatible.
        foreach (var node in _nodes.Values.OrderBy(node => node.NodeId, StringComparer.Ordinal))
        {
            foreach (var connection in node.Connections)
            {
                var connectionError = connection.Validate();
                if (connectionError is not null)
                {
                    issues.Add(new GeometryValidationIssue("assembly.connection.invalid",
                        Truncate($"{node.NodeId}: {connectionError}"), GeometryValidationSeverity.Error));
                    continue;
                }

                var other = Node(connection.OtherNodeId);
                if (other is null)
                {
                    issues.Add(new GeometryValidationIssue("assembly.connection.unknown_node",
                        Truncate($"{node.NodeId} connects to '{connection.OtherNodeId}', which is not in the assembly."),
                        GeometryValidationSeverity.Error));
                    continue;
                }

                if (node.Component.Anchor(connection.ThisAnchor) is null)
                {
                    issues.Add(new GeometryValidationIssue("assembly.connection.unknown_anchor",
                        Truncate($"Component '{node.ComponentId}' has no anchor '{connection.ThisAnchor}'."),
                        GeometryValidationSeverity.Error));
                    continue;
                }
                if (other.Component.Anchor(connection.OtherAnchor) is null)
                {
                    issues.Add(new GeometryValidationIssue("assembly.connection.unknown_anchor",
                        Truncate($"Component '{other.ComponentId}' has no anchor '{connection.OtherAnchor}'."),
                        GeometryValidationSeverity.Error));
                    continue;
                }

                if (!node.Component.CanMateAt(connection.ThisAnchor, other.Component, connection.OtherAnchor))
                {
                    var mine = node.Component.Anchor(connection.ThisAnchor)!.Kind;
                    var theirs = other.Component.Anchor(connection.OtherAnchor)!.Kind;
                    issues.Add(new GeometryValidationIssue("assembly.connection.incompatible",
                        Truncate($"{node.NodeId}.{connection.ThisAnchor} ({mine}) cannot mate with " +
                                 $"{other.NodeId}.{connection.OtherAnchor} ({theirs})."),
                        GeometryValidationSeverity.Error));
                }
            }
        }

        // 2. Every node must be reachable from the root.
        var reachable = new HashSet<string>(StringComparer.Ordinal) { RootNodeId };
        var queue = new Queue<string>();
        queue.Enqueue(RootNodeId);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var node = Node(current);
            if (node is null) continue;
            foreach (var connection in node.Connections)
            {
                if (!_nodes.ContainsKey(connection.OtherNodeId)) continue;
                if (reachable.Add(connection.OtherNodeId)) queue.Enqueue(connection.OtherNodeId);
            }
            // A connection declared on the other node counts too; connections are undirected for reachability.
            foreach (var other in _nodes.Values)
            {
                if (!string.Equals(other.ParentNodeId, current, StringComparison.Ordinal) &&
                    !other.Connections.Any(connection =>
                        string.Equals(connection.OtherNodeId, current, StringComparison.Ordinal))) continue;
                if (reachable.Add(other.NodeId)) queue.Enqueue(other.NodeId);
            }
        }

        var disconnected = _nodes.Keys.Where(id => !reachable.Contains(id))
            .OrderBy(id => id, StringComparer.Ordinal).ToArray();
        foreach (var id in disconnected)
            issues.Add(new GeometryValidationIssue("assembly.node.disconnected",
                Truncate($"Node '{id}' is not connected to the root '{RootNodeId}'."),
                GeometryValidationSeverity.Error));

        // 3. Bounding-box overlap is reported, not treated as failure.
        var collisions = 0;
        var ids = placed.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        for (var first = 0; first < ids.Length; first++)
        for (var second = first + 1; second < ids.Length; second++)
        {
            var a = placed[ids[first]].Bounds();
            var b = placed[ids[second]].Bounds();
            var overlap = Math.Min(
                Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX),
                Math.Min(
                    Math.Min(a.MaxY, b.MaxY) - Math.Max(a.MinY, b.MinY),
                    Math.Min(a.MaxZ, b.MaxZ) - Math.Max(a.MinZ, b.MinZ)));
            if (overlap <= collisionToleranceMillimeters) continue;
            collisions++;
            issues.Add(new GeometryValidationIssue("assembly.node.bbox_overlap",
                Truncate($"'{ids[first]}' and '{ids[second]}' bounding boxes overlap by {overlap:0.##} mm. " +
                         "This is a bounding-box test: a deliberate interlock looks the same, so check before moving."),
                GeometryValidationSeverity.Warning));
        }

        return new AssemblyValidationResult(issues.AsReadOnly(), reachable.Count, disconnected.Length, collisions);
    }

    /// <summary>Applies a placement to a mesh: scale, then rotate about Y, X and Z, then translate.</summary>
    private static SettingMesh Transform(SettingMesh mesh, ComponentPlacement placement)
    {
        var vertices = new List<SettingMesh.Vertex>(mesh.Vertices.Count);
        var cosX = Math.Cos(placement.RotationXRadians); var sinX = Math.Sin(placement.RotationXRadians);
        var cosY = Math.Cos(placement.RotationYRadians); var sinY = Math.Sin(placement.RotationYRadians);
        var cosZ = Math.Cos(placement.RotationZRadians); var sinZ = Math.Sin(placement.RotationZRadians);
        var scale = placement.Scale;

        foreach (var vertex in mesh.Vertices)
        {
            var x = vertex.X * scale;
            var y = vertex.Y * scale;
            var z = vertex.Z * scale;

            // X rotation.
            var y1 = y * cosX - z * sinX;
            var z1 = y * sinX + z * cosX;
            // Y rotation.
            var x2 = x * cosY + z1 * sinY;
            var z2 = -x * sinY + z1 * cosY;
            // Z rotation.
            var x3 = x2 * cosZ - y1 * sinZ;
            var y3 = x2 * sinZ + y1 * cosZ;

            vertices.Add(new SettingMesh.Vertex(
                x3 + placement.OffsetXMillimeters,
                y3 + placement.OffsetYMillimeters,
                z2 + placement.OffsetZMillimeters));
        }

        // A rigid transform can mirror the winding if the scale is negative, but scale is validated positive, so the
        // triangle order is preserved and the mesh stays outward-wound.
        return new SettingMesh(vertices, mesh.TriangleIndices.ToList());
    }

    private void DetectCycle()
    {
        foreach (var node in _nodes.Values)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { node.NodeId };
            var current = node.ParentNodeId;
            while (current is not null)
            {
                if (!seen.Add(current))
                    throw new DomainValidationException(
                        $"Node '{node.NodeId}' is part of a parent cycle, so the assembly cannot be walked.",
                        nameof(node));
                current = Node(current)?.ParentNodeId;
            }
        }
    }

    private static string ComponentMetadataSlug(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var character in text) builder.Append(char.ToLowerInvariant(character));
        return builder.ToString();
    }

    private static string Truncate(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";
}
