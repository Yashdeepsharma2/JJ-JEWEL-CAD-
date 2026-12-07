using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>Which components the builder registry can rebuild from a stored entry.</summary>
public enum ComponentBuilderKind
{
    /// <summary>The standard collection, rebuilt from <see cref="StandardComponentLibrary"/> by id and version.</summary>
    Standard = 0,

    /// <summary>A user component stored as a parameterised primitive. Rebuilt from its numeric parameters.</summary>
    UserPrimitive = 1
}

/// <summary>
/// Turns stored entries into real components and back.
///
/// The registry exists so the store never has to know how geometry is made. It is the only place that decides whether a
/// stored entry is legitimate, and it refuses anything it cannot rebuild: an entry naming a builder that does not
/// exist, or naming a standard component at a version the library no longer ships, is a corrupt entry rather than a
/// component.
///
/// User-created components are limited to parameterised versions of the primitives this kernel actually has - a tube,
/// a bar, a torus, an annulus, a sphere, a taper. That is a real restriction and it is stated rather than papered over:
/// a user cannot import an arbitrary mesh, because an arbitrary mesh cannot be validated, re-parameterised, or explained
/// to the user who later wonders where it came from.
/// </summary>
public sealed class ComponentBuilderRegistry
{
    /// <summary>Builder kinds a stored user component may name. Anything else is refused.</summary>
    public static readonly IReadOnlyList<string> UserBuilderKinds = new[]
    {
        "tube", "bar", "torus", "annulus", "sphere", "taper", "chain-link"
    };

    private readonly IReadOnlyDictionary<string, JewelleryComponentDefinition> _standard;

    public ComponentBuilderRegistry()
    {
        var standard = StandardComponentLibrary.CreateAll();
        _standard = standard.ToDictionary(
            component => EntryKey(component.Metadata.ComponentId, component.Metadata.Version),
            component => component, StringComparer.Ordinal);
    }

    /// <summary>
    /// Materialises entries for the store. Public so the store can be constructed with
    /// <c>registry.MaterialiseAll</c> directly, which keeps the file layer free of any knowledge of the domain catalogue.
    /// </summary>
    public IReadOnlyList<JewelleryComponentDefinition> MaterialiseAll(
        IReadOnlyList<ComponentLibraryEntry> entries) => MaterialiseInternal(entries);

    public IReadOnlyList<JewelleryComponentDefinition> StandardComponents =>
        _standard.Values.OrderBy(component => component.Metadata.ComponentId, StringComparer.Ordinal).ToArray();

    /// <summary>
    /// Materialises a set of entries into components, or throws if any entry cannot be rebuilt. Throwing rather than
    /// skipping is deliberate: an import is all-or-nothing, and a caller that receives fewer components than it
    /// supplied would have to guess which ones vanished.
    /// </summary>
    private IReadOnlyList<JewelleryComponentDefinition> MaterialiseInternal(
        IReadOnlyList<ComponentLibraryEntry> entries)
    {
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        var components = new List<JewelleryComponentDefinition>(entries.Count);
        foreach (var entry in entries) components.Add(MaterialiseEntry(entry));
        return components;
    }

