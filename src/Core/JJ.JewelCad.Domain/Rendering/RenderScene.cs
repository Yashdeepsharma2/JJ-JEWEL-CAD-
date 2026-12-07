using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>Where a rendering scene came from, which decides whether it can be edited back to what it claims.</summary>
public enum SceneOrigin
{
    /// <summary>Shipped with the application. Editable, but a saved copy is a user copy.</summary>
    BuiltIn = 0,

    /// <summary>Built from a named studio rig plus a composition. Editable.</summary>
    Generated = 1,

    /// <summary>Arranged by the user. Editable.</summary>
    UserAuthored = 2,

    /// <summary>Proposed by the AI assistant. Editable, and never applied without approval.</summary>
    AiProposed = 3,

    /// <summary>Imported from a file. Editable, with its provenance kept.</summary>
    Imported = 4
}

/// <summary>
/// One rendering scene: everything needed to photograph a design, and nothing about the design itself.
///
/// <para><b>The boundary this type enforces.</b> A scene refers to a design by id and to a piece by its bounding box, and to components
/// by id when a material assignment names them. It holds no geometry, no Brep, no mesh and no transform. That is what lets a scene be
/// saved, versioned, exported and applied to a different design without any risk of carrying CAD data with it — and it is asserted by
/// the phase validator over the rendered source, not left as an intention.</para>
///
/// <para><b>Why scenes are immutable.</b> Every edit returns a new scene and increments the version. A scene is a specification a render
/// was produced from; if a scene could change in place, a recorded render would no longer be reproducible from the scene that claims to
/// describe it. Version immutability is the difference between a preset and a record.</para>
/// </summary>
public sealed record RenderScene
{
    public const int MaximumLights = 24;
    public const int MaximumOverrides = 500;
    public const int MaximumNotesLength = 4000;

    private readonly IReadOnlyList<StudioLightDefinition> _lights;
    private readonly IReadOnlyList<SceneMaterialOverride> _materialOverrides;

    private RenderScene(
        string id,
        string name,
        int version,
        SceneOrigin origin,
        PresentationCategory category,
        string? designId,
        CameraComposition composition,
        IReadOnlyList<StudioLightDefinition> lights,
        StudioBackdrop backdrop,
        StudioFloor floor,
        EnvironmentLighting environment,
        IReadOnlyList<SceneMaterialOverride> materialOverrides,
        string? baseMaterialMigrationId,
        DateTimeOffset createdAt,
        DateTimeOffset modifiedAt,
        string? notes)
    {
        Id = id;
        Name = name;
        Version = version;
        Origin = origin;
        Category = category;
        DesignId = designId;
        Composition = composition;
        _lights = lights;
        Backdrop = backdrop;
        Floor = floor;
        Environment = environment;
        _materialOverrides = materialOverrides;
        BaseMaterialMigrationId = baseMaterialMigrationId;
        CreatedAt = createdAt;
        ModifiedAt = modifiedAt;
        Notes = notes;
    }

    public string Id { get; }
    public string Name { get; }

    /// <summary>
    /// Increments on every edit. A render records the version it was produced from, so a picture can always be traced to the scene that
    /// made it — and a scene edited after a render no longer claims to describe that render.
    /// </summary>
    public int Version { get; }

    public SceneOrigin Origin { get; }

    /// <summary>What kind of jewellery this scene is for. Drives defaults, not geometry.</summary>
    public PresentationCategory Category { get; }

    /// <summary>The design this scene is associated with, or null for a scene that is not yet attached.</summary>
    public string? DesignId { get; }

    public CameraComposition Composition { get; }

    public IReadOnlyList<StudioLightDefinition> Lights => _lights;

    public StudioBackdrop Backdrop { get; }
    public StudioFloor Floor { get; }
    public EnvironmentLighting Environment { get; }

    public IReadOnlyList<SceneMaterialOverride> MaterialOverrides => _materialOverrides;

    /// <summary>
    /// The migration id of the physical materials this scene was authored against.
    ///
    /// Recorded so an override that names material `jj.material.gold.18k` can be checked against the material catalogue when the scene is
    /// reopened: if the material's migration id moved, a scene is not silently applied to a different material that happens to share a
    /// name.
    /// </summary>
    public string? BaseMaterialMigrationId { get; }

    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset ModifiedAt { get; }
    public string? Notes { get; }

