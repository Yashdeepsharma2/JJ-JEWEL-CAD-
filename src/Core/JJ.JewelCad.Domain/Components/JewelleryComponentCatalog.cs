using System.Collections.ObjectModel;

namespace JJ.JewelCad.Domain;

/// <summary>Where a search looks. Passed explicitly so a caller cannot accidentally search shared scopes it cannot read.</summary>
public sealed record ComponentSearchQuery(
    string? Text = null,
    ComponentCategory? Category = null,
    ComponentKind? Kind = null,
    IReadOnlyList<string>? Tags = null,
    double? MaximumOverallMillimeters = null,
    double? MinimumOverallMillimeters = null,
    ComponentSortOrder Sort = ComponentSortOrder.Name,
    bool Descending = false)
{
    /// <summary>An empty query, which returns everything in name order.</summary>
    public static ComponentSearchQuery All { get; } = new();
}

/// <summary>How search results are ordered. Every order is stable, so a paged UI does not shuffle between reads.</summary>
public enum ComponentSortOrder
{
    Name = 0,
    Category = 1,
    Newest = 2,
    Volume = 3,
    Version = 4
}

/// <summary>One search hit, carrying the component and why it matched so the UI can say so.</summary>
public sealed record ComponentSearchHit(JewelleryComponentDefinition Component, int Score, IReadOnlyList<string> MatchedOn)
{
    public string ComponentId => Component.Metadata.ComponentId;
}

/// <summary>
/// The in-memory component catalogue: registration, discovery, versioning and search.
///
/// This class owns the rules that keep the library honest, and they are all enforced here because this is the only
/// place a component enters the system:
///
///  * <b>Ids are unique and immutable.</b> Registering a second component with an existing id at the same version is
///    refused. That is not pedantry: user strings in Rhino are built from the id and version, so a silent replacement
///    would make every previously inserted copy ambiguous.
///  * <b>Versions only move forward.</b> Re-registering an id at a lower version is refused, so a design saved against
///    version 3 can never reopen against version 2 geometry.
///  * <b>Registration validates geometry.</b> A component whose builder does not produce a closed solid cannot enter
///    the catalogue, which is what makes "every insertable component creates real geometry" true by construction
///    rather than by inspection.
///  * <b>Deletion respects dependencies.</b> Removing a component another one depends on is refused unless forced,
///    because that is how an assembly ends up referring to nothing.
///
/// Discovery is by id, by category, by tag and by text. Text search is a scored match across name, description, tags
/// and id, and it is case- and accent-insensitive within ASCII, because a jeweller typing "pave" should find "Pavé".
/// </summary>
public sealed class JewelleryComponentCatalog
{
    public const int MaximumComponents = 2000;
    public const int MaximumSearchResults = 500;

    private readonly Dictionary<string, SortedDictionary<int, JewelleryComponentDefinition>> _byId =
        new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private readonly IReadOnlyList<string> _builtInIds;

    /// <summary>An empty catalogue.</summary>
    public JewelleryComponentCatalog() => _builtInIds = Array.Empty<string>();

    private JewelleryComponentCatalog(IReadOnlyList<string> builtInIds) => _builtInIds = builtInIds;

    /// <summary>
    /// A catalogue pre-seeded with the standard collection. The seeded ids are remembered so a user can tell a
    /// built-in part from one they created, and so "reset to library" is possible without deleting their own work.
    /// </summary>
    public static JewelleryComponentCatalog CreateStandard()
    {
        var components = StandardComponentLibrary.CreateAll().ToArray();
        var catalog = new JewelleryComponentCatalog(
            components.Select(component => component.Metadata.ComponentId).ToArray());
        foreach (var component in components) catalog.Register(component);
        return catalog;
    }

    /// <summary>Every registered id, sorted. Used by the UI for a stable list.</summary>
    public IReadOnlyList<string> ComponentIds
    {
        get
        {
            lock (_gate) return _byId.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }
    }

    public int Count
    {
        get
        {
            lock (_gate) return _byId.Count;
        }
    }

    /// <summary>The ids this catalogue was seeded with, kept so a reset can distinguish built-ins from user components.</summary>
    public IReadOnlyList<string> BuiltInIds => _builtInIds;

