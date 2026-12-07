using JJ.JewelCad.Domain.Materials;

namespace JJ.JewelCad.Contracts;

/// <summary>What a material operation is being asked to do.</summary>
public enum RhinoMaterialOperationKind
{
    /// <summary>Read back the materials currently on the named objects, so the desktop can show what the document holds.</summary>
    Inspect = 0,

    /// <summary>Create a material in the document from an appearance and apply it to the named objects.</summary>
    Apply = 1,

    /// <summary>Change an existing material's appearance in place, keeping its identity.</summary>
    Update = 2,

    /// <summary>Remove the material assignment from the named objects, restoring the layer material.</summary>
    Clear = 3
}

/// <summary>
/// One material assignment instruction.
///
/// <para>The appearance is carried as a full payload rather than an id, because the plugin cannot resolve this application's
/// appearance library — the library lives in the desktop process. Sending the resolved numbers means the plugin never has to
/// know what "18 kt yellow gold — polished" means; it only has to know how to set a colour, a roughness and a texture.</para>
/// </summary>
public sealed class RhinoMaterialApplication
{
    public const int MaximumTargets = 200;

    public RhinoMaterialApplication(
        string appearanceId,
        int appearanceVersion,
        string category,
        int diffuseRed,
        int diffuseGreen,
        int diffuseBlue,
        double reflectivity,
        double roughness,
        double transparency,
        double indexOfRefraction,
        double metallic,
        bool fresnelReflections,
        string? physicalMaterialId = null,
        int? physicalMaterialVersion = null,
        string? polishName = null,
        string? diffuseTexturePath = null,
        string? bumpTexturePath = null,
        IReadOnlyList<string>? targetObjectIds = null)
    {
        AppearanceId = Required(appearanceId, nameof(appearanceId), 120);
        AppearanceVersion = appearanceVersion >= 1
            ? appearanceVersion
            : throw new ArgumentOutOfRangeException(nameof(appearanceVersion), "An appearance version must be at least 1.");

        Category = Required(category, nameof(category), 40);
        DiffuseRed = Channel(diffuseRed, nameof(diffuseRed));
        DiffuseGreen = Channel(diffuseGreen, nameof(diffuseGreen));
        DiffuseBlue = Channel(diffuseBlue, nameof(diffuseBlue));

        Reflectivity = Unit(reflectivity, nameof(reflectivity));
        Roughness = Unit(roughness, nameof(roughness));
        Transparency = Unit(transparency, nameof(transparency));
        Metallic = Unit(metallic, nameof(metallic));

        IndexOfRefraction = indexOfRefraction is >= 1d and <= 4d
            ? indexOfRefraction
            : throw new ArgumentOutOfRangeException(nameof(indexOfRefraction),
                "A refractive index must be within [1, 4]. Below 1 is impossible and is usually a reciprocal entered by mistake.");

        FresnelReflections = fresnelReflections;

        // Both or neither, exactly as the domain requires. A half-link cannot be resolved and is what a stale link looks like.
        if ((physicalMaterialId is null) != (physicalMaterialVersion is null))
            throw new ArgumentException(
                "A physical material link needs both an id and a version.", nameof(physicalMaterialVersion));

        PhysicalMaterialId = physicalMaterialId;
        PhysicalMaterialVersion = physicalMaterialVersion;
        PolishName = polishName;
        DiffuseTexturePath = diffuseTexturePath;
        BumpTexturePath = bumpTexturePath;

        var targets = targetObjectIds ?? Array.Empty<string>();
        if (targets.Count > MaximumTargets)
            throw new ArgumentException($"At most {MaximumTargets} objects can be assigned at once.", nameof(targetObjectIds));
        foreach (var id in targets)
            if (!Guid.TryParse(id, out _))
                throw new ArgumentException($"'{id}' is not a Rhino object id.", nameof(targetObjectIds));

        TargetObjectIds = targets;
    }

    public string AppearanceId { get; }
    public int AppearanceVersion { get; }
    public string Category { get; }

    public int DiffuseRed { get; }
    public int DiffuseGreen { get; }
    public int DiffuseBlue { get; }

    public double Reflectivity { get; }
    public double Roughness { get; }
    public double Transparency { get; }
    public double IndexOfRefraction { get; }
    public double Metallic { get; }
    public bool FresnelReflections { get; }

    public string? PhysicalMaterialId { get; }
    public int? PhysicalMaterialVersion { get; }

    /// <summary>A human-readable finish, stored as a material user string for round-tripping. Not interpreted by the plugin.</summary>
    public string? PolishName { get; }

    public string? DiffuseTexturePath { get; }

    /// <summary>A bump texture path. Never geometry: a bump map changes shading, not control points.</summary>
    public string? BumpTexturePath { get; }

    public IReadOnlyList<string> TargetObjectIds { get; }