    /// <summary>Whether the scene has every setting a render needs.</summary>
    public bool IsRenderable =>
        Lights.Count > 0 &&
        Composition.HasResolvableFraming &&
        (Backdrop.Kind != StudioBackdropKind.Image || !(Backdrop.ImagePath is null || string.IsNullOrWhiteSpace(Backdrop.ImagePath)));

    /// <summary>The lights whose job is to put a highlight on a stone, which a gemstone render should have at least one of.</summary>
    public IReadOnlyList<StudioLightDefinition> StoneLights =>
        Array.AsReadOnly(_lights.Where(light => light.IsStoneLight).ToArray());

    /// <summary>Whether any light casts a shadow. A scene with none produces a floating piece with no grounding.</summary>
    public bool CastsAnyShadow => _lights.Any(light => light.CastsShadow) || Floor.CatchesShadow;

    /// <summary>
    /// What is missing before this scene can be rendered, in the user's words.
    ///
    /// Every reason, not the first: a scene with no lights and an image backdrop that does not exist needs both told.
    /// </summary>
    public IReadOnlyList<string> ReadinessProblems()
    {
        var problems = new List<string>();

        if (Lights.Count == 0)
            problems.Add("The scene has no lights, so the piece would render black.");

        if (!Composition.HasResolvableFraming)
            problems.Add("The camera composition has no resolvable framing, so the shot has no camera position.");

        if (Backdrop.Kind == StudioBackdropKind.Image && (Backdrop.ImagePath is null || string.IsNullOrWhiteSpace(Backdrop.ImagePath)))
            problems.Add("The backdrop is an image but no image file is set, so the background would be blank.");

        if (Backdrop.IsTransparent && Floor.IsVisible)
            problems.Add(
                "The backdrop is transparent but a visible floor is set, so the floor would appear in the alpha channel. Use a " +
                "shadow-catching floor, or a non-transparent backdrop.");

        var duplicateIds = _lights.GroupBy(light => light.Id, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateIds is not null)
            problems.Add($"Two lights share the id '{duplicateIds.Key}', so one cannot be addressed for editing.");

        return Array.AsReadOnly(problems.ToArray());
    }

    /// <summary>
    /// A copy with a change, and the version incremented.
    ///
    /// Every edit path goes through here so no edit can leave the version unchanged, which is what makes `ModifiedAt` and `Version` agree
    /// with each other rather than one of them being updated by some call sites and not others.
    /// </summary>
    private RenderScene Next(
        string? name = null,
        PresentationCategory? category = null,
        string? designId = null,
        bool clearDesign = false,
        CameraComposition? composition = null,
        IEnumerable<StudioLightDefinition>? lights = null,
        StudioBackdrop? backdrop = null,
        StudioFloor? floor = null,
        EnvironmentLighting? environment = null,
        IEnumerable<SceneMaterialOverride>? overrides = null,
        string? notes = null,
        bool clearNotes = false)
    {
        var nextLights = lights is null ? _lights.ToArray() : lights.Where(item => item is not null).ToArray();
        var nextOverrides = overrides is null
            ? _materialOverrides.ToArray()
            : overrides.Where(item => item is not null).ToArray();

        if (nextLights.Length > MaximumLights)
            throw new DomainValidationException($"A scene holds at most {MaximumLights} lights.", nameof(lights));

        if (nextOverrides.Length > MaximumOverrides)
            throw new DomainValidationException(
                $"A scene holds at most {MaximumOverrides} material overrides.",
                nameof(overrides));

        var duplicateLight = nextLights.GroupBy(item => item.Id, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateLight is not null)
            throw new DomainValidationException($"Two lights share the id '{duplicateLight.Key}'.", nameof(lights));

        var duplicateTarget = nextOverrides.GroupBy(item => item.ComponentId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateTarget is not null)
            throw new DomainValidationException(
                $"Two material overrides name '{duplicateTarget.Key}'. A component's appearance would depend on which was applied last.",
                nameof(overrides));

        return new RenderScene(
            Id,
            name is null ? Name : ValidationFinding.Require(name, nameof(name), 120),
            Version + 1,
            Origin,
            category ?? Category,
            clearDesign ? null : designId ?? DesignId,
            composition ?? Composition,
            Array.AsReadOnly(nextLights),
            backdrop ?? Backdrop,
            floor ?? Floor,
            environment ?? Environment,
            Array.AsReadOnly(nextOverrides),
            BaseMaterialMigrationId,
            CreatedAt,
            DateTimeOffset.UtcNow,
            clearNotes ? null : ValidationFinding.Optional(notes, MaximumNotesLength, nameof(notes)) ?? Notes);
    }

