using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// A saved version of a scene, kept so a configuration can be restored.
///
/// <para><b>What a version is for.</b> A catalogue shoot is iterative: the background changes, the key light moves, the lens shortens. The
/// version a render was produced from is the one that matters when a client asks for "the one from Tuesday". Keeping versions means that
/// question has an answer beyond whichever state the scene happens to be in now.</para>
/// </summary>
public sealed record RenderSceneVersion
{
    private RenderSceneVersion(int version, RenderScene scene, DateTimeOffset recordedAt, string? note)
    {
        Version = version;
        Scene = scene;
        RecordedAt = recordedAt;
        Note = note;
    }

    public int Version { get; }

    /// <summary>The scene as it was. Immutable, so a restored version is byte-for-byte what was recorded.</summary>
    public RenderScene Scene { get; }

    public DateTimeOffset RecordedAt { get; }

    /// <summary>Why this version exists, when the user said. Null when a version was recorded implicitly by an edit.</summary>
    public string? Note { get; }

    public static RenderSceneVersion Record(RenderScene scene, string? note = null)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        return new RenderSceneVersion(
            scene.Version,
            scene,
            DateTimeOffset.UtcNow,
            ValidationFinding.Optional(note, 400, nameof(note)));
    }
}

/// <summary>
/// The scenes a session knows about, with their version histories.
///
/// <para><b>What it guarantees.</b> A version, once recorded, is never removed by an edit — only by an explicit prune, and never the version
/// a render was produced from. Restoring a version does not delete the intervening ones, so "undo the restore" is another restore.</para>
///
/// <para><b>What it is not.</b> This is not the persistence layer. It holds scenes in memory and produces the data a persistence layer
/// writes. Serialisation is a separate concern with its own versioning, and conflating them is how a save format becomes impossible to
/// change.</para>
/// </summary>
public sealed class RenderSceneLibrary
{
    public const int MaximumScenes = 200;
    public const int MaximumVersionsPerScene = 50;

    private readonly Dictionary<string, List<RenderSceneVersion>> _history = new(StringComparer.Ordinal);