    /// <summary>The colour as <c>#RRGGBB</c>, for the user string that records what was applied.</summary>
    public string DiffuseHex => $"#{DiffuseRed:X2}{DiffuseGreen:X2}{DiffuseBlue:X2}";

    /// <summary>Whether this assignment claims a physical composition. Used by the round-trip check.</summary>
    public bool HasPhysicalLink => !(PhysicalMaterialId is null || string.IsNullOrWhiteSpace(PhysicalMaterialId));

    private static string Required(string value, string parameter, int maximum)
    {
        if ((value is null || string.IsNullOrWhiteSpace(value)))
            throw new ArgumentException("A value is required.", parameter);
        var trimmed = value.Trim();
        return trimmed.Length <= maximum
            ? trimmed
            : throw new ArgumentException($"The value cannot exceed {maximum} characters.", parameter);
    }

    private static int Channel(int value, string parameter) =>
        value is >= 0 and <= 255 ? value : throw new ArgumentOutOfRangeException(parameter, "A colour channel must be within [0, 255].");

    private static double Unit(double value, string parameter) =>
        double.IsNaN(value) || double.IsInfinity(value) || value < 0d || value > 1d
            ? throw new ArgumentOutOfRangeException(parameter, "A shader value must be within [0, 1].")
            : value;
}

/// <summary>
/// A material op request: what to do, to which objects, and with what appearance.
///
/// <para>Carries a <see cref="DocumentId"/> because the dispatcher resolves a document before dispatch and has no other route
/// to it for this operation. Phase 16 shipped four operations without one and every call was refused before it ran; that
/// mistake is not repeated here.</para>
/// </summary>
public sealed class RhinoMaterialRequest
{
    public RhinoMaterialRequest(
        RhinoMaterialOperationKind operation,
        string? documentId = null,
        RhinoMaterialApplication? application = null,
        IReadOnlyList<string>? targetObjectIds = null)
    {
        if (!Enum.IsDefined(typeof(RhinoMaterialOperationKind), operation))
            throw new ArgumentException("The material operation is unsupported.", nameof(operation));

        var targets = targetObjectIds ?? Array.Empty<string>();
        if (targets.Count > RhinoMaterialApplication.MaximumTargets)
            throw new ArgumentException(
                $"At most {RhinoMaterialApplication.MaximumTargets} objects can be named.", nameof(targetObjectIds));
        foreach (var id in targets)
            if (!Guid.TryParse(id, out _))
                throw new ArgumentException($"'{id}' is not a Rhino object id.", nameof(targetObjectIds));

        Operation = operation;
        DocumentId = documentId;
        Application = application;
        TargetObjectIds = targets;
    }

    public RhinoMaterialOperationKind Operation { get; }

    /// <summary>The runtime document. Resolved by the dispatcher, never inferred.</summary>
    public string? DocumentId { get; }

    /// <summary>The appearance to apply. Required for Apply and Update; refused for Inspect and Clear.</summary>
    public RhinoMaterialApplication? Application { get; }

    public IReadOnlyList<string> TargetObjectIds { get; }

    /// <summary>
    /// Validates the request shape.
    ///
    /// The operation and the payload must agree. An Apply with no appearance would change nothing and report success; an Inspect
    /// carrying an appearance is a caller bug that suggests the wrong method was called.
    /// </summary>
    public ServiceError? Validate()
    {
        var needsApplication = Operation is RhinoMaterialOperationKind.Apply or RhinoMaterialOperationKind.Update;
        var targets = Application?.TargetObjectIds ?? TargetObjectIds;

        if (needsApplication && Application is null)
            return new ServiceError("material.request.invalid",
                $"A {Operation} operation needs an appearance. Without one nothing would change and the result would claim " +
                "otherwise.");

        if (!needsApplication && Application is not null)
            return new ServiceError("material.request.invalid",
                $"A {Operation} operation does not take an appearance; the payload and the operation disagree.");

        if (targets.Count == 0)
            return new ServiceError("material.targets.empty",
                "No objects were named, so there is nothing to " + Operation.ToString().ToLowerInvariant() + ".");

        if (targets.Distinct(StringComparer.OrdinalIgnoreCase).Count() != targets.Count)
            return new ServiceError("material.request.invalid", "A material request cannot repeat a target object id.");

        // A texture that does not exist would be silently ignored by the renderer and the user would see untextured metal with
        // no explanation. The path is checked here because this is the boundary that can refuse cheaply.
        foreach (var path in new[] { Application?.DiffuseTexturePath, Application?.BumpTexturePath })
        {
            if (path is null) continue;
            if (System.IO.Path.GetExtension(path).Length < 2)
                return new ServiceError("material.texture.invalid",
                    $"The texture path '{path}' does not name a file with an extension.");
        }

        // A metal claims no refraction. Refusing here means the plugin never has to decide what to do with a contradiction.
        if (Application is { } material
            && string.Equals(material.Category, "Metal", StringComparison.OrdinalIgnoreCase)
            && material.IndexOfRefraction != 1d)
            return new ServiceError("material.appearance.invalid",
                "A metal appearance has a refractive index other than 1. A metal does not transmit light; the domain would " +
                "refuse this and so does the wire contract.");

        return null;
    }