    /// <summary>Rebuilds one entry, or throws with the reason.</summary>
    public JewelleryComponentDefinition MaterialiseEntry(ComponentLibraryEntry entry)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));

        if (entry.BuilderKind is null || !entry.BuilderKind.StartsWith("standard:", StringComparison.Ordinal) &&
            !UserBuilderKinds.Contains(entry.BuilderKind, StringComparer.Ordinal))
            throw new DomainValidationException(
                $"Component '{entry.ComponentId}' names builder '{entry.BuilderKind}', which this build cannot " +
                "rebuild.");

        if (entry.BuilderKind.StartsWith("standard:", StringComparison.Ordinal))
        {
            // A standard entry must match the shipped component exactly. A stored entry that claims a standard id at a
            // version this build does not ship is refused rather than substituted, because substituting would change
            // every saved design that used it.
            if (!_standard.TryGetValue(EntryKey(entry.ComponentId, entry.Version), out var standard))
                throw new DomainValidationException(
                    $"Component '{entry.ComponentId}' version {entry.Version} is a standard component this build " +
                    "does not ship.");
            return standard;
        }

        return BuildUserPrimitive(entry);
    }

    /// <summary>Serialises a component for storage. Standard components record only their identity; user ones record
    /// their builder and parameters so they can be rebuilt.</summary>
    public ComponentLibraryEntry ToEntry(JewelleryComponentDefinition component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        var metadata = component.Metadata;
        var isStandard = _standard.ContainsKey(EntryKey(metadata.ComponentId, metadata.Version));
        var parameters = new Dictionary<string, double>(StringComparer.Ordinal);
        var builderKind = isStandard ? "standard:" + metadata.ComponentId : "user:primitive";
        if (!isStandard && component.DefaultValues is not null)
        {
            foreach (var pair in component.DefaultValues)
            {
                parameters[pair.Key] = pair.Value.Kind switch
                {
                    ParametricParameterKind.Length => pair.Value.Number,
                    ParametricParameterKind.Number => pair.Value.Number,
                    ParametricParameterKind.Boolean => pair.Value.Boolean ? 1d : 0d,
                    _ => 0d
                };
            }
            // The primitive a user component was built from is carried in its id prefix, so a stored user component is
            // reproducible without a separate discriminator field that could disagree with the geometry.
            builderKind = "user:" + PrimitiveOf(metadata.ComponentId);
        }

        return new ComponentLibraryEntry(
            metadata.ComponentId, metadata.Name, metadata.Category, metadata.Kind, metadata.Version,
            metadata.Description, metadata.Author, metadata.Tags, metadata.Unit, metadata.Material,
            metadata.PreviewReference, metadata.CreatedAt, metadata.Scope,
            builderKind, parameters, component.Dependencies);
    }

    private static string PrimitiveOf(string componentId)
    {
        var prefix = componentId.Split('-')[0];
        return UserBuilderKinds.Contains(prefix, StringComparer.Ordinal) ? prefix : "tube";
    }

    private static JewelleryComponentDefinition BuildUserPrimitive(ComponentLibraryEntry entry)
    {
        var kind = entry.BuilderKind!.Substring("user:".Length);
        if (!UserBuilderKinds.Contains(kind, StringComparer.Ordinal))
            throw new DomainValidationException(
                $"Component '{entry.ComponentId}' names user primitive '{kind}', which does not exist.");

        double Get(string name, double fallback) =>
            entry.NumericParameters.TryGetValue(name, out var value) ? value : fallback;
        void Require(double value, string name)
        {
            if (value <= 0d || double.IsNaN(value) || double.IsInfinity(value))
                throw new DomainValidationException(
                    $"Component '{entry.ComponentId}' has an invalid '{name}' ({value}).");
        }

        Func<SettingMesh> build = kind switch
        {
            "tube" => () =>
            {
                var outside = Get("outside", 2.4d);
                var bore = Get("bore", 1.2d);
                var length = Get("length", 4.0d);
                Require(outside, "outside");
                Require(bore, "bore");
                Require(length, "length");
                return ComponentMeshBuilder.Tube(outside / 2d, bore / 2d, length, 32, 1);
            },
            "bar" => () =>
            {
                var width = Get("width", 4.0d);
                var depth = Get("depth", 2.0d);
                var length = Get("length", 10.0d);
                Require(width, "width");
                Require(depth, "depth");
                Require(length, "length");
                return ComponentMeshBuilder.Bar(width, depth, length);
            },
            "torus" => () =>
            {
                var ring = Get("ring", 2.2d);
                var wire = Get("wire", 0.5d);
                Require(ring, "ring");
                Require(wire, "wire");
                return ComponentMeshBuilder.Torus(ring, wire / 2d, 32, 12);
            },
            "annulus" => () =>
            {
                var outside = Get("outside", 4.0d);
                var bore = Get("bore", 2.0d);
                var thickness = Get("thickness", 1.0d);
                Require(outside, "outside");
                Require(bore, "bore");
                Require(thickness, "thickness");
                return ComponentMeshBuilder.Annulus(outside / 2d, bore / 2d, thickness, 32);
            },
            "sphere" => () =>
            {
                var radius = Get("radius", 1.0d);
                Require(radius, "radius");
                return ComponentMeshBuilder.Sphere(radius, 32, 24);
            },
            "taper" => () =>
            {
                var baseRadius = Get("base", 0.55d);
                var tip = Get("tip", 0.35d);
                var length = Get("length", 5.0d);
                Require(baseRadius, "base");
                Require(length, "length");
                if (tip < 0d || tip >= baseRadius)
                    throw new DomainValidationException(
                        $"Component '{entry.ComponentId}' has a tip radius that does not narrow.");
                return ComponentMeshBuilder.Taper(baseRadius, tip / 2d, length);
            },
            "chain-link" => () =>
            {
                var ring = Get("ring", 2.6d);
                var wire = Get("wire", 0.55d);
                var flatten = Get("flatten", 0.68d);
                Require(ring, "ring");
                Require(wire, "wire");
                var limited = flatten < 0.35d ? 0.35d : flatten > 1d ? 1d : flatten;
                return ComponentMeshBuilder.ChainLink(ring, wire / 2d, limited, 32, 12);
            },
            _ => throw new DomainValidationException(
                $"User primitive '{kind}' is not implemented in this build.")
        };

        var metadata = new ComponentMetadata(
            entry.ComponentId, entry.Name, entry.Category, entry.Kind, entry.Version, entry.Description,
            entry.Author, entry.Tags, entry.Unit, entry.Material, entry.PreviewReference, entry.CreatedAt,
            entry.Scope);
        return new JewelleryComponentDefinition(metadata, build, dependencies: entry.Dependencies);
    }

    private static string EntryKey(string componentId, int version) => componentId + "@" + version;
}