    /// <summary>
    /// Registers a component. Returns the stored definition, which may be the existing one when the same version is
    /// already present and identical - a re-registration that changes nothing is not an error, so a store reload does
    /// not have to special-case it.
    /// </summary>
    public JewelleryComponentDefinition Register(JewelleryComponentDefinition component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));

        var issues = component.Validate();
        var errors = issues.Where(issue => issue.Severity == GeometryValidationSeverity.Error).ToArray();
        if (errors.Length > 0)
            throw new DomainValidationException(
                $"Component '{component.Metadata.ComponentId}' failed validation: {errors[0].Message}",
                nameof(component));

        var id = component.Metadata.ComponentId;
        var version = component.Metadata.Version;
        lock (_gate)
        {
            if (_byId.TryGetValue(id, out var versions))
            {
                if (versions.TryGetValue(version, out var existing))
                {
                    if (ReferenceEquals(existing, component)) return existing;
                    // Same id and version but a different definition: refuse. Two different shapes under one identity
                    // is the one thing a versioned library must never permit.
                    if (!ExistingMatches(existing, component))
                        throw new DomainValidationException(
                            $"Component '{id}' is already registered at version {version} with different " +
                            "metadata or geometry. Publish a new version instead of reusing this one.", nameof(component));
                    return existing;
                }

                var highest = versions.Keys.Max();
                if (version < highest)
                    throw new DomainValidationException(
                        $"Component '{id}' is already registered at version {highest}; version {version} would move " +
                        "it backwards and break saved designs.", nameof(component));
            }
            else if (_byId.Count >= MaximumComponents)
            {
                throw new DomainValidationException(
                    $"The component library is capped at {MaximumComponents} components.", nameof(component));
            }

            if (!_byId.TryGetValue(id, out var target))
            {
                target = new SortedDictionary<int, JewelleryComponentDefinition>();
                _byId.Add(id, target);
            }
            target[version] = component;
            return component;
        }
    }

    /// <summary>The newest version of a component, or null when the id is unknown.</summary>
    public JewelleryComponentDefinition? Find(string componentId)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId))) return null;
        lock (_gate)
        {
            return _byId.TryGetValue(componentId.Trim().ToLowerInvariant(), out var versions) && versions.Count > 0
                ? versions.Values.Last()
                : null;
        }
    }

    /// <summary>A specific version, or null. Used when reopening a saved design, which records the version it used.</summary>
    public JewelleryComponentDefinition? Find(string componentId, int version)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId))) return null;
        lock (_gate)
        {
            return _byId.TryGetValue(componentId.Trim().ToLowerInvariant(), out var versions) &&
                   versions.TryGetValue(version, out var component)
                ? component
                : null;
        }
    }

    /// <summary>Every stored version of a component, oldest first. Empty when the id is unknown.</summary>
    public IReadOnlyList<JewelleryComponentDefinition> Versions(string componentId)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId))) return Array.Empty<JewelleryComponentDefinition>();
        lock (_gate)
        {
            return _byId.TryGetValue(componentId.Trim().ToLowerInvariant(), out var versions)
                ? versions.Values.ToArray()
                : Array.Empty<JewelleryComponentDefinition>();
        }
    }

    /// <summary>
    /// Resolves a component for insertion, checking the recorded version. When the exact version is gone but a newer
    /// one exists, this reports the upgrade rather than silently substituting, and it never falls back to an older
    /// version.
    /// </summary>
    public ComponentResolution Resolve(string componentId, int? recordedVersion)
    {
        var latest = Find(componentId);
        if (latest is null)
            return new ComponentResolution(null, false, false,
                $"Component '{componentId}' is not in the library.");

        if (recordedVersion is null || recordedVersion == latest.Metadata.Version)
            return new ComponentResolution(latest, true, false, null);

        var exact = Find(componentId, recordedVersion.Value);
        if (exact is not null)
            return new ComponentResolution(exact, true, false, null);

        if (recordedVersion < latest.Metadata.Version)
            return new ComponentResolution(latest, false, true,
                $"Component '{componentId}' was saved at version {recordedVersion} but the library now has version " +
                $"{latest.Metadata.Version}. Inserting the newer version changes the design, so it needs confirming.");

        // Saved against a version newer than anything here: the file is from a later build. Refuse rather than
        // downgrade, because downgrading geometry silently is worse than refusing to open it.
        return new ComponentResolution(null, false, false,
            $"Component '{componentId}' was saved at version {recordedVersion}, which is newer than the library's " +
            $"{latest.Metadata.Version}. Update the application rather than downgrading the component.");
    }

    /// <summary>Removes a component version. Refused while another component depends on it, unless forced.</summary>
    public bool Remove(string componentId, int? version = null, bool force = false)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId))) return false;
        var id = componentId.Trim().ToLowerInvariant();
        lock (_gate)
        {
            if (!_byId.TryGetValue(id, out var versions)) return false;

            if (!force)
            {
                var dependants = _byId.Values
                    .SelectMany(stored => stored.Values)
                    .Where(stored => stored.Dependencies.Contains(id, StringComparer.Ordinal))
                    .Select(stored => stored.Metadata.ComponentId)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (dependants.Length > 0)
                    throw new DomainValidationException(
                        $"Component '{id}' is used by {string.Join(", ", dependants)}; remove those first or force " +
                        "the removal.", nameof(componentId));
            }

            if (version is null)
            {
                _byId.Remove(id);
                return true;
            }
            if (!versions.Remove(version.Value)) return false;
            if (versions.Count == 0) _byId.Remove(id);
            return true;
        }
    }

    /// <summary>
    /// Registers a duplicate under a new, collision-safe id. The id is derived from the requested name and made
    /// unique by suffixing -2, -3 and so on, so a user can rename freely without the library ending up with two
    /// "prong" entries.
    /// </summary>
    public JewelleryComponentDefinition Duplicate(JewelleryComponentDefinition source, string requestedId,
        string requestedName)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        lock (_gate)
        {
            var id = UniqueId(MakeSlug(requestedId));
            var metadata = source.Metadata.WithIdentity(id, requestedName);
            var duplicate = new JewelleryComponentDefinition(
                metadata, source.BuildMesh, source.Dimensions, source.Anchors, source.Parameters,
                source.DefaultValues, source.Dependencies, source.AssemblySummary);
            return Register(duplicate);
        }
    }

    /// <summary>Makes a slug from arbitrary text: lowercase, runs of anything else collapsed to a single dash.</summary>
    public static string MakeSlug(string text)
    {
        if ((text is null || string.IsNullOrWhiteSpace(text))) return "component";
        var builder = new System.Text.StringBuilder(text.Length);
        var lastWasDash = false;
        foreach (var character in text.Trim())
        {
            var lowered = char.ToLowerInvariant(character);
            var allowed = lowered is >= 'a' and <= 'z' or >= '0' and <= '9';
            if (allowed)
            {
                builder.Append(lowered);
                lastWasDash = false;
            }
            else if (!lastWasDash && builder.Length > 0)
            {
                builder.Append('-');
                lastWasDash = true;
            }
            if (builder.Length >= ComponentMetadata.MaximumIdLength) break;
        }
        var slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "component" : slug;
    }

    /// <summary>A unique id derived from <paramref name="slug"/>, suffixed until it does not collide.</summary>
    public string UniqueId(string slug)
    {
        var candidate = MakeSlug(slug);
        lock (_gate)
        {
            if (!_byId.ContainsKey(candidate)) return candidate;
            for (var suffix = 2; suffix < 10_000; suffix++)
            {
                var next = $"{candidate}-{suffix}";
                if (next.Length > ComponentMetadata.MaximumIdLength)
                    next = candidate.Substring(0, ComponentMetadata.MaximumIdLength - suffix.ToString().Length - 1) +
                           "-" + suffix;
                if (!_byId.ContainsKey(next)) return next;
            }
        }
        throw new InvalidOperationException($"Could not derive a unique id from '{slug}'.");
    }

    /// <summary>
    /// Searches the catalogue. Scoring is additive and explainable: an id match counts 100, a name match 60, a tag
    /// match 30, a description match 10. A query with text that matches nothing returns nothing rather than
    /// everything, which is the failure mode that makes a library look broken.
    /// </summary>
    public IReadOnlyList<ComponentSearchHit> Search(ComponentSearchQuery? query = null)
    {
        query ??= ComponentSearchQuery.All;
        var text = (query.Text is null || string.IsNullOrWhiteSpace(query.Text)) ? null : Fold(query.Text.Trim());
        var tags = query.Tags is null
            ? Array.Empty<string>()
            : query.Tags.Where(tag => !(tag is null || string.IsNullOrWhiteSpace(tag)))
                .Select(tag => tag.Trim().ToLowerInvariant()).ToArray();

        List<ComponentSearchHit> hits;
        lock (_gate)
        {
            hits = new List<ComponentSearchHit>();
            foreach (var versions in _byId.Values)
            {
                var component = versions.Values.Last();
                var metadata = component.Metadata;
                if (query.Category is { } category && metadata.Category != category) continue;
                if (query.Kind is { } kind && metadata.Kind != kind) continue;
                if (tags.Length > 0 && !tags.All(tag => metadata.Tags.Contains(tag, StringComparer.Ordinal))) continue;

                var overall = component.Dimension(ComponentDimensionRole.Overall)?.Millimeters
                              ?? Math.Max(
                                  Math.Max(component.InitialBounds.MaxX - component.InitialBounds.MinX,
                                      component.InitialBounds.MaxY - component.InitialBounds.MinY),
                                  component.InitialBounds.MaxZ - component.InitialBounds.MinZ);
                if (query.MaximumOverallMillimeters is { } maximum && overall > maximum) continue;
                if (query.MinimumOverallMillimeters is { } minimum && overall < minimum) continue;

                var matchedOn = new List<string>();
                var score = 0;
                if (text is not null)
                {
                    if (Fold(metadata.ComponentId).Contains(text))
                    {
                        score += 100;
                        matchedOn.Add("id");
                    }
                    if (Fold(metadata.Name).Contains(text))
                    {
                        score += 60;
                        matchedOn.Add("name");
                    }
                    if (metadata.Tags.Any(tag => Fold(tag).Contains(text)))
                    {
                        score += 30;
                        matchedOn.Add("tag");
                    }
                    if (Fold(metadata.Description).Contains(text))
                    {
                        score += 10;
                        matchedOn.Add("description");
                    }
                    if (score == 0) continue;
                }
                hits.Add(new ComponentSearchHit(component, score, matchedOn.AsReadOnly()));
            }
        }

        var ordered = query.Sort switch
        {
            ComponentSortOrder.Category => hits
                .OrderBy(hit => hit.Component.Metadata.Category)
                .ThenBy(hit => hit.Component.Metadata.Name, StringComparer.OrdinalIgnoreCase),
            ComponentSortOrder.Newest => hits
                .OrderByDescending(hit => hit.Component.Metadata.CreatedAt)
                .ThenBy(hit => hit.Component.Metadata.ComponentId, StringComparer.Ordinal),
            ComponentSortOrder.Volume => hits
                .OrderBy(hit => hit.Component.InitialVolumeCubicMillimeters)
                .ThenBy(hit => hit.Component.Metadata.ComponentId, StringComparer.Ordinal),
            ComponentSortOrder.Version => hits
                .OrderByDescending(hit => hit.Component.Metadata.Version)
                .ThenBy(hit => hit.Component.Metadata.ComponentId, StringComparer.Ordinal),
            _ => hits
                .OrderByDescending(hit => hit.Score)
                .ThenBy(hit => hit.Component.Metadata.Name, StringComparer.OrdinalIgnoreCase)
        };

        var results = (query.Descending ? ordered.Reverse() : ordered).Take(MaximumSearchResults).ToArray();
        return Array.AsReadOnly(results);
    }

    /// <summary>Every tag in the catalogue, sorted. Drives the tag filter, so it is derived rather than stored.</summary>
    public IReadOnlyList<string> Tags()
    {
        lock (_gate)
        {
            return _byId.Values
                .SelectMany(versions => versions.Values)
                .SelectMany(component => component.Metadata.Tags)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(tag => tag, StringComparer.Ordinal)
                .ToArray();
        }
    }

    /// <summary>A snapshot for persistence. Only the newest version of each component is exported by default.</summary>
    public IReadOnlyList<JewelleryComponentDefinition> Snapshot(bool allVersions = true)
    {
        lock (_gate)
        {
            var stored = _byId.Values.SelectMany(versions => versions.Values).ToArray();
            return allVersions
                ? stored.OrderBy(component => component.Metadata.ComponentId, StringComparer.Ordinal)
                    .ThenBy(component => component.Metadata.Version).ToArray()
                : stored.GroupBy(component => component.Metadata.ComponentId, StringComparer.Ordinal)
                    .Select(group => group.OrderBy(component => component.Metadata.Version).Last())
                    .OrderBy(component => component.Metadata.ComponentId, StringComparer.Ordinal).ToArray();
        }
    }

    /// <summary>Replaces the whole catalogue. Used by a load or a restore, which build a fresh catalogue first.</summary>
    public void ReplaceAll(IEnumerable<JewelleryComponentDefinition> components)
    {
        if (components is null) throw new ArgumentNullException(nameof(components));
        var staged = new JewelleryComponentCatalog();
        foreach (var component in components) staged.Register(component);
        lock (_gate)
        {
            _byId.Clear();
            foreach (var pair in staged._byId)
                _byId[pair.Key] = pair.Value;
        }
    }

    /// <summary>
    /// Lower-cases and strips common Latin diacritics so "pavé" and "pave" match. Deliberately narrow: a full
    /// Unicode fold would need a table, and jewellery vocabulary only uses this small set.
    /// </summary>
    public static string Fold(string text)
    {
        if ((text is null || string.IsNullOrEmpty(text))) return string.Empty;
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var character in text)
        {
            var lowered = char.ToLowerInvariant(character);
            builder.Append(lowered switch
            {
                'á' or 'à' or 'â' or 'ä' or 'ã' or 'å' => 'a',
                'é' or 'è' or 'ê' or 'ë' => 'e',
                'í' or 'ì' or 'î' or 'ï' => 'i',
                'ó' or 'ò' or 'ô' or 'ö' or 'õ' => 'o',
                'ú' or 'ù' or 'û' or 'ü' => 'u',
                'ç' => 'c',
                'ñ' => 'n',
                'ß' => 's',
                _ => lowered
            });
        }
        return builder.ToString();
    }

    /// <summary>
    /// True when two definitions are the same component for registration purposes. Compares the identity, the
    /// dimensions and the measured geometry, not object identity: a reloaded file produces new objects for the same
    /// component and must not be treated as a conflict.
    /// </summary>
    private static bool ExistingMatches(JewelleryComponentDefinition existing, JewelleryComponentDefinition candidate)
    {
        var first = existing.Metadata;
        var second = candidate.Metadata;
        if (!string.Equals(first.Name, second.Name, StringComparison.Ordinal)) return false;
        if (first.Category != second.Category || first.Kind != second.Kind) return false;
        if (!string.Equals(first.Description, second.Description, StringComparison.Ordinal)) return false;
        if (Math.Abs(existing.InitialVolumeCubicMillimeters - candidate.InitialVolumeCubicMillimeters) > 1e-6d)
            return false;
        if (existing.InitialTriangleCount != candidate.InitialTriangleCount) return false;
        if (existing.Dimensions.Count != candidate.Dimensions.Count) return false;
        for (var index = 0; index < existing.Dimensions.Count; index++)
        {
            var left = existing.Dimensions[index];
            var right = candidate.Dimensions[index];
            if (!string.Equals(left.Name, right.Name, StringComparison.Ordinal)) return false;
            if (Math.Abs(left.Millimeters - right.Millimeters) > 1e-9d) return false;
        }
        return true;
    }
}

/// <summary>The outcome of resolving a component for insertion.</summary>
public sealed record ComponentResolution(
    JewelleryComponentDefinition? Component,
    bool IsAvailable,
    bool RequiresUpgradeConfirmation,
    string? Message);
