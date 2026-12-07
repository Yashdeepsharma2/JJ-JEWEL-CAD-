using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Rendering;

/// <summary>
/// The typed operations an AI rendering plan may contain.
///
/// <para><b>This is the whole allow-list.</b> A plan is a sequence of these and nothing else. There is no script entry, no expression
/// evaluator and no operation whose meaning is decided at runtime — the same discipline Phase 18's animation planner applies, for the same
/// reason. A model that wanted something not here would need the enum extended and the code written by a person.</para>
/// </summary>
public enum RenderPlanOperation
{
    /// <summary>Choose a material for the piece or for named components.</summary>
    SetMaterial = 0,

    /// <summary>Replace the scene's lighting with a named studio rig.</summary>
    ApplyStudioRig = 1,

    /// <summary>Change the backdrop or the floor environment.</summary>
    SetEnvironment = 2,

    /// <summary>Choose a camera composition.</summary>
    SetCameraComposition = 3,

    /// <summary>Set the output size, format and quality tier.</summary>
    SetOutput = 4,

    /// <summary>Produce several variations of the current scene.</summary>
    CreateVariations = 5,

    /// <summary>Queue the scene for rendering. Always the last step, always explicit.</summary>
    QueueRender = 6,

    /// <summary>Save the approved configuration as a reusable preset.</summary>
    SavePreset = 7
}

/// <summary>One proposed rendering step, holding resolved identifiers rather than expressions.</summary>
public sealed record RenderPlanStep
{
    private RenderPlanStep(
        int order,
        RenderPlanOperation operation,
        string description,
        IReadOnlyList<string> targetComponentIds,
        string? rigId,
        string? environmentId,
        string? compositionId,
        string? materialId,
        int? widthPixels,
        int? heightPixels,
        RenderOutputFormat? format,
        RenderTier? tier,
        bool? transparentBackground,
        int? variationCount)
    {
        Order = order;
        Operation = operation;
        Description = description;
        TargetComponentIds = targetComponentIds;
        RigId = rigId;
        EnvironmentId = environmentId;
        CompositionId = compositionId;
        MaterialId = materialId;
        WidthPixels = widthPixels;
        HeightPixels = heightPixels;
        Format = format;
        Tier = tier;
        TransparentBackground = transparentBackground;
        VariationCount = variationCount;
    }

    public int Order { get; }
    public RenderPlanOperation Operation { get; }
    public string Description { get; }
    public IReadOnlyList<string> TargetComponentIds { get; }
    public string? RigId { get; }
    public string? EnvironmentId { get; }
    public string? CompositionId { get; }
    public string? MaterialId { get; }
    public int? WidthPixels { get; }
    public int? HeightPixels { get; }
    public RenderOutputFormat? Format { get; }
    public RenderTier? Tier { get; }
    public bool? TransparentBackground { get; }
    public int? VariationCount { get; }

    /// <summary>
    /// Whether every reference this step makes resolves to something that exists.
    ///
    /// Checked against the shipped catalogues rather than a model's imagination: a rig id or material id the model produced but the
    /// application does not ship is a step that would do nothing, and the user is told before approving.
    /// </summary>
    public IReadOnlyList<string> UnresolvedReferences()
    {
        var problems = new List<string>();

        switch (Operation)
        {
            case RenderPlanOperation.ApplyStudioRig:
                if (RigId is null) problems.Add("It names no studio rig.");
                else if (StudioPresets.RigById(RigId) is null) problems.Add($"There is no studio rig '{RigId}' in this build.");
                break;

            case RenderPlanOperation.SetEnvironment:
                if (EnvironmentId is null) problems.Add("It names no environment.");
                else if (StudioPresets.EnvironmentById(EnvironmentId) is null)
                    problems.Add($"There is no studio environment '{EnvironmentId}' in this build.");
                break;

            case RenderPlanOperation.SetCameraComposition:
                if (CompositionId is null) problems.Add("It names no camera composition.");
                else if (CameraCompositions.ById(CompositionId) is null)
                    problems.Add($"There is no camera composition '{CompositionId}' in this build.");
                break;

            case RenderPlanOperation.SetMaterial:
                // The material catalogue lives in the Materials domain and is injected at apply time; this checks the shape only, and the
                // application reports a missing material against the real catalogue before applying.
                if ((MaterialId is null || string.IsNullOrWhiteSpace(MaterialId))) problems.Add("It names no material.");
                break;

            case RenderPlanOperation.SetOutput:
                if (WidthPixels is null || HeightPixels is null) problems.Add("It names no output size.");
                break;

            case RenderPlanOperation.CreateVariations:
                if (VariationCount is not { } count || count < 2 || count > 6)
                    problems.Add("It asks for fewer than two or more than six variations.");
                break;
        }

        return Array.AsReadOnly(problems.ToArray());
    }

