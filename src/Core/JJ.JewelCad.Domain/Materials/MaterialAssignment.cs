using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Materials;

/// <summary>
/// What a material assignment is attached to.
///
/// The three scopes exist because a piece of jewellery is designed and edited at three levels, and a material applied at one
/// level must not silently overrule another. Setting a whole assembly to rose gold and then setting one accent band to white
/// gold is a normal design decision; the system has to know which of the two wins and say so.
/// </summary>
public enum MaterialAssignmentScope
{
    /// <summary>One object in the document.</summary>
    Object = 0,

    /// <summary>One component, which may generate several objects.</summary>
    Component = 1,

    /// <summary>The whole assembly or design.</summary>
    Assembly = 2
}

/// <summary>
/// How a material reached an object, which decides whether the user can see and change it directly.
/// </summary>
public enum MaterialAssignmentSource
{
    /// <summary>Set directly on this scope by the user.</summary>
    Explicit = 0,

    /// <summary>Inherited from the component this object belongs to.</summary>
    FromComponent = 1,

    /// <summary>Inherited from the whole assembly.</summary>
    FromAssembly = 2
}

/// <summary>
/// One material assignment: an appearance bound to a scope.
///
/// <para>The appearance's <b>version</b> is recorded alongside its id. A design made when a preset was version 1 keeps that
/// appearance even after the preset is corrected to version 2, which is the same rule the manufacturing profiles and the
/// material catalogue already follow. Versioning everything except the thing users actually see would be an odd omission.</para>
/// </summary>
public sealed record MaterialAssignment
{
    public const int MaximumTargetIdLength = 160;

    private MaterialAssignment(
        string targetId,
        MaterialAssignmentScope scope,
        string appearanceId,
        int appearanceVersion,
        MaterialAssignmentSource source,
        string? note)
    {
        TargetId = targetId;
        Scope = scope;
        AppearanceId = appearanceId;
        AppearanceVersion = appearanceVersion;
        Source = source;
        Note = note;
    }

    /// <summary>The object id, component id, or assembly id this assignment applies to.</summary>
    public string TargetId { get; private init; }

    public MaterialAssignmentScope Scope { get; private init; }

    public string AppearanceId { get; private init; }

    public int AppearanceVersion { get; private init; }

    public MaterialAssignmentSource Source { get; private init; }

    /// <summary>Why this material was chosen, when the user gave a reason. Carried into the drawing's notes.</summary>
    public string? Note { get; private init; }

    public static MaterialAssignment Create(
        string targetId,
        MaterialAssignmentScope scope,
        string appearanceId,
        int appearanceVersion,
        MaterialAssignmentSource source = MaterialAssignmentSource.Explicit,
        string? note = null)
    {
        if (!Enum.IsDefined(typeof(MaterialAssignmentScope), scope))
            throw new DomainValidationException("The material assignment scope is unsupported.", nameof(scope));
        if (!Enum.IsDefined(typeof(MaterialAssignmentSource), source))
            throw new DomainValidationException("The material assignment source is unsupported.", nameof(source));

        if (appearanceVersion < 1)
            throw new DomainValidationException("An assigned appearance version must be at least 1.", nameof(appearanceVersion));

        return new MaterialAssignment(
            ValidationFinding.Require(targetId, nameof(targetId), MaximumTargetIdLength),
            scope,
            ValidationFinding.Require(appearanceId, nameof(appearanceId), MaterialAppearance.MaximumIdLength),
            appearanceVersion,
            source,
            ValidationFinding.Optional(note, 300, nameof(note)));
    }

    /// <summary>True when the user set this directly rather than inheriting it.</summary>
    public bool IsExplicit => Source == MaterialAssignmentSource.Explicit;

    public override string ToString() =>
        $"{Scope} '{TargetId}' → {AppearanceId}@v{AppearanceVersion} ({Source})";
}

/// <summary>
/// The result of resolving what an object should look like, including where the answer came from.
///
/// Returning the source rather than just the appearance is what lets the Material Editor show "inherited from assembly" instead
/// of pretending the user chose it, and lets an override be removed back to the inherited value.
/// </summary>
public sealed record ResolvedMaterial
{
    private ResolvedMaterial(MaterialAppearance appearance, MaterialAssignment assignment)
    {
        Appearance = appearance;
        Assignment = assignment;
    }

    public MaterialAppearance Appearance { get; private init; }

    public MaterialAssignment Assignment { get; private init; }

    /// <summary>Where the material came from.</summary>
    public MaterialAssignmentSource Source => Assignment.Source;

    /// <summary>Whether the user can remove this material to fall back to an inherited one.</summary>
    public bool CanRemove => Assignment.IsExplicit && Assignment.Scope != MaterialAssignmentScope.Assembly;