    public RenderScene Renamed(string name) => Next(name: name);

    public RenderScene WithCategory(PresentationCategory category) => Next(category: category);

    public RenderScene WithDesign(string? designId) =>
        designId is null ? Next(clearDesign: true) : Next(designId: designId);

    public RenderScene WithComposition(CameraComposition composition) => Next(composition: composition);

    public RenderScene WithLights(IEnumerable<StudioLightDefinition> lights) => Next(lights: lights);

    public RenderScene WithBackdrop(StudioBackdrop backdrop) => Next(backdrop: backdrop);

    public RenderScene WithFloor(StudioFloor floor) => Next(floor: floor);

    public RenderScene WithEnvironment(EnvironmentLighting environment) => Next(environment: environment);

    public RenderScene WithOverrides(IEnumerable<SceneMaterialOverride> overrides) => Next(overrides: overrides);

    public RenderScene WithNotes(string? notes) =>
        notes is null ? Next(clearNotes: true) : Next(notes: notes);

    public RenderScene AddLight(StudioLightDefinition light)
    {
        if (light is null) throw new ArgumentNullException(nameof(light));
        return Next(lights: _lights.Append(light).ToArray());
    }

    public RenderScene ReplaceLight(StudioLightDefinition light)
    {
        if (light is null) throw new ArgumentNullException(nameof(light));

        if (_lights.All(item => !string.Equals(item.Id, light.Id, StringComparison.Ordinal)))
            throw new DomainValidationException($"No light in this scene has the id '{light.Id}'.", nameof(light));

        return Next(lights: _lights.Select(item => string.Equals(item.Id, light.Id, StringComparison.Ordinal) ? light : item));
    }

    public RenderScene RemoveLight(string lightId) =>
        Next(lights: _lights.Where(item => !string.Equals(item.Id, lightId, StringComparison.Ordinal)).ToArray());

    public RenderScene WithOverride(SceneMaterialOverride materialOverride)
    {
        if (materialOverride is null) throw new ArgumentNullException(nameof(materialOverride));

        var next = _materialOverrides
            .Where(item => !string.Equals(item.ComponentId, materialOverride.ComponentId, StringComparison.OrdinalIgnoreCase))
            .Append(materialOverride)
            .ToArray();

        return Next(overrides: next);
    }

    public RenderScene WithoutOverride(string componentId) =>
        Next(overrides: _materialOverrides
            .Where(item => !string.Equals(item.ComponentId, componentId, StringComparison.OrdinalIgnoreCase))
            .ToArray());

