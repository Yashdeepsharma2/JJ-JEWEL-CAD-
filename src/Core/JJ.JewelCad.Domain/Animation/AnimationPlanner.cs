using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>
/// The typed operations an AI animation plan may contain.
///
/// <para><b>This is the whole allow-list.</b> A plan is a sequence of these and nothing else. There is no "run this script" entry, no
/// expression evaluator, and no operation whose meaning is decided at runtime. A model that wanted to do something not on this list
/// would have to have the enum extended and the code written by a human.</para>
/// </summary>
public enum AnimationPlanOperation
{
    /// <summary>Build a turntable on the given components.</summary>
    Turntable = 0,

    /// <summary>Explode the named assembly along a direction.</summary>
    Explode = 1,

    /// <summary>Open and close the named joints.</summary>
    OpenJoints = 2,

    /// <summary>Move a component along a path.</summary>
    MoveAlongPath = 3,

    /// <summary>Hold the camera on a component for a close-up.</summary>
    CloseUp = 4,

    /// <summary>Change how long the sequence runs.</summary>
    SetDuration = 5,

    /// <summary>Mark a point in the sequence with a label.</summary>
    AddMarker = 6,

    /// <summary>Fade a component in or out by visibility.</summary>
    ToggleVisibility = 7,

    /// <summary>Walk the camera around the piece through named angles.</summary>
    CameraWalkaround = 8
}

/// <summary>One proposed step. Every step holds resolved values, never an expression.</summary>
public sealed record AnimationPlanStep
{
    private AnimationPlanStep(
        int order,
        AnimationPlanOperation operation,
        string description,
        IReadOnlyList<string> targetIds,
        IReadOnlyDictionary<string, double> parameters)
    {
        Order = order;
        Operation = operation;
        Description = description;
        TargetIds = targetIds;
        Parameters = parameters;
    }

    public int Order { get; }

    public AnimationPlanOperation Operation { get; }

    /// <summary>What this step will do, in the user's words, shown before anything runs.</summary>
    public string Description { get; }

    /// <summary>The design components this step changes. Resolved against the document, never invented.</summary>
    public IReadOnlyList<string> TargetIds { get; }

    /// <summary>
    /// The operation's numbers, by a name that operations define.
    ///
    /// A dictionary of resolved doubles rather than an expression: the values come out of the plan, and the code that consumes them
    /// is written per operation. There is nothing here for a model to smuggle a statement into.
    /// </summary>
    public IReadOnlyDictionary<string, double> Parameters { get; }

    public static AnimationPlanStep Create(
        int order,
        AnimationPlanOperation operation,
        string description,
        IEnumerable<string> targetIds,
        IReadOnlyDictionary<string, double>? parameters = null)
    {
        if (!Enum.IsDefined(typeof(AnimationPlanOperation), operation))
            throw new DomainValidationException("The animation plan operation is not one this build supports.", nameof(operation));

        if (order < 0)
            throw new DomainValidationException("A step's order cannot be negative.", nameof(order));

        var targets = (targetIds ?? Array.Empty<string>())
            .Where(id => !(id is null || string.IsNullOrWhiteSpace(id)))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var pair in parameters ?? new Dictionary<string, double>())
        {
            if (!Guard.IsFiniteValue(pair.Value))
                throw new DomainValidationException($"The parameter '{pair.Key}' is not a finite number.", nameof(parameters));

            values[pair.Key] = pair.Value;
        }

        return new AnimationPlanStep(
            order,
            operation,
            ValidationFinding.Require(description, nameof(description), 400),
            Array.AsReadOnly(targets),
            new Dictionary<string, double>(values, StringComparer.Ordinal));
    }
}

/// <summary>
/// A proposed animation, shown to the user before anything happens.
///
/// <para><b>Why this is a plan and not a command.</b> The brief is explicit that an AI must never execute unrestricted generated code
/// and that the user approves what it proposes. This type has no reference to a document, a host, a transport or a dispatcher — it
/// cannot apply itself even if a caller wanted it to. Applying it is a separate, explicit act by a human-confirmed path, and that path
/// maps each <see cref="AnimationPlanOperation"/> onto one piece of hand-written code.</para>
///
/// <para><b>The honesty requirement.</b> A plan may describe motion. It may not describe a mechanical result: no step can claim a
/// hinge is strong enough, a clasp will hold, or a part will not collide. Those claims are outside what an animation tool can know,
/// and <see cref="PhysicalClaimRefusal"/> states it in the plan itself so the refusal reaches the user rather than living in a comment
/// nobody reads.</para>
/// </summary>
public sealed record AnimationPlan
{
    public const int MaximumSteps = 64;