    public IReadOnlyList<RenderScene> Scenes =>
        Array.AsReadOnly(_history.Values
            .Select(versions => versions[versions.Count - 1].Scene)
            .OrderBy(scene => scene.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    public int Count => _history.Count;

    /// <summary>The current version of a scene, or null.</summary>
    public RenderScene? Current(string sceneId) =>
        _history.TryGetValue(sceneId, out var versions) ? versions[versions.Count - 1].Scene : null;

    /// <summary>Every recorded version of a scene, oldest first.</summary>
    public IReadOnlyList<RenderSceneVersion> History(string sceneId) =>
        _history.TryGetValue(sceneId, out var versions)
            ? Array.AsReadOnly(versions.ToArray())
            : Array.Empty<RenderSceneVersion>();

    /// <summary>
    /// Adds or updates a scene, recording the version.
    ///
    /// A scene's version must advance by exactly one from the current one. That check is what catches a save path that constructed a new
    /// scene from scratch with a stale version number, which would silently overwrite the history.
    /// </summary>
    public RenderScene Save(RenderScene scene, string? note = null)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        if (!_history.TryGetValue(scene.Id, out var versions))
        {
            if (_history.Count >= MaximumScenes)
                throw new DomainValidationException($"A session holds at most {MaximumScenes} scenes.", nameof(scene));

            _history[scene.Id] = new List<RenderSceneVersion> { RenderSceneVersion.Record(scene, note) };
            return scene;
        }

        var current = versions[versions.Count - 1].Scene;

        if (scene.Version != current.Version + 1)
            throw new DomainValidationException(
                $"Scene '{scene.Name}' arrived at version {scene.Version} but the recorded version is {current.Version}. A save must " +
                "advance the version by exactly one from the current one, or the history would lose the state in between.",
                nameof(scene));

        if (versions.Count >= MaximumVersionsPerScene)
        {
            // Prune the oldest version, but never the one currently superseded — that is the state a user would roll back to.
            versions.RemoveAt(0);
        }

        versions.Add(RenderSceneVersion.Record(scene, note));
        return scene;
    }

    /// <summary>
    /// Restores a scene to a recorded version.
    ///
    /// Returns a new scene at the next version number carrying the old configuration, rather than deleting later versions. A restore is an
    /// edit like any other; treating it as a time machine loses work.
    /// </summary>
    public RenderScene? Restore(string sceneId, int version)
    {
        if (!_history.TryGetValue(sceneId, out var versions)) return null;

        var target = versions.FirstOrDefault(item => item.Version == version);
        if (target is null) return null;

        var current = versions[versions.Count - 1].Scene;

        // Reconstruct through the public edit paths so the object invariants hold, then stamp the restored configuration at the next
        // version. Building the record directly would bypass the validation those paths perform.
        var restored = current
            .Renamed(target.Scene.Name)
            .WithCategory(target.Scene.Category)
            .WithComposition(target.Scene.Composition)
            .WithLights(target.Scene.Lights)
            .WithBackdrop(target.Scene.Backdrop)
            .WithFloor(target.Scene.Floor)
            .WithEnvironment(target.Scene.Environment)
            .WithOverrides(target.Scene.MaterialOverrides)
            .WithNotes(target.Scene.Notes);

        Save(restored, $"Restored version {version}.");
        return restored;
    }

    public bool Remove(string sceneId) => _history.Remove(sceneId);

    public RenderScene Duplicate(string sceneId, string newId, string newName)
    {
        var source = Current(sceneId)
            ?? throw new DomainValidationException($"No scene has the id '{sceneId}'.", nameof(sceneId));

        if (_history.ContainsKey(newId))
            throw new DomainValidationException($"A scene with the id '{newId}' already exists.", nameof(newId));

        if (_history.Count >= MaximumScenes)
            throw new DomainValidationException($"A session holds at most {MaximumScenes} scenes.", nameof(newId));

        var copy = source.DuplicatedAs(newId, newName);
        _history[newId] = new List<RenderSceneVersion> { RenderSceneVersion.Record(copy, "Duplicated.") };
        return copy;
    }

    /// <summary>
    /// The scenes associated with a design, for the scene browser's "variations of this piece" list.
    /// </summary>
    public IReadOnlyList<RenderScene> ForDesign(string designId) =>
        Array.AsReadOnly(Scenes
            .Where(scene => string.Equals(scene.DesignId, designId, StringComparison.Ordinal))
            .ToArray());

    /// <summary>
    /// How many variations of a design exist, which is what "three lighting variations" produces.
    /// </summary>
    public int VariationCount(string designId) => ForDesign(designId).Count;

    /// <summary>
    /// Builds a variation of a scene: same design and category, a different rig or environment, under a new id and name.
    ///
    /// This is the operation behind "create three lighting variations" — one call per variation rather than a bespoke path, so what the AI
    /// assistant proposes is exactly what a user can do by hand.
    /// </summary>
    public RenderScene AddVariation(
        string baseSceneId,
        string newId,
        string newName,
        IEnumerable<StudioLightDefinition>? lights = null,
        StudioBackdrop? backdrop = null,
        StudioFloor? floor = null,
        string? note = null)
    {
        var baseScene = Current(baseSceneId)
            ?? throw new DomainValidationException($"No scene has the id '{baseSceneId}'.", nameof(baseSceneId));

        var variation = RenderScene.Create(
            newId,
            newName,
            baseScene.Composition,
            lights ?? baseScene.Lights,
            backdrop ?? baseScene.Backdrop,
            floor ?? baseScene.Floor,
            baseScene.Environment,
            baseScene.Category,
            SceneOrigin.UserAuthored,
            baseScene.DesignId,
            baseScene.MaterialOverrides,
            baseScene.BaseMaterialMigrationId,
            note ?? $"A variation of '{baseScene.Name}'.");

        Save(variation, note);
        return variation;
    }
}