    public static RenderPlanStep Create(
        int order,
        RenderPlanOperation operation,
        string description,
        IEnumerable<string>? targetComponentIds = null,
        string? rigId = null,
        string? environmentId = null,
        string? compositionId = null,
        string? materialId = null,
        int? widthPixels = null,
        int? heightPixels = null,
        RenderOutputFormat? format = null,
        RenderTier? tier = null,
        bool? transparentBackground = null,
        int? variationCount = null)
    {
        if (!Enum.IsDefined(typeof(RenderPlanOperation), operation))
            throw new DomainValidationException("The rendering plan operation is not one this build supports.", nameof(operation));

        if (order < 0)
            throw new DomainValidationException("A step's order cannot be negative.", nameof(order));

        var targets = (targetComponentIds ?? Array.Empty<string>())
            .Where(id => !(id is null || string.IsNullOrWhiteSpace(id)))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new RenderPlanStep(
            order,
            operation,
            ValidationFinding.Require(description, nameof(description), 400),
            Array.AsReadOnly(targets),
            ValidationFinding.Optional(rigId, 120, nameof(rigId)),
            ValidationFinding.Optional(environmentId, 120, nameof(environmentId)),
            ValidationFinding.Optional(compositionId, 120, nameof(compositionId)),
            ValidationFinding.Optional(materialId, 160, nameof(materialId)),
            widthPixels,
            heightPixels,
            format,
            tier,
            transparentBackground,
            variationCount);
    }
}

/// <summary>
/// A proposed rendering configuration, shown to the user before anything changes.
///
/// <para><b>What this type cannot do.</b> It holds no document, no transport, no dispatcher and no host reference. It cannot apply itself
/// even if a caller wanted it to. Applying is a separate act performed by code written per operation, after a human has approved.</para>
///
/// <para><b>The claim this type refuses to make.</b> A rendered appearance is not a material specification and not a gemstone
/// certification. A model asked to "make this look like VS-grade D colour" could otherwise produce a beautifully lit image and let a
/// customer read it as a grading. <see cref="AppearanceClaimRefusal"/> travels with every plan so that reading is closed off before the
/// picture exists.</para>
/// </summary>
public sealed record RenderPlan
{
    public const int MaximumSteps = 32;

    /// <summary>
    /// The refusal every rendering plan carries.
    ///
    /// It is on the plan rather than only in documentation because the documentation is not read by the person looking at the image.
    /// </summary>
    public const string AppearanceClaimRefusal =
        "A rendered appearance shows how a design is presented; it does not establish what a stone is. This plan makes no claim about " +
        "gemstone grade, clarity, colour grading, origin, treatment, authenticity or certification, and makes no claim that a rendered " +
        "metal appearance is a physical material specification. Those come from a gemmological laboratory and a supplier's certificate, " +
        "not from an image.";

    private readonly IReadOnlyList<RenderPlanStep> _steps;
    private readonly IReadOnlyList<string> _warnings;

    private RenderPlan(
        string id,
        string request,
        string summary,
        IReadOnlyList<RenderPlanStep> steps,
        IReadOnlyList<string> warnings,
        IReadOnlyList<RenderPlanOperation> unimplemented)
    {
        Id = id;
        Request = request;
        Summary = summary;
        _steps = steps;
        _warnings = warnings;
        UnimplementedOperations = unimplemented;
    }

    public string Id { get; }
    public string Request { get; }
    public string Summary { get; }
    public IReadOnlyList<RenderPlanStep> Steps => _steps;
    public IReadOnlyList<string> Warnings => _warnings;
    public IReadOnlyList<RenderPlanOperation> UnimplementedOperations { get; }

    public bool HasWork => _steps.Count > 0;

    /// <summary>
    /// Whether applying this plan would change the user's own settings, beyond what was asked for.
    ///
    /// True when a step sets output, which is a user preference: a model that quietly changed the resolution would be overriding a setting
    /// the user had chosen. The approval screen highlights those steps.
    /// </summary>
    public bool OverridesUserSettings =>
        _steps.Any(step => step.Operation == RenderPlanOperation.SetOutput);