    /// <summary>
    /// The refusal this type carries, surfaced in the plan's own text.
    ///
    /// A model asked to "prove the clasp holds" would otherwise produce a plausible-looking sequence and let the user read a
    /// demonstration as a proof.
    /// </summary>
    public const string PhysicalClaimRefusal =
        "An animation shows how a design moves; it does not verify it. This plan makes no claim about strength, fatigue, spring " +
        "behaviour, wear, collision clearance or manufacturing safety. Those need engineering analysis, not keyframes.";

    private readonly IReadOnlyList<AnimationPlanStep> _steps;
    private readonly IReadOnlyList<string> _warnings;

    private AnimationPlan(
        string id,
        string request,
        string summary,
        IReadOnlyList<AnimationPlanStep> steps,
        IReadOnlyList<string> warnings,
        IReadOnlyList<AnimationPlanOperation> unimplemented)
    {
        Id = id;
        Request = request;
        Summary = summary;
        _steps = steps;
        _warnings = warnings;
        UnimplementedOperations = unimplemented;
    }

    public string Id { get; }

    /// <summary>What the user asked for, kept verbatim so the plan can be judged against it.</summary>
    public string Request { get; }

    /// <summary>A one-paragraph statement of what will be built, shown above the steps.</summary>
    public string Summary { get; }

    public IReadOnlyList<AnimationPlanStep> Steps => _steps;

    /// <summary>Things the user should know before approving: an assumption, a part that could not be resolved.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>
    /// The operations the request implied that this build cannot do.
    ///
    /// Present so a plan says "I cannot do this part" rather than silently omitting it and producing a sequence that looks like the
    /// whole request was honoured.
    /// </summary>
    public IReadOnlyList<AnimationPlanOperation> UnimplementedOperations { get; }