    /// <summary>The material override for a component, or null when the scene defers to the design's own material.</summary>
    public SceneMaterialOverride? OverrideFor(string componentId) =>
        _materialOverrides.FirstOrDefault(item =>
            string.Equals(item.ComponentId, componentId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The components this scene's overrides name that a given design does not contain.
    ///
    /// The same check Phase 18 applies to animation targets, for the same reason: an override that names a component the design no longer
    /// has silently does nothing, and the user sees a piece in the wrong metal with no explanation.
    /// </summary>
    public IReadOnlyList<string> FindMissingComponents(IEnumerable<string> availableComponentIds)
    {
        if (availableComponentIds is null) throw new ArgumentNullException(nameof(availableComponentIds));

        var available = new HashSet<string>(availableComponentIds, StringComparer.OrdinalIgnoreCase);
        return Array.AsReadOnly(_materialOverrides
            .Select(item => item.ComponentId)
            .Where(id => !available.Contains(id))
            .ToArray());
    }

    /// <summary>A deep copy under a new id and name, for "duplicate this scene and change the background".</summary>
    public RenderScene DuplicatedAs(string newId, string newName)
    {
        var cleanId = ValidationFinding.Require(newId, nameof(newId), 120);
        var cleanName = ValidationFinding.Require(newName, nameof(newName), 120);

        return new RenderScene(
            cleanId,
            cleanName,
            1,
            SceneOrigin.UserAuthored,
            Category,
            DesignId,
            Composition,
            Array.AsReadOnly(_lights.ToArray()),
            Backdrop,
            Floor,
            Environment,
            Array.AsReadOnly(_materialOverrides.ToArray()),
            BaseMaterialMigrationId,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            Notes);
    }

    public static RenderScene Create(
        string id,
        string name,
        CameraComposition composition,
        IEnumerable<StudioLightDefinition>? lights = null,
        StudioBackdrop? backdrop = null,
        StudioFloor? floor = null,
        EnvironmentLighting? environment = null,
        PresentationCategory category = PresentationCategory.Other,
        SceneOrigin origin = SceneOrigin.UserAuthored,
        string? designId = null,
        IEnumerable<SceneMaterialOverride>? materialOverrides = null,
        string? baseMaterialMigrationId = null,
        string? notes = null)
    {
        if (composition is null) throw new ArgumentNullException(nameof(composition));
        if (!Enum.IsDefined(typeof(PresentationCategory), category))
            throw new DomainValidationException("The presentation category is unsupported.", nameof(category));

        var cleanLights = (lights ?? Array.Empty<StudioLightDefinition>()).Where(item => item is not null).ToArray();
        if (cleanLights.Length > MaximumLights)
            throw new DomainValidationException($"A scene holds at most {MaximumLights} lights.", nameof(lights));

        var cleanOverrides = (materialOverrides ?? Array.Empty<SceneMaterialOverride>())
            .Where(item => item is not null)
            .ToArray();
        if (cleanOverrides.Length > MaximumOverrides)
            throw new DomainValidationException(
                $"A scene holds at most {MaximumOverrides} material overrides.",
                nameof(materialOverrides));

        var duplicateLight = cleanLights.GroupBy(item => item.Id, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateLight is not null)
            throw new DomainValidationException($"Two lights share the id '{duplicateLight.Key}'.", nameof(lights));

        var now = DateTimeOffset.UtcNow;

        return new RenderScene(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(name, nameof(name), 120),
            1,
            origin,
            category,
            ValidationFinding.Optional(designId, 120, nameof(designId)),
            composition,
            Array.AsReadOnly(cleanLights),
            backdrop ?? StudioBackdrop.Solid(AppearanceColourRef.Create(245, 245, 245)),
            floor ?? StudioFloor.Matte,
            environment ?? EnvironmentLighting.Neutral,
            Array.AsReadOnly(cleanOverrides),
            ValidationFinding.Optional(baseMaterialMigrationId, 120, nameof(baseMaterialMigrationId)),
            now,
            now,
            ValidationFinding.Optional(notes, MaximumNotesLength, nameof(notes)));
    }
}

/// <summary>
/// A scene's material choice for one component.
///
/// <para>Refers to a material by its catalogue id, never by a colour value. That keeps a scene a set of references rather than a second
/// copy of the materials, so correcting a material preset improves every scene that used it instead of leaving a hundred stale copies.</para>
/// </summary>
public sealed record SceneMaterialOverride
{
    private SceneMaterialOverride(string componentId, string materialId, double? scale, double? rotationDegrees)
    {
        ComponentId = componentId;
        MaterialId = materialId;
        TextureScale = scale;
        TextureRotationDegrees = rotationDegrees;
    }

    public string ComponentId { get; }
    public string MaterialId { get; }

    /// <summary>
    /// A per-component texture scale, or null to use the material's own.
    ///
    /// A hammered texture that looks right on a 10 mm band is too coarse on a 2 mm prong; the scene is where that adjustment belongs,
    /// because it is a property of this piece rather than of the material.
    /// </summary>
    public double? TextureScale { get; }

    public double? TextureRotationDegrees { get; }

    public static SceneMaterialOverride Create(
        string componentId,
        string materialId,
        double? textureScale = null,
        double? textureRotationDegrees = null)
    {
        if (textureScale is { } scale && (!Guard.IsFiniteValue(scale) || scale <= 0d || scale > 100d))
            throw new DomainValidationException(
                "A texture scale must be greater than zero and at most 100.",
                nameof(textureScale));

        if (textureRotationDegrees is { } rotation && !Guard.IsFiniteValue(rotation))
            throw new DomainValidationException("A texture rotation must be finite.", nameof(textureRotationDegrees));

        return new SceneMaterialOverride(
            ValidationFinding.Require(componentId, nameof(componentId), 120),
            ValidationFinding.Require(materialId, nameof(materialId), 160),
            textureScale,
            textureRotationDegrees);
    }
}
