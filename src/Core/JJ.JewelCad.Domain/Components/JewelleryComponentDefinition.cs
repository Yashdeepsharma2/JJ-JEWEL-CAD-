using System.Collections.ObjectModel;

namespace JJ.JewelCad.Domain;

/// <summary>
/// A dimension a component reports about itself, for display and for search.
///
/// This is deliberately not a free-form string map. A dimension has a name, a millimetre value and a role, so the
/// library can filter on "fits a 18.5 mm finger" or "under 8 mm wide" without parsing prose, and the UI can label it
/// without guessing which number is the length.
/// </summary>
public sealed record ComponentDimension(string Name, double Millimeters, ComponentDimensionRole Role)
{
    public double Centimeters => Millimeters / 10d;

    public double Inches => Millimeters / 25.4d;
}

/// <summary>The role a dimension plays, so a caller can find the one it needs without matching on its name.</summary>
public enum ComponentDimensionRole
{
    /// <summary>Overall size; the diameter of a round part or the longest side of a rectangular one.</summary>
    Overall = 0,

    Length = 1,
    Width = 2,
    Height = 3,
    Depth = 4,
    InnerDiameter = 5,
    OuterDiameter = 6,
    Thickness = 7,
    WireDiameter = 8,
    StoneDiameter = 9,
    Gauge = 10
}