    /// <summary>Every component the plan touches.</summary>
    public IReadOnlyList<string> AffectedTargetIds =>
        Array.AsReadOnly(_steps
            .SelectMany(step => step.TargetIds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    /// <summary>Whether approving this plan would change anything.</summary>
    public bool HasWork => _steps.Count > 0;

    /// <summary>Whether the plan is missing part of the request.</summary>
    public bool IsPartial => UnimplementedOperations.Count > 0;

    /// <summary>Whether any step involves mechanical movement, and therefore needs the joint disclaimer shown beside it.</summary>
    public bool InvolvesMechanicalMovement =>
        _steps.Any(step => step.Operation is AnimationPlanOperation.OpenJoints);

    /// <summary>The disclaimer text that must accompany this plan, given what it contains.</summary>
    public string RequiredDisclaimer
    {
        get
        {
            if (InvolvesMechanicalMovement)
                return MechanicalJoint.PreviewDisclaimer + " " + PhysicalClaimRefusal;

            return PhysicalClaimRefusal;
        }
    }

    public static AnimationPlan Create(
        string id,
        string request,
        string summary,
        IEnumerable<AnimationPlanStep>? steps = null,
        IEnumerable<string>? warnings = null,
        IEnumerable<AnimationPlanOperation>? unimplemented = null)
    {
        var clean = (steps ?? Array.Empty<AnimationPlanStep>()).Where(step => step is not null).ToArray();

        if (clean.Length > MaximumSteps)
            throw new DomainValidationException(
                $"A plan holds at most {MaximumSteps} steps. Ask for a shorter animation, or approve this one and extend it.",
                nameof(steps));

        return new AnimationPlan(
            ValidationFinding.Require(id, nameof(id), 120),
            ValidationFinding.Require(request, nameof(request), 2000),
            ValidationFinding.Require(summary, nameof(summary), 2000),
            Array.AsReadOnly(clean),
            Array.AsReadOnly((warnings ?? Array.Empty<string>())
                .Where(warning => !(warning is null || string.IsNullOrWhiteSpace(warning)))
                .Select(warning => warning.Trim())
                .ToArray()),
            Array.AsReadOnly((unimplemented ?? Array.Empty<AnimationPlanOperation>()).Distinct().ToArray()));
    }
}

/// <summary>
/// Turns a structured request into a plan.
///
/// <para><b>What the model does and does not do.</b> A model reads the user's sentence and proposes the steps. It never sees a
/// document handle, never produces code, and never applies anything. This class' job is to take a proposal, check every target against
/// the components that actually exist, and refuse anything outside the allow-list — so a model that hallucinated a component id
/// produces a plan that names the problem instead of a sequence that silently animates nothing.</para>
/// </summary>
public static class AnimationPlanBuilder
{
    public const string UnrecognisedRequestMessage =
        "I could not turn that into an animation this build can make. Try naming the movement (turn it around, open the lid, take it " +
        "apart) and the part it applies to. I will not guess at a sequence you did not ask for.";

    /// <summary>
    /// Checks a proposed plan against the document's real components.
    ///
    /// Returns the plan with warnings for missing targets and a note for any unimplemented operation; a plan that names nothing that
    /// exists is returned with <see cref="AnimationPlan.HasWork"/> false and a warning saying why, rather than being dropped silently.
    /// </summary>
    public static AnimationPlan Reconcile(AnimationPlan plan, IEnumerable<string> availableComponentIds)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if (availableComponentIds is null) throw new ArgumentNullException(nameof(availableComponentIds));

        var available = new HashSet<string>(availableComponentIds, StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>(plan.Warnings);

        var missing = plan.AffectedTargetIds.Where(id => !available.Contains(id)).ToArray();
        if (missing.Length > 0)
            warnings.Add(
                $"These parts are not in this design, so the steps that name them would do nothing: {string.Join(", ", missing)}. " +
                "The design may have changed since this was planned.");

        foreach (var operation in plan.UnimplementedOperations)
            warnings.Add(
                $"'{operation}' is part of what was asked for but is not implemented in this build, so the plan leaves it out rather " +
                "than approximating it.");

        var resolved = plan.Steps
            .Select(step => step.TargetIds.All(id => available.Contains(id)) || step.TargetIds.Count == 0
                ? step
                : AnimationPlanStep.Create(
                    step.Order,
                    step.Operation,
                    step.Description + " (some parts are missing from this design)",
                    step.TargetIds.Where(available.Contains),
                    step.Parameters))
            .ToArray();

        return AnimationPlan.Create(
            plan.Id,
            plan.Request,
            plan.Summary,
            resolved,
            warnings,
            plan.UnimplementedOperations);
    }

    /// <summary>
    /// A plan with nothing in it and a warning saying the request was not understood.
    ///
    /// An empty plan is not a failure of the flow: it is the honest answer, and it is what the user sees instead of a guessed sequence.
    /// </summary>
    public static AnimationPlan Unrecognised(string id, string request) =>
        AnimationPlan.Create(
            id,
            request,
            UnrecognisedRequestMessage,
            Array.Empty<AnimationPlanStep>(),
            new[] { UnrecognisedRequestMessage });

    /// <summary>
    /// Whether this build can turn a step of this kind into a timeline.
    ///
    /// <para>Allows the approval screen to show, per step, whether it will produce motion or needs input first. A step that cannot be
    /// materialised is not an error — some operations need data (an assembly, a joint, a path) that this build cannot invent from a
    /// sentence.</para>
    /// </summary>
    public static bool CanMaterialise(AnimationPlanOperation operation) =>
        operation is AnimationPlanOperation.Turntable
            or AnimationPlanOperation.CameraWalkaround
            or AnimationPlanOperation.Explode
            or AnimationPlanOperation.OpenJoints
            or AnimationPlanOperation.CloseUp;

    /// <summary>
    /// The steps of a plan this build cannot materialise without further input.
    ///
    /// Returned to the UI so it can disable the approve button and say why, rather than approving a plan that would build nothing.
    /// </summary>
    public static IReadOnlyList<AnimationPlanStep> StepsNeedingInput(AnimationPlan plan)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));

        return Array.AsReadOnly(plan.Steps.Where(step => !CanMaterialise(step.Operation)).ToArray());
    }
}
