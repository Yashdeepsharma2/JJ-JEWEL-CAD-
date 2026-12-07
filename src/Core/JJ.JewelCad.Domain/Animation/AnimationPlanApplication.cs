namespace JJ.JewelCad.Domain.Animation;

/// <summary>
/// The design data an approved plan is applied to.
///
/// <para>Supplied by the caller, which resolves it from the real document. This is deliberately a plain bag of the things a plan might
/// need rather than a document handle: applying a plan is a pure function of design data and the plan, which makes it testable and
/// makes it impossible for a plan to reach into a document on its own.</para>
/// </summary>
public sealed record AnimationPlanContext
{
    /// <summary>The piece's centre, for camera framing.</summary>
    public AnimationVector Centre { get; }

    /// <summary>The piece's radius in millimetres, for camera framing.</summary>
    public double RadiusMm { get; }

    /// <summary>The assembly the plan may explode, or null when the design has no parts.</summary>
    public ExplodedView? Assembly { get; }

    /// <summary>The mechanical joints the plan may open, or null when the design has none.</summary>
    public MechanicalAssembly? Mechanism { get; }

    /// <summary>A path the plan may travel, or null when no path was drawn.</summary>
    public MovementPath? Path { get; }

    /// <summary>The chain length, when the plan involves a chain.</summary>
    public int ChainLinks { get; }

    public double ChainSpacingMm { get; }

    public AnimationPlanContext(
        AnimationVector centre,
        double radiusMm,
        ExplodedView? assembly = null,
        MechanicalAssembly? mechanism = null,
        MovementPath? path = null,
        int chainLinks = 0,
        double chainSpacingMm = 0d)
    {
        if (!Guard.IsFiniteValue(radiusMm) || radiusMm <= 0d)
            throw new DomainValidationException("A piece radius must be greater than zero.", nameof(radiusMm));

        Centre = centre ?? throw new ArgumentNullException(nameof(centre));
        RadiusMm = radiusMm;
        Assembly = assembly;
        Mechanism = mechanism;
        Path = path;
        ChainLinks = chainLinks;
        ChainSpacingMm = chainSpacingMm;
    }
}

/// <summary>What applying a plan produced, including what it could not do and why.</summary>
public sealed record AnimationPlanOutcome
{
    internal AnimationPlanOutcome(AnimationTimeline? timeline, IReadOnlyList<string> refusals, IReadOnlyList<string> notes)
    {
        Timeline = timeline;
        Refusals = refusals;
        Notes = notes;
    }

    /// <summary>The sequence, or null when nothing could be built.</summary>
    public AnimationTimeline? Timeline { get; }

    /// <summary>Steps that could not be turned into motion, each with the reason.</summary>
    public IReadOnlyList<string> Refusals { get; }

    /// <summary>What the built sequence does, for the user to read against what they approved.</summary>
    public IReadOnlyList<string> Notes { get; }

    public bool Succeeded => Timeline is not null;

    /// <summary>Whether some of the approved steps were built and some were not.</summary>
    public bool IsPartial => Timeline is not null && Refusals.Count > 0;

    public static AnimationPlanOutcome Refused(string reason) =>
        new(null, new[] { reason }, Array.Empty<string>());
}

/// <summary>
/// Turns an approved plan into a timeline.
///
/// <para><b>Where a plan becomes motion.</b> This is the only type that converts a <see cref="AnimationPlan"/> into an
/// <see cref="AnimationTimeline"/>. It is called after the user approves, and it maps each <see cref="AnimationPlanOperation"/> onto one
/// of the hand-written sequence builders — never onto generated code, a script, or an expression. A plan cannot invent an operation
/// that is not in the enum, and every member of the enum has a branch here written by a person.</para>
///
/// <para><b>What it refuses.</b> A step that needs data the context does not carry (an explode with no assembly, an open with no
/// mechanism, a path move with no path) is refused with a sentence naming what is missing. Refusing is the correct behaviour: inventing
/// a plausible arrangement of parts the user never described would produce an animation of a design that does not exist.</para>
/// </summary>
public static class AnimationPlanApplication
{
    /// <summary>
    /// Applies an approved plan.
    ///
    /// <para>The result may be partial. A plan with a turntable and an explode, where the design has no defined assembly, produces the
    /// turntable and refuses the explode — and says so. It does not silently drop the explode, because a user who approved two steps
    /// and got one needs to know which.</para>
    /// </summary>
    public static AnimationPlanOutcome Apply(
        AnimationPlan plan,
        AnimationPlanContext context,
        AnimationTime time,
        string timelineId,
        string timelineName)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (time is null) throw new ArgumentNullException(nameof(time));