/// <summary>
/// The application-level component library: one catalogue, backed by one store, with the operations the UI and the AI
/// workspace need.
///
/// Loading merges the standard collection with whatever the user has stored, standard-first so a user component can
/// refine a standard one but never silently replace it. Every mutating operation saves before it returns, so a crash
/// after an insert does not lose the library change, and a failed save leaves the in-memory catalogue unchanged.
/// </summary>
public sealed class ComponentLibraryService
{
    private readonly IComponentLibraryStore _store;
    private readonly ComponentBuilderRegistry _registry;
    private readonly object _gate = new();
    private JewelleryComponentCatalog _catalog = JewelleryComponentCatalog.CreateStandard();
    private bool _loaded;
    private IReadOnlyList<string> _loadDiagnostics = Array.Empty<string>();

    public ComponentLibraryService(IComponentLibraryStore store, ComponentBuilderRegistry? registry = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _registry = registry ?? new ComponentBuilderRegistry();
    }

    public JewelleryComponentCatalog Catalog => _catalog;

    /// <summary>Problems reported by the last load: corrupted entries, a newer schema, an unreadable file.</summary>
    public IReadOnlyList<string> LoadDiagnostics => _loadDiagnostics;

    public bool IsLoaded => _loaded;

    /// <summary>
    /// Loads the stored library over the standard collection. Safe to call more than once; the second call reloads from
    /// disk rather than duplicating.
    /// </summary>
    public IReadOnlyList<string> Load()
    {
        lock (_gate)
        {
            var entries = _store.LoadAll(out var diagnostics);
            var catalog = JewelleryComponentCatalog.CreateStandard();
            var problems = new List<string>(diagnostics);
            foreach (var entry in entries)
            {
                try
                {
                    var component = _registry.MaterialiseEntry(entry);
                    catalog.Register(component);
                }
                catch (Exception exception) when (exception is DomainValidationException or InvalidOperationException)
                {
                    problems.Add($"warning: '{entry.ComponentId}' could not be loaded: {exception.Message}");
                }
            }
            _catalog = catalog;
            _loadDiagnostics = problems.AsReadOnly();
            _loaded = true;
            return _loadDiagnostics;
        }
    }

    /// <summary>Ensures the library has been loaded once. Cheap after the first call.</summary>
    public void EnsureLoaded()
    {
        if (_loaded) return;
        Load();
    }

    /// <summary>Search. The library is loaded on demand so a UI never shows an empty panel on first paint.</summary>
    public IReadOnlyList<ComponentSearchHit> Search(ComponentSearchQuery? query = null)
    {
        EnsureLoaded();
        return _catalog.Search(query);
    }

    public JewelleryComponentDefinition? Find(string componentId)
    {
        EnsureLoaded();
        return _catalog.Find(componentId);
    }

    public ComponentResolution Resolve(string componentId, int? recordedVersion)
    {
        EnsureLoaded();
        return _catalog.Resolve(componentId, recordedVersion);
    }

    /// <summary>
    /// Registers a component and persists the library. A save failure reverts the in-memory catalogue, so what the UI
    /// shows and what is on disk never diverge.
    /// </summary>
    public JewelleryComponentDefinition Register(JewelleryComponentDefinition component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        EnsureLoaded();
        lock (_gate)
        {
            var previous = _catalog;
            var staged = new JewelleryComponentCatalog();
            foreach (var existing in previous.Snapshot(allVersions: true)) staged.Register(existing);
            var registered = staged.Register(component);
            SaveStaged(staged);
            _catalog = staged;
            return registered;
        }
    }