    /// <summary>Every component the plan targets, for checking against the design before approval.</summary>
    public IReadOnlyList<string> AffectedComponentIds =>
        Array.AsReadOnly(_steps
            .SelectMany(step => step.TargetComponentIds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    /// <summary>Every reference in the plan that does not resolve, so the approval screen can disable Apply and say why.</summary>
    public IReadOnlyList<string> UnresolvedReferences
    {
        get
        {
            var problems = new List<string>();

            foreach (var step in _steps)
            {
                foreach (var problem in step.UnresolvedReferences())
                    problems.Add($"Step {step.Order + 1} ('{step.Description}'): {problem}");
            }

            return Array.AsReadOnly(problems.ToArray());
        }
    }

    public bool IsResolvable => UnresolvedReferences.Count == 0;

    /// <summary>The disclaimer text that must appear beside this plan.</summary>
    public string RequiredDisclaimer => AppearanceClaimRefusal;

    public static RenderPlan Create(
        string id,
        string request,
        string summary,
        IEnumerable<RenderPlanStep>? steps = null,
        IEnumerable<string>? warnings = null,
        IEnumerable<RenderPlanOperation>? unimplemented = null)
    {
        var clean = (steps ?? Array.Empty<RenderPlanStep>()).Where(step => step is not null).ToArray();

        if (clean.Length > MaximumSteps)
            throw new DomainValidationException(
                $"A rendering plan holds at most {MaximumSteps} steps. Ask for a smaller change, or approve this one and adjust it.",
                nameof(steps));

        return new RenderPlan(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(request, nameof(request), 2000),
            ValidationFinding.Require(summary, nameof(summary), 2000),
            Array.AsReadOnly(clean),
            Array.AsReadOnly((warnings ?? Array.Empty<string>())
                .Where(warning => !(warning is null || string.IsNullOrWhiteSpace(warning)))
                .Select(warning => warning.Trim())
                .ToArray()),
            Array.AsReadOnly((unimplemented ?? Array.Empty<RenderPlanOperation>()).Distinct().ToArray()));
    }
}

/// <summary>
/// Applies an approved rendering plan to a scene.
///
/// <para><b>Where a plan becomes a change.</b> This is the only type that turns a <see cref="RenderPlan"/> into scene edits. One hand-written
/// branch per operation, called after approval, never by the planner. Nothing here interprets a string or evaluates anything a model
/// produced.</para>
///
/// <para><b>What it refuses.</b> A step whose references do not resolve is refused with the reason and the rest still applies, so a plan
/// with one bad step does not silently do nothing. A plan that would change the user's output settings is applied but reported, so the
/// change is visible rather than buried.</para>
/// </summary>
public static class RenderPlanApplication
{
    /// <summary>
    /// Applies a plan to a scene.
    ///
    /// <para>Returns the edited scene and a report. The scene's version advances by one per accepted step, so the history shows what the
    /// assistant changed rather than one opaque jump.</para>
    /// </summary>
    public static RenderPlanOutcome Apply(
        RenderPlan plan,
        RenderScene scene,
        Func<string, bool>? materialExists = null)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        if (!plan.HasWork)
            return RenderPlanOutcome.Refused("The plan has no steps, so there is nothing to apply.");

        var current = scene;
        var applied = new List<string>();
        var refusals = new List<string>();
        var notes = new List<string>();
        var queued = false;

        foreach (var step in plan.Steps.OrderBy(step => step.Order))
        {
            var unresolved = step.UnresolvedReferences();
            if (unresolved.Count > 0)
            {
                refusals.Add($"'{step.Description}' was not applied: {string.Join(" ", unresolved)}");
                continue;
            }

            switch (step.Operation)
            {
                case RenderPlanOperation.ApplyStudioRig:
                {
                    var rig = StudioPresets.RigById(step.RigId!);
                    if (rig is null)
                    {
                        refusals.Add($"'{step.Description}' was not applied: no such rig.");
                        break;
                    }

                    current = current.WithLights(rig.Lights);
                    applied.Add(step.Description);
                    notes.Add($"Lighting replaced with the '{rig.Name}' rig: {rig.Note}");
                    break;
                }

                case RenderPlanOperation.SetEnvironment:
                {
                    var environment = StudioPresets.EnvironmentById(step.EnvironmentId!);
                    if (environment is null)
                    {
                        refusals.Add($"'{step.Description}' was not applied: no such environment.");
                        break;
                    }

                    current = current
                        .WithBackdrop(environment.Backdrop)
                        .WithFloor(environment.Floor)
                        .WithEnvironment(EnvironmentLighting.Create(environment.EnvironmentIntensity));

                    applied.Add(step.Description);
                    notes.Add($"Environment set to '{environment.Name}': {environment.Note}");
                    break;
                }

                case RenderPlanOperation.SetCameraComposition:
                {
                    var composition = CameraCompositions.ById(step.CompositionId!);
                    if (composition is null)
                    {
                        refusals.Add($"'{step.Description}' was not applied: no such composition.");
                        break;
                    }

                    current = current.WithComposition(composition);
                    applied.Add(step.Description);
                    break;
                }

                case RenderPlanOperation.SetMaterial:
                {
                    // A material override is per component. With no target it would apply to the whole piece, which the scene cannot
                    // express without naming components, so it is refused rather than silently widened.
                    if (step.TargetComponentIds.Count == 0)
                    {
                        refusals.Add(
                            $"'{step.Description}' was not applied: it names no components, and a material change must name which " +
                            "parts it covers. The whole-piece material comes from the design's own assignment.");
                        break;
                    }

                    if (materialExists is not null && !materialExists(step.MaterialId!))
                    {
                        refusals.Add($"'{step.Description}' was not applied: no material '{step.MaterialId}' exists.");
                        break;
                    }

                    foreach (var componentId in step.TargetComponentIds)
                        current = current.WithOverride(SceneMaterialOverride.Create(componentId, step.MaterialId!));

                    applied.Add(step.Description);
                    break;
                }

                case RenderPlanOperation.SetOutput:
                    // Output belongs to the render request, not to the scene, and this method edits a scene. It is reported rather than
                    // silently dropped: a user who approved "render at 4000 px" must be able to see whether that reached the output.
                    notes.Add(
                        $"{step.Description}: the output size and format are applied to the render request, not to the scene. The plan " +
                        "asks for " + FormatOutput(step) + ".");
                    applied.Add(step.Description);
                    break;

                case RenderPlanOperation.CreateVariations:
                    // Variations are separate scenes, which the library owns rather than this method. Reported so the caller performs it
                    // through the library's own path instead of this method inventing scenes.
                    notes.Add(
                        $"{step.Description}: variations are created as separate scenes through the scene library, using this scene as " +
                        $"the base. The plan asks for {step.VariationCount}.");
                    applied.Add(step.Description);
                    break;

                case RenderPlanOperation.QueueRender:
                    queued = true;
                    notes.Add($"{step.Description}: the render is queued by the caller after this configuration is applied.");
                    applied.Add(step.Description);
                    break;

                case RenderPlanOperation.SavePreset:
                    notes.Add($"{step.Description}: saved through the scene library as a reusable preset.");
                    applied.Add(step.Description);
                    break;

                default:
                    refusals.Add(
                        $"'{step.Description}' was not applied: the operation '{step.Operation}' has no application in this build.");
                    break;
            }
        }

        if (applied.Count == 0)
            return RenderPlanOutcome.Refused(string.Join(" ", refusals));

        return RenderPlanOutcome.SucceededWith(current, applied, refusals, notes, queued);
    }

    private static string FormatOutput(RenderPlanStep step)
    {
        var size = step.WidthPixels is { } width && step.HeightPixels is { } height
            ? $"{width} × {height}"
            : "an unspecified size";

        var format = step.Format?.ToString() ?? "PNG";
        return $"{size} {format}{(step.TransparentBackground == true ? " with a transparent background" : string.Empty)}";
    }
}

/// <summary>What applying a plan produced.</summary>
public sealed record RenderPlanOutcome
{
    private RenderPlanOutcome(
        RenderScene? scene,
        IReadOnlyList<string> applied,
        IReadOnlyList<string> refusals,
        IReadOnlyList<string> notes,
        bool queueRequested)
    {
        Scene = scene;
        Applied = applied;
        Refusals = refusals;
        Notes = notes;
        QueueRequested = queueRequested;
    }

    /// <summary>The edited scene, or null when nothing could be applied.</summary>
    public RenderScene? Scene { get; }

    public IReadOnlyList<string> Applied { get; }
    public IReadOnlyList<string> Refusals { get; }

    /// <summary>What each step did, in the user's words, including steps that were handled elsewhere.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>Whether the plan asked for the result to be queued for rendering.</summary>
    public bool QueueRequested { get; }

    public bool Succeeded => Scene is not null;

    /// <summary>Whether some steps applied and some did not.</summary>
    public bool IsPartial => Scene is not null && Refusals.Count > 0;

    public static RenderPlanOutcome Refused(string reason) =>
        new(null, Array.Empty<string>(), new[] { reason }, Array.Empty<string>(), false);

    /// <summary>A successful outcome, with the edited scene.</summary>
    internal static RenderPlanOutcome SucceededWith(
        RenderScene scene,
        IReadOnlyList<string> applied,
        IReadOnlyList<string> refusals,
        IReadOnlyList<string> notes,
        bool queueRequested) =>
        new(scene, applied, refusals, notes, queueRequested);
}