        if (!plan.HasWork)
            return AnimationPlanOutcome.Refused("The plan has no steps, so there is nothing to build.");

        var refusals = new List<string>();
        var notes = new List<string>();

        // A plan may name several motions. The first one that produces a sequence wins, and the rest are reported as not built,
        // rather than several timelines being silently merged into one that does none of them properly.
        AnimationTimeline? built = null;

        foreach (var step in plan.Steps.OrderBy(step => step.Order))
        {
            var outcome = Build(step, context, time, timelineId, timelineName);

            if (outcome is null)
            {
                refusals.Add(DescribeRefusal(step, context));
                continue;
            }

            if (built is null)
            {
                built = outcome;
                notes.Add(step.Description);
            }
            else
            {
                refusals.Add(
                    $"'{step.Description}' was approved but not built: this build applies one motion per sequence. " +
                    "Add it as a second sequence, or approve it on its own.");
            }
        }

        if (built is null)
            return new AnimationPlanOutcome(null, refusals, notes);

        // The plan's own honesty requirement travels with the sequence, so no UI can show it without the caveat.
        var noted = built.WithNotes(
            built.Notes is null
                ? AnimationPlan.PhysicalClaimRefusal
                : built.Notes + " " + AnimationPlan.PhysicalClaimRefusal);

        return new AnimationPlanOutcome(noted, refusals, notes);
    }

    /// <summary>
    /// Builds one step, or returns null when the context cannot support it.
    ///
    /// One branch per allow-listed operation; nothing here interprets a string.
    /// </summary>
    private static AnimationTimeline? Build(
        AnimationPlanStep step,
        AnimationPlanContext context,
        AnimationTime time,
        string timelineId,
        string timelineName)
    {
        switch (step.Operation)
        {
            case AnimationPlanOperation.Turntable:
                return CameraAnimation.BuildTurntable(
                    context.Centre, context.RadiusMm, time, timelineId, timelineName);

            case AnimationPlanOperation.CameraWalkaround:
                return CameraAnimation.BuildWalkaround(
                    context.Centre, context.RadiusMm, time, timelineId, timelineName);

            case AnimationPlanOperation.CloseUp:
                return CameraAnimation.BuildGemstoneCloseUp(
                    context.Centre,
                    Math.Max(0.5d, context.RadiusMm * 0.15d),
                    time, timelineId, timelineName);

            case AnimationPlanOperation.Explode:
                // The assembly's own distance is what the user set when they generated it; overriding it here would animate a
                // separation the user did not ask for.
                return context.Assembly is null
                    ? null
                    : ExplosionSequence.Build(context.Assembly, time, timelineId, timelineName);

            case AnimationPlanOperation.OpenJoints:
                if (context.Mechanism is { Joints.Count: > 0 })
                    return MechanicalMovementSequencer.BuildCycle(
                        context.Mechanism, time, timelineId, timelineName);

                return null;

            case AnimationPlanOperation.MoveAlongPath:
                return context.Path is null || context.ChainLinks < 1
                    ? null
                    : ChainArticulation.BuildSequence(
                        context.Path,
                        context.ChainLinks,
                        Math.Max(0.1d, context.ChainSpacingMm),
                        time,
                        timelineId,
                        timelineName);

            default:
                // SetDuration, AddMarker and ToggleVisibility are edits to a sequence rather than a sequence of their own. They are
                // reported as not built rather than pretended to have been applied to something that does not exist yet.
                return null;
        }
    }

    /// <summary>The refusal for a step, naming exactly what the design would need to have.</summary>
    private static string DescribeRefusal(AnimationPlanStep step, AnimationPlanContext context) =>
        step.Operation switch
        {
            AnimationPlanOperation.Explode =>
                $"'{step.Description}' was approved but not built: the design has no assembly definition, so there are no parts to " +
                "separate. Define the assembly's parts first.",
            AnimationPlanOperation.OpenJoints =>
                $"'{step.Description}' was approved but not built: the design has no mechanical joints defined, so there is nothing " +
                "to open. Define the hinge, clasp or lid first.",
            AnimationPlanOperation.MoveAlongPath =>
                context.Path is null
                    ? $"'{step.Description}' was approved but not built: no movement path was drawn, so there is no route for the part " +
                      "to travel."
                    : $"'{step.Description}' was approved but not built: the path has no chain defined on it, so no link would move.",
            _ =>
                $"'{step.Description}' was approved but not built: it is an edit to an existing sequence rather than a sequence of " +
                "its own, and this build applies one motion per sequence."
        };
}