    /// <summary>Duplicates a component under a new id and persists it.</summary>
    public JewelleryComponentDefinition Duplicate(string componentId, string requestedId, string requestedName)
    {
        EnsureLoaded();
        lock (_gate)
        {
            var source = _catalog.Find(componentId)
                         ?? throw new DomainValidationException(
                             $"Component '{componentId}' is not in the library.", nameof(componentId));
            var staged = new JewelleryComponentCatalog();
            foreach (var existing in _catalog.Snapshot(allVersions: true)) staged.Register(existing);
            var duplicate = staged.Duplicate(source, requestedId, requestedName);
            SaveStaged(staged);
            _catalog = staged;
            return duplicate;
        }
    }

    /// <summary>Renames a component by publishing a new version with the new name. The id never changes.</summary>
    public JewelleryComponentDefinition Rename(string componentId, string newName, string newDescription)
    {
        EnsureLoaded();
        var existing = _catalog.Find(componentId)
                       ?? throw new DomainValidationException(
                           $"Component '{componentId}' is not in the library.", nameof(componentId));
        var metadata = existing.Metadata.NextVersion(existing.Metadata.Version + 1, newDescription);
        var renamed = new ComponentMetadata(
            metadata.ComponentId, newName, metadata.Category, metadata.Kind, metadata.Version, metadata.Description,
            metadata.Author, metadata.Tags, metadata.Unit, metadata.Material, metadata.PreviewReference,
            metadata.CreatedAt, metadata.Scope);
        // A delegate, not a stale mesh: BuildMesh is a method, and capturing its result here would freeze the geometry
        // at rename time while the parameters said otherwise.
        var replacement = new JewelleryComponentDefinition(
            renamed,
            () => existing.BuildMesh(),
            existing.Dimensions, existing.Anchors, existing.Parameters,
            existing.DefaultValues, existing.Dependencies, existing.AssemblySummary,
            existing.IsParametric ? existing.BuildAt : null);
        return Register(replacement);
    }

    /// <summary>Removes a component. Refused while another component depends on it unless forced.</summary>
    public bool Remove(string componentId, bool force = false)
    {
        EnsureLoaded();
        lock (_gate)
        {
            var staged = new JewelleryComponentCatalog();
            foreach (var existing in _catalog.Snapshot(allVersions: true)) staged.Register(existing);
            if (!staged.Remove(componentId, version: null, force: force)) return false;
            SaveStaged(staged);
            _catalog = staged;
            return true;
        }
    }

    /// <summary>Replaces the whole library, keeping the standard collection. Used by a restore.</summary>
    public void ReplaceUserComponents(IEnumerable<JewelleryComponentDefinition> components)
    {
        EnsureLoaded();
        lock (_gate)
        {
            var staged = JewelleryComponentCatalog.CreateStandard();
            foreach (var component in components) staged.Register(component);
            SaveStaged(staged);
            _catalog = staged;
        }
    }

    /// <summary>Exports the user components (not the built-ins) to a package file.</summary>
    public void ExportToFile(string path)
    {
        EnsureLoaded();
        var builtIn = new HashSet<string>(_catalog.BuiltInIds, StringComparer.Ordinal);
        var entries = _catalog.Snapshot(allVersions: false)
            .Where(component => !builtIn.Contains(component.Metadata.ComponentId))
            .Select(_registry.ToEntry)
            .ToArray();
        _store.ExportToFile(path, entries);
    }

    /// <summary>Imports a package, then reloads so the catalogue reflects it.</summary>
    public ComponentImportResult ImportFromFile(string path, ComponentImportMode mode)
    {
        EnsureLoaded();
        var result = _store.ImportFromFile(path, mode);
        if (result.Succeeded) Load();
        return result;
    }

    /// <summary>Backs the library up and returns the backup path.</summary>
    public string Backup() => _store.Backup();

    /// <summary>Restores from a backup, then reloads.</summary>
    public ComponentImportResult RestoreFrom(string backupPath)
    {
        EnsureLoaded();
        var result = _store.RestoreFrom(backupPath);
        if (result.Succeeded) Load();
        return result;
    }

    private void SaveStaged(JewelleryComponentCatalog staged)
    {
        var builtIn = new HashSet<string>(staged.BuiltInIds, StringComparer.Ordinal);
        var entries = staged.Snapshot(allVersions: true)
            .Where(component => !builtIn.Contains(component.Metadata.ComponentId))
            .Select(_registry.ToEntry)
            .ToArray();
        // Save first, then swap the catalogue. A failed save therefore leaves the in-memory library as it was, rather
        // than showing a component that will not be there at the next start.
        _store.SaveAll(entries);
    }
}