/// <summary>
/// One attachment point on a component, expressed in the component's own local coordinates.
///
/// The convention is fixed and small on purpose: an attachment point has a position and an outward axis, both in
/// millimetres, plus a kind that says what may mate with it. Assemblies are then built by matching kinds and aligning
/// axes, which is testable; a system that permitted arbitrary mating would not be.
/// </summary>
public sealed record ComponentAnchor(
    string Name,
    ComponentAnchorKind Kind,
    double XMillimeters,
    double YMillimeters,
    double ZMillimeters,
    double AxisX,
    double AxisY,
    double AxisZ)
{
    /// <summary>An anchor pointing along +Z at a point, which is the common case for a post or a prong seat.</summary>
    public static ComponentAnchor AlongZ(string name, ComponentAnchorKind kind, double x, double y, double z) =>
        new(name, kind, x, y, z, 0d, 0d, 1d);

    /// <summary>True when the axis has a usable length. A zero axis cannot be aligned against, so it is refused at build time.</summary>
    public bool HasAxis =>
        Math.Abs(AxisX) + Math.Abs(AxisY) + Math.Abs(AxisZ) > 1e-9d;

    public double AxisLength => Math.Sqrt(AxisX * AxisX + AxisY * AxisY + AxisZ * AxisZ);

    public string? Validate()
    {
        if ((Name is null || string.IsNullOrWhiteSpace(Name))) return "An anchor needs a name.";
        if (!Enum.IsDefined(typeof(ComponentAnchorKind), Kind)) return $"Anchor '{Name}' has an unsupported kind.";
        if (!IsFinite(XMillimeters) || !IsFinite(YMillimeters) || !IsFinite(ZMillimeters))
            return $"Anchor '{Name}' has a non-finite position.";
        if (!IsFinite(AxisX) || !IsFinite(AxisY) || !IsFinite(AxisZ))
            return $"Anchor '{Name}' has a non-finite axis.";
        if (!HasAxis) return $"Anchor '{Name}' has a zero axis, so nothing can be aligned to it.";
        return null;
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>
/// What an attachment point is for. Mating rules are expressed as which kinds may pair, so the assembly validator can
/// refuse a bail on a stone seat rather than discovering the mistake after insertion.
/// </summary>
public enum ComponentAnchorKind
{
    /// <summary>Anything may mate here. Used by a general-purpose plate or a decorative mount.</summary>
    Universal = 0,

    /// <summary>A drilled hole that accepts a pin or a post.</summary>
    PinSocket = 1,

    /// <summary>The pin or post that goes into a <see cref="PinSocket"/>.</summary>
    Pin = 2,

    /// <summary>The seat a stone or a setting sits in.</summary>
    StoneSeat = 3,

    /// <summary>The underside that fits against a shank or a gallery.</summary>
    Base = 4,

    /// <summary>A loop or eye that a link or a jump ring passes through.</summary>
    Eye = 5,

    /// <summary>A spring or fixed catch that grips a post.</summary>
    Catch = 6,

    /// <summary>A hinge knuckle that receives a pin.</summary>
    Hinge = 7,

    /// <summary>An end that terminates a chain, ready to take a clasp.</summary>
    ChainEnd = 8,

    /// <summary>The surface a component is intended to be glued or soldered against.</summary>
    MountingFace = 9
}

/// <summary>
/// A complete, validated library component: metadata, real geometry, dimensions, anchors and an optional parameter
/// schema.
///
/// Construction validates everything, and it validates in a particular order so that the error messages are useful:
/// metadata first, then the mesh (which is where "this component has no real geometry" is caught), then dimensions,
/// then anchors, then parameters. A component that fails any check is never created, so nothing downstream has to
/// defend against a half-built definition.
///
/// The mesh is stored as a builder rather than as triangles. That matters for a parametric component: a component
/// whose mesh is already triangulated cannot change size without being rebuilt, and a library where "edit parameters"
/// re-triangulates a stale mesh is the fiction this phase forbids. <see cref="BuildMesh"/> runs the real builder, so an
/// inserted component and its preview come from the same code path.
/// </summary>
public sealed class JewelleryComponentDefinition
{
    public const int MaximumDimensions = 32;
    public const int MaximumAnchors = 32;

    private readonly ComponentDimension[] _dimensions;
    private readonly ComponentAnchor[] _anchors;
    private readonly ParametricParameterDefinition[] _parameters;
    private readonly Func<SettingMesh> _build;
    private readonly Func<IReadOnlyDictionary<string, ParametricParameterValue>, SettingMesh>? _buildAt;

    public JewelleryComponentDefinition(
        ComponentMetadata metadata,
        Func<SettingMesh> build,
        IEnumerable<ComponentDimension>? dimensions = null,
        IEnumerable<ComponentAnchor>? anchors = null,
        IEnumerable<ParametricParameterDefinition>? parameters = null,
        IReadOnlyDictionary<string, ParametricParameterValue>? defaultValues = null,
        IEnumerable<string>? dependencies = null,
        string? assemblySummary = null,
        Func<IReadOnlyDictionary<string, ParametricParameterValue>, SettingMesh>? buildAt = null)
    {
        Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _build = build ?? throw new ArgumentNullException(nameof(build));
        _buildAt = buildAt;

        _dimensions = (dimensions ?? Array.Empty<ComponentDimension>()).ToArray();
        if (_dimensions.Length > MaximumDimensions)
            throw new DomainValidationException(
                $"A component may declare at most {MaximumDimensions} dimensions.", nameof(dimensions));
        if (_dimensions.Any(dimension =>
                dimension is null || (dimension.Name is null || string.IsNullOrWhiteSpace(dimension.Name)) ||
                double.IsNaN(dimension.Millimeters) || double.IsInfinity(dimension.Millimeters) ||
                !Enum.IsDefined(typeof(ComponentDimensionRole), dimension.Role)))
            throw new DomainValidationException("A component dimension is invalid.", nameof(dimensions));
        if (_dimensions.Select(dimension => dimension.Name).Distinct(StringComparer.Ordinal).Count() != _dimensions.Length)
            throw new DomainValidationException("Component dimension names must be unique.", nameof(dimensions));

        _anchors = (anchors ?? Array.Empty<ComponentAnchor>()).ToArray();
        if (_anchors.Length > MaximumAnchors)
            throw new DomainValidationException(
                $"A component may declare at most {MaximumAnchors} anchors.", nameof(anchors));
        foreach (var anchor in _anchors)
        {
            var anchorError = anchor?.Validate();
            if (anchorError is not null)
                throw new DomainValidationException(anchorError, nameof(anchors));
        }
        if (_anchors.Select(anchor => anchor.Name).Distinct(StringComparer.Ordinal).Count() != _anchors.Length)
            throw new DomainValidationException("Component anchor names must be unique.", nameof(anchors));

        _parameters = (parameters ?? Array.Empty<ParametricParameterDefinition>()).ToArray();
        if (_parameters.Length > 0 && metadata.Kind is ComponentKind.StaticGeometry or ComponentKind.LinkedReference)
            throw new DomainValidationException(
                $"A {metadata.Kind} component cannot declare parameters; its kind says it does not vary.",
                nameof(parameters));
        if (_parameters.Length == 0 && metadata.Kind is ComponentKind.Parametric or ComponentKind.Template)
            throw new DomainValidationException(
                $"A {metadata.Kind} component must declare at least one editable parameter.",
                nameof(parameters));
        if (_parameters.Select(parameter => parameter.Name).Distinct(StringComparer.Ordinal).Count() != _parameters.Length)
            throw new DomainValidationException("Parameter names must be unique.", nameof(parameters));

        DefaultValues = defaultValues is null
            ? null
            : new ReadOnlyDictionary<string, ParametricParameterValue>(
                defaultValues.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));

        Dependencies = (dependencies ?? Array.Empty<string>())
            .Where(id => !(id is null || string.IsNullOrWhiteSpace(id)))
            .Select(id => id.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (Dependencies.Any(id => string.Equals(id, metadata.ComponentId, StringComparison.Ordinal)))
            throw new DomainValidationException(
                "A component cannot depend on itself.", nameof(dependencies));
        AssemblySummary = (assemblySummary is null || string.IsNullOrWhiteSpace(assemblySummary))
            ? null
            : Guard.Required(assemblySummary, nameof(assemblySummary), 2000);

        // Build once here so that "this component is real geometry" is proven before it can be catalogued or inserted.
        // A builder that throws is a broken component, and it must fail at registration rather than at insertion time,
        // when the user has already committed to using it.
        var mesh = _build();
        if (mesh is null)
            throw new DomainValidationException("The component builder returned no geometry.", nameof(build));
        if (!mesh.IsClosedManifold())
            throw new DomainValidationException(
                $"Component '{metadata.ComponentId}' builds geometry that is not a closed manifold.",
                nameof(build));
        if (!mesh.HasNoDegenerateTriangles())
            throw new DomainValidationException(
                $"Component '{metadata.ComponentId}' builds degenerate triangles.", nameof(build));
        if (Math.Abs(mesh.SignedVolumeCubicMillimeters()) < 1e-9d)
            throw new DomainValidationException(
                $"Component '{metadata.ComponentId}' builds zero volume, so it is not a solid.",
                nameof(build));

        InitialVolumeCubicMillimeters = mesh.VolumeCubicMillimeters();
        InitialTriangleCount = mesh.TriangleCount;
        var bounds = mesh.Bounds();
        InitialBounds = bounds;
    }

    public ComponentMetadata Metadata { get; }

    /// <summary>Ids of other components this one is built from. Used to refuse a delete that would orphan an assembly.</summary>
    public IReadOnlyList<string> Dependencies { get; }

    public IReadOnlyList<ComponentDimension> Dimensions => Array.AsReadOnly((ComponentDimension[])_dimensions.Clone());

    public IReadOnlyList<ComponentAnchor> Anchors => Array.AsReadOnly((ComponentAnchor[])_anchors.Clone());

    /// <summary>Empty for a static component. Non-empty exactly when the metadata says the component is parametric.</summary>
    public IReadOnlyList<ParametricParameterDefinition> Parameters =>
        Array.AsReadOnly((ParametricParameterDefinition[])_parameters.Clone());

    public IReadOnlyDictionary<string, ParametricParameterValue>? DefaultValues { get; }

    public string? AssemblySummary { get; }

    /// <summary>Volume measured when the definition was registered. A later divergence is a real signal, not noise.</summary>
    public double InitialVolumeCubicMillimeters { get; }

    public int InitialTriangleCount { get; }

    public (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) InitialBounds { get; }

    /// <summary>True when the UI may offer parameter editing for this component.</summary>
    public bool IsParametric => _parameters.Length > 0;

    /// <summary>
    /// Builds the component's geometry. Safe to call repeatedly: the builder is required to be pure, and this member
    /// re-verifies the result so a mutable capture inside a builder cannot smuggle bad geometry into a document.
    /// </summary>
    public SettingMesh BuildMesh()
    {
        var mesh = _build()
                   ?? throw new InvalidOperationException(
                       $"Component '{Metadata.ComponentId}' returned no geometry on rebuild.");
        if (!mesh.IsClosedManifold() || !mesh.HasNoDegenerateTriangles())
            throw new InvalidOperationException(
                $"Component '{Metadata.ComponentId}' rebuilt geometry that is not a closed solid manifold.");
        return mesh;
    }

    /// <summary>
    /// Builds the component at supplied parameter values. This is what makes an edited parameter change the geometry
    /// rather than only the stored value.
    ///
    /// A static component has no editable path, so calling this is refused rather than silently returning the default
    /// mesh: a caller that believes it regenerated something must be told when it did not.
    /// </summary>
    public SettingMesh BuildAt(IReadOnlyDictionary<string, ParametricParameterValue> values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));
        if (_buildAt is null)
            throw new DomainValidationException(
                $"Component '{Metadata.ComponentId}' is {Metadata.Kind} and cannot be built at supplied values.",
                nameof(values));

        var mesh = _buildAt(values)
                   ?? throw new InvalidOperationException(
                       $"Component '{Metadata.ComponentId}' returned no geometry when built at supplied values.");
        if (!mesh.IsClosedManifold())
            throw new InvalidOperationException(
                $"Component '{Metadata.ComponentId}' built geometry that is not a closed manifold at these values.");
        if (!mesh.HasNoDegenerateTriangles())
            throw new InvalidOperationException(
                $"Component '{Metadata.ComponentId}' built degenerate triangles at these values.");
        if (Math.Abs(mesh.SignedVolumeCubicMillimeters()) < 1e-9d)
            throw new InvalidOperationException(
                $"Component '{Metadata.ComponentId}' built zero volume at these values.");
        return mesh;
    }

    /// <summary>A dimension by role, or null. Used by the UI so it never has to hard-code a parameter name.</summary>
    public ComponentDimension? Dimension(ComponentDimensionRole role) =>
        _dimensions.FirstOrDefault(dimension => dimension.Role == role);

    public ComponentAnchor? Anchor(string name) =>
        _anchors.FirstOrDefault(anchor => string.Equals(anchor.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// True when this component can mate to the other at the named anchors. The rule is intentionally simple and
    /// symmetric, and it is the single place mating compatibility is decided.
    /// </summary>
    public bool CanMateAt(string thisAnchor, JewelleryComponentDefinition other, string otherAnchor)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));
        var mine = Anchor(thisAnchor);
        var theirs = other.Anchor(otherAnchor);
        if (mine is null || theirs is null) return false;
        return AreCompatible(mine.Kind, theirs.Kind);
    }

    /// <summary>Which anchor kinds may pair. Universal mates with anything; the rest pair only with the kind that fits them.</summary>
    public static bool AreCompatible(ComponentAnchorKind first, ComponentAnchorKind second)
    {
        if (first == ComponentAnchorKind.Universal || second == ComponentAnchorKind.Universal) return true;
        return (first, second) switch
        {
            (ComponentAnchorKind.Pin, ComponentAnchorKind.PinSocket) => true,
            (ComponentAnchorKind.PinSocket, ComponentAnchorKind.Pin) => true,
            (ComponentAnchorKind.StoneSeat, ComponentAnchorKind.StoneSeat) => true,
            (ComponentAnchorKind.Base, ComponentAnchorKind.Base) => true,
            (ComponentAnchorKind.Base, ComponentAnchorKind.MountingFace) => true,
            (ComponentAnchorKind.MountingFace, ComponentAnchorKind.Base) => true,
            (ComponentAnchorKind.Eye, ComponentAnchorKind.Eye) => true,
            (ComponentAnchorKind.Eye, ComponentAnchorKind.ChainEnd) => true,
            (ComponentAnchorKind.ChainEnd, ComponentAnchorKind.Eye) => true,
            (ComponentAnchorKind.ChainEnd, ComponentAnchorKind.ChainEnd) => true,
            (ComponentAnchorKind.Catch, ComponentAnchorKind.Pin) => true,
            (ComponentAnchorKind.Pin, ComponentAnchorKind.Catch) => true,
            (ComponentAnchorKind.Hinge, ComponentAnchorKind.Hinge) => true,
            _ => false
        };
    }

    /// <summary>
    /// Validates the component for a specific purpose. <see cref="JewelleryComponentCatalog"/> calls this before it
    /// stores a component, and the insert path calls it before geometry is sent to Rhino, so the two can never drift.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        try
        {
            var mesh = BuildMesh();
            if (!mesh.IsClosedManifold())
                issues.Add(new GeometryValidationIssue("component.geometry.open",
                    $"'{Metadata.ComponentId}' is not a closed manifold.", GeometryValidationSeverity.Error));
            if (Math.Abs(mesh.SignedVolumeCubicMillimeters()) < 1e-9d)
                issues.Add(new GeometryValidationIssue("component.geometry.zero_volume",
                    $"'{Metadata.ComponentId}' has zero volume.", GeometryValidationSeverity.Error));
        }
        catch (DomainValidationException exception)
        {
            issues.Add(new GeometryValidationIssue("component.geometry.invalid", Shorten(exception.Message),
                GeometryValidationSeverity.Error));
        }

        foreach (var anchor in _anchors)
        {
            var anchorError = anchor.Validate();
            if (anchorError is not null)
                issues.Add(new GeometryValidationIssue("component.anchor.invalid", anchorError,
                    GeometryValidationSeverity.Error));
        }

        // A parametric component without anchors is legal, but an assembly placeholder with no anchors is not useful and
        // is worth a warning rather than silence.
        if (Metadata.Kind == ComponentKind.Assembly && _anchors.Length == 0)
            issues.Add(new GeometryValidationIssue("component.assembly.anchors_missing",
                $"Assembly '{Metadata.ComponentId}' declares no anchors, so nothing can be connected to it.",
                GeometryValidationSeverity.Warning));

        return issues.AsReadOnly();
    }

    /// <summary>
    /// A validation issue message is capped at 512 characters, and a validation pass must not throw while it is
    /// reporting that something else is wrong. Truncating keeps the report and keeps the original detail in the log.
    /// </summary>
    private static string Shorten(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";
}