    /// <summary>The ids this request will act on, from whichever place they were given.</summary>
    public IReadOnlyList<string> EffectiveTargets() => Application?.TargetObjectIds ?? TargetObjectIds;
}

/// <summary>One material read back from the document, with the provenance it was stored with.</summary>
public sealed class RhinoMaterialState
{
    public RhinoMaterialState(
        string objectId,
        string? materialName,
        int diffuseRed,
        int diffuseGreen,
        int diffuseBlue,
        double reflectivity,
        double roughness,
        double transparency,
        double indexOfRefraction,
        string? appearanceId,
        int? appearanceVersion,
        string? physicalMaterialId,
        int? physicalMaterialVersion,
        string? bumpTexturePath)
    {
        ObjectId = objectId;
        MaterialName = materialName;
        DiffuseRed = diffuseRed;
        DiffuseGreen = diffuseGreen;
        DiffuseBlue = diffuseBlue;
        Reflectivity = reflectivity;
        Roughness = roughness;
        Transparency = transparency;
        IndexOfRefraction = indexOfRefraction;
        AppearanceId = appearanceId;
        AppearanceVersion = appearanceVersion;
        PhysicalMaterialId = physicalMaterialId;
        PhysicalMaterialVersion = physicalMaterialVersion;
        BumpTexturePath = bumpTexturePath;
    }

    public string ObjectId { get; }

    /// <summary>The Rhino material's name, which may be a layer or default material rather than one this app applied.</summary>
    public string? MaterialName { get; }

    public int DiffuseRed { get; }
    public int DiffuseGreen { get; }
    public int DiffuseBlue { get; }

    public double Reflectivity { get; }
    public double Roughness { get; }
    public double Transparency { get; }
    public double IndexOfRefraction { get; }

    /// <summary>The appearance this application last applied, from the material's user strings, or null.</summary>
    public string? AppearanceId { get; }
    public int? AppearanceVersion { get; }
    public string? PhysicalMaterialId { get; }
    public int? PhysicalMaterialVersion { get; }

    public string? BumpTexturePath { get; }

    /// <summary>
    /// Whether this material carries provenance this application wrote.
    ///
    /// A material with no appearance id was not applied by this application — it is a layer or default material — and a UI that
    /// showed it as "the assigned material" would be wrong about where it came from.
    /// </summary>
    public bool HasApplicationProvenance => !(AppearanceId is null || string.IsNullOrWhiteSpace(AppearanceId));

    public string DiffuseHex => $"#{DiffuseRed:X2}{DiffuseGreen:X2}{DiffuseBlue:X2}";
}

/// <summary>The result of a material operation.</summary>
public sealed class RhinoMaterialResult
{
    public const int MaximumStates = 2000;

    public RhinoMaterialResult(
        RhinoMaterialOperationKind operation,
        string documentId,
        IReadOnlyList<RhinoMaterialState>? states = null,
        int appliedCount = 0,
        IReadOnlyList<string>? refusals = null,
        IReadOnlyList<string>? warnings = null)
    {
        if ((documentId is null || string.IsNullOrWhiteSpace(documentId)))
            throw new ArgumentException("A result must name the document it came from.", nameof(documentId));

        var stateList = states ?? Array.Empty<RhinoMaterialState>();
        if (stateList.Count > MaximumStates)
            throw new ArgumentException($"At most {MaximumStates} material states can be returned.", nameof(states));

        Operation = operation;
        DocumentId = documentId;
        States = stateList;
        AppliedCount = appliedCount;
        Refusals = refusals ?? Array.Empty<string>();
        Warnings = warnings ?? Array.Empty<string>();
    }

    public RhinoMaterialOperationKind Operation { get; }
    public string DocumentId { get; }

    /// <summary>What the document holds after the operation, for the objects the request named.</summary>
    public IReadOnlyList<RhinoMaterialState> States { get; }

    /// <summary>How many objects the appearance was actually set on. Zero with no refusals would be a silent no-op.</summary>
    public int AppliedCount { get; }

    /// <summary>Objects that could not be processed, each with a reason. Never silently skipped.</summary>
    public IReadOnlyList<string> Refusals { get; }

    /// <summary>Things the user should know that are not failures — an engine without bump support, for example.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// True when every named object was handled. A partial application is reported as not complete even though some objects
    /// were changed, because a half-applied material on a customer's piece is a defect, not a partial success.
    /// </summary>
    public bool IsComplete => Refusals.Count == 0 && (Operation != RhinoMaterialOperationKind.Apply
                                                      && Operation != RhinoMaterialOperationKind.Update
                                                      || AppliedCount == States.Count);

    /// <summary>Whether the operation actually changed any material.</summary>
    public bool ChangedAnything => AppliedCount > 0;
}