    internal static ResolvedMaterial From(MaterialAppearance appearance, MaterialAssignment assignment) =>
        new(appearance, assignment);
}

/// <summary>
/// The material assignments for one design, and the rules that resolve them.
///
/// <para><b>Precedence.</b> Object beats component beats assembly. That is the order the geometry is authored in: an object is
/// the most specific thing the user pointed at, and an assembly is the background default. Anything else would make it
/// impossible to have a two-tone piece.</para>
///
/// <para><b>Resolution never invents.</b> An object with no assignment at any level resolves to nothing, and the caller is told
/// so. Defaulting to a gold appearance would put a metal on a piece the user has not decided the metal for, and the price
/// estimate that follows would be for the wrong material.</para>
/// </summary>
public sealed class MaterialAssignmentSet
{
    public const int MaximumAssignments = 5000;

    private readonly Dictionary<(MaterialAssignmentScope Scope, string TargetId), MaterialAssignment> _assignments =
        new();

    private readonly Dictionary<MaterialAssignmentSource, int> _countBySource = new();

    public MaterialAssignmentSet(IEnumerable<MaterialAssignment>? assignments = null)
    {
        if (assignments is null) return;

        foreach (var assignment in assignments)
        {
            if (assignment is null) continue;
            if (_assignments.Count >= MaximumAssignments)
                throw new DomainValidationException(
                    $"A design holds at most {MaximumAssignments} material assignments.", nameof(assignments));

            _assignments[(assignment.Scope, assignment.TargetId)] = assignment;
            _countBySource.TryGetValue(assignment.Source, out var count);
            _countBySource[assignment.Source] = count + 1;
        }
    }

    public int Count => _assignments.Count;

    public IReadOnlyCollection<MaterialAssignment> All => _assignments.Values;

    /// <summary>
    /// Assigns a material, returning a new set.
    ///
    /// Immutable on purpose: a design's materials are part of its state, and mutating a shared set from two editors is how one
    /// user's change silently becomes another's.
    /// </summary>
    public MaterialAssignmentSet Assign(MaterialAssignment assignment)
    {
        if (assignment is null) throw new ArgumentNullException(nameof(assignment));

        var next = new Dictionary<(MaterialAssignmentScope, string), MaterialAssignment>(_assignments)
        {
            [(assignment.Scope, assignment.TargetId)] = assignment
        };

        return new MaterialAssignmentSet(next.Values);
    }

    /// <summary>
    /// Removes a direct assignment so the object falls back to whatever it inherits.
    ///
    /// Only an explicit assignment at object or component scope can be removed. Removing an assembly assignment would leave
    /// the whole design with nothing, which is a different action (clearing the design) and is not offered here.
    /// </summary>
    public (MaterialAssignmentSet Set, bool Removed, string? Reason) Remove(
        MaterialAssignmentScope scope,
        string targetId)
    {
        if (!_assignments.TryGetValue((scope, targetId), out var existing))
            return (this, false, $"Nothing is assigned to {scope} '{targetId}', so there is nothing to remove.");

        if (scope == MaterialAssignmentScope.Assembly)
            return (this, false,
                "An assembly-level material cannot be removed here. Clear the design's materials instead, which is a " +
                "different action with a different consequence.");

        var next = new Dictionary<(MaterialAssignmentScope, string), MaterialAssignment>(_assignments);
        next.Remove((scope, targetId));
        return (new MaterialAssignmentSet(next.Values), true, null);
    }

    /// <summary>The assignment recorded directly for a scope, or null.</summary>
    public MaterialAssignment? Direct(MaterialAssignmentScope scope, string targetId) =>
        _assignments.TryGetValue((scope, targetId), out var found) ? found : null;

    /// <summary>Assignments made directly by the user, in scope order.</summary>
    public IReadOnlyList<MaterialAssignment> Explicit() =>
        Array.AsReadOnly(_assignments.Values
            .Where(assignment => assignment.IsExplicit)
            .OrderBy(assignment => assignment.Scope)
            .ThenBy(assignment => assignment.TargetId, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    /// <summary>
    /// Resolves what an object looks like, given the component and assembly it belongs to.
    ///
    /// The lookups are tried most-specific first and the first hit wins, so the returned
    /// <see cref="ResolvedMaterial.Source"/> is accurate rather than assumed.
    /// </summary>
    public (ResolvedMaterial? Resolved, string? Error) Resolve(
        MaterialAppearanceCatalogue catalogue,
        string objectId,
        string? componentId = null,
        string? assemblyId = null)
    {
        if (catalogue is null) throw new ArgumentNullException(nameof(catalogue));

        // The candidate chain, most specific first. A null or blank id is simply not a candidate rather than being an error:
        // a loose object in a document genuinely has no component.
        var candidates = new List<(MaterialAssignmentScope Scope, string TargetId, MaterialAssignmentSource InheritedAs)>
        {
            (MaterialAssignmentScope.Object, objectId, MaterialAssignmentSource.Explicit)
        };

        if (!(componentId is null || string.IsNullOrWhiteSpace(componentId)))
            candidates.Add((MaterialAssignmentScope.Component, componentId!, MaterialAssignmentSource.FromComponent));

        if (!(assemblyId is null || string.IsNullOrWhiteSpace(assemblyId)))
            candidates.Add((MaterialAssignmentScope.Assembly, assemblyId!, MaterialAssignmentSource.FromAssembly));

        foreach (var candidate in candidates)
        {
            if (!_assignments.TryGetValue((candidate.Scope, candidate.TargetId), out var assignment)) continue;

            var (appearance, error) = catalogue.Resolve(assignment.AppearanceId, assignment.AppearanceVersion);
            if (appearance is null)
            {
                // A broken link is reported with the scope it broke at, because "this object has no material" and "the
                // assembly's material no longer exists" need different fixes.
                return (null, $"The material assigned to {candidate.Scope} '{candidate.TargetId}' " +
                              $"({assignment.AppearanceId}@v{assignment.AppearanceVersion}) could not be resolved: {error}");
            }

            // The assignment's own Source records how it was set. An object-level assignment is always explicit; a
            // component- or assembly-level one is reported as inherited when it reaches a farther-down object.
            var effective = assignment.Scope == MaterialAssignmentScope.Object
                ? assignment
                : MaterialAssignment.Create(assignment.TargetId, assignment.Scope, assignment.AppearanceId, assignment.AppearanceVersion, candidate.InheritedAs, assignment.Note);

            return (ResolvedMaterial.From(appearance, effective), null);
        }

        return (null,
            $"No material is assigned to object '{objectId}'" +
            ((componentId is null || string.IsNullOrWhiteSpace(componentId)) ? string.Empty : $", its component '{componentId}'") +
            ((assemblyId is null || string.IsNullOrWhiteSpace(assemblyId)) ? string.Empty : $", or the assembly '{assemblyId}'") +
            ". Nothing will be rendered with a default metal, because guessing the metal would put a price on the wrong one.");
    }

    /// <summary>
    /// Every appearance id this design references, with the versions used.
    ///
    /// Used by the compatibility check and by the bundle that travels with a design, so a design opened on another machine can
    /// say which materials it is missing rather than rendering them as untextured grey.
    /// </summary>
    public IReadOnlyList<(string AppearanceId, int Version)> ReferencedAppearances() =>
        Array.AsReadOnly(_assignments.Values
            .Select(assignment => (assignment.AppearanceId, assignment.AppearanceVersion))
            .Distinct()
            .OrderBy(pair => pair.AppearanceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(pair => pair.Item2)
            .ToArray());

    /// <summary>
    /// Checks whether every referenced appearance can be resolved in the supplied catalogue.
    ///
    /// Returns the problems rather than a bare boolean, because "this design needs a material you do not have" is only
    /// actionable if it says which.
    /// </summary>
    public IReadOnlyList<string> MissingFrom(MaterialAppearanceCatalogue catalogue)
    {
        if (catalogue is null) throw new ArgumentNullException(nameof(catalogue));

        var missing = new List<string>();
        foreach (var (appearanceId, version) in ReferencedAppearances())
        {
            if (catalogue.Resolve(appearanceId, version).Appearance is null)
                missing.Add($"{appearanceId}@v{version}");
        }

        return missing.AsReadOnly();
    }

    /// <summary>
    /// Re-points assignments from one appearance version to a newer one.
    ///
    /// This is a deliberate, explicit upgrade, never automatic: a design approved with version 1 should not change because the
    /// library published version 2 overnight.
    /// </summary>
    public (MaterialAssignmentSet Set, int Migrated) MigrateTo(
        string appearanceId,
        int fromVersion,
        int toVersion)
    {
        if (toVersion <= fromVersion)
            throw new DomainValidationException(
                "A migration must move to a later version.", nameof(toVersion));

        var migrated = 0;
        var next = new Dictionary<(MaterialAssignmentScope, string), MaterialAssignment>();

        foreach (var pair in _assignments)
        {
            var assignment = pair.Value;
            if (string.Equals(assignment.AppearanceId, appearanceId, StringComparison.OrdinalIgnoreCase)
                && assignment.AppearanceVersion == fromVersion)
            {
                next[pair.Key] = MaterialAssignment.Create(assignment.TargetId, assignment.Scope, assignment.AppearanceId, toVersion, assignment.Source, assignment.Note);
                migrated++;
            }
            else
            {
                next[pair.Key] = assignment;
            }
        }

        return (new MaterialAssignmentSet(next.Values), migrated);
    }
}
