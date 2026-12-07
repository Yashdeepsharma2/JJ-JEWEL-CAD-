using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Domain.Animation;

/// <summary>One link in a simplified chain.</summary>
public sealed record ChainLink
{
    private ChainLink(string id, int index, double positionAlongPath, double swingDegrees)
    {
        Id = id;
        Index = index;
        PositionAlongPath = positionAlongPath;
        SwingDegrees = swingDegrees;
    }

    public string Id { get; }

    /// <summary>The link's order in the chain, from the fixed end.</summary>
    public int Index { get; }

    /// <summary>Where the link sits along the movement path, as a fraction. A link further from the anchor lags behind.</summary>
    public double PositionAlongPath { get; }

    /// <summary>
    /// How far the link is currently swung from the path direction.
    ///
    /// A cosmetic lag, not a physical angle: it makes a chain read as a chain rather than a rigid rod. Nothing computes it from
    /// forces, masses or constraint solving.
    /// </summary>
    public double SwingDegrees { get; }

    public static ChainLink Create(string id, int index, double positionAlongPath, double swingDegrees) =>
        new(
            ValidationFinding.Require(id, nameof(id), 160),
            index,
            positionAlongPath < 0d ? 0d : (positionAlongPath > 1d ? 1d : positionAlongPath),
            swingDegrees);
}

/// <summary>
/// Moves a chain of links along a path as a simplified articulated sequence.
///
/// <para><b>What this genuinely is.</b> Each link is placed along the path with a small index-dependent lag and a small swing, so a
/// necklace appears to flow rather than slide as one piece. It is a presentation device and it looks convincing.</para>
///
/// <para><b>What this is not, and must be labelled as in the UI.</b> It is <b>not</b> a physical simulation. The links do not
/// constrain each other, no joint is solved, gravity is not applied, there is no collision between links, and the chain does not
/// hang. A real chain's shape is the solution to a constraint problem that this deliberately does not attempt. Specifically, the
/// preview does not claim:</para>
/// <list type="bullet">
/// <item>that the chain would hang the way it is shown;</item>
/// <item>that a link would rotate as shown;</item>
/// <item>that the chain's length is conserved under motion;</item>
/// <item>that two links would not overlap.</item>
/// </list>
///
/// <para>Those are properties of a physical simulation, and claiming them from a keyframe interpolation would be exactly the kind of
/// false assurance this project forbids. The disclaimer is a constant on this type so no view can render a chain preview without
/// it.</para>
/// </summary>
public static class ChainArticulation
{
    /// <summary>The statement every chain preview must display.</summary>
    public const string SimplifiedBehaviourDisclaimer =
        "This is a simplified articulated preview. The links are placed along a path with a cosmetic lag and swing; no physical " +
        "constraint is solved, the chain does not hang under gravity, links do not collide, and the chain's length is not conserved. " +
        "It shows a design moving, not how a chain would behave. A real hanging behaviour needs a physical simulation, which this " +
        "is not.";

    /// <summary>Links further than this fraction behind the lead look detached, so the lag is clamped.</summary>
    public const double MaximumLagFraction = 0.25d;

    /// <summary>
    /// Places a chain of links along a path at a fraction of its travel.
    ///
    /// The lead link is at the travel fraction; each subsequent link trails by a small, constant amount. That is the whole model.
    /// </summary>
    public static IReadOnlyList<ChainLink> Place(
        MovementPath path,
        int linkCount,
        double travelFraction,
        double linkSpacingMm,
        string idPrefix = "link")
    {
        if (path is null) throw new ArgumentNullException(nameof(path));

        if (linkCount < 1)
            throw new DomainValidationException("A chain needs at least one link.", nameof(linkCount));

        if (linkCount > 2000)
            throw new DomainValidationException("A chain holds at most 2000 links in a preview.", nameof(linkCount));

        if (!Guard.IsFiniteValue(linkSpacingMm) || linkSpacingMm <= 0d)
            throw new DomainValidationException("Link spacing must be greater than zero.", nameof(linkSpacingMm));

        var problems = path.Validate();
        if (problems.Count > 0)
            throw new DomainValidationException(
                "The movement path cannot carry a chain: " + string.Join(" ", problems),
                nameof(path));

        // How much of the path one link occupies, as a fraction. If the chain is longer than the path the links overlap along it,
        // which is a real limitation of the preview and is why the lag is clamped rather than growing without bound.
        var pathLength = path.LengthMm;
        var fractionPerLink = pathLength <= 0d ? 0d : linkSpacingMm / pathLength;
        var lag = Math.Min(fractionPerLink * (linkCount - 1), MaximumLagFraction);

        var links = new List<ChainLink>(linkCount);

        for (var index = 0; index < linkCount; index++)
        {
            // The lead link is index 0 and travels furthest; each one behind it trails by a share of the total lag.
            var trail = linkCount <= 1 ? 0d : lag * index / (linkCount - 1);
            var position = travelFraction - trail;

            // A link behind the start of the path would be placed off it. Clamping to 0 stacks the links at the path start, which
            // is visible and honest about the simplification rather than putting them where no path exists.
            position = position < 0d ? 0d : (position > 1d ? 1d : position);

            // A small alternating swing, decaying along the chain, for the flow. Deterministic in the index, so the same frame
            // always produces the same pose.
            var swing = 6d * Math.Sin(index * 1.1d) * (1d - (index / (double)linkCount));

            links.Add(ChainLink.Create(idPrefix + ".link." + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                index, position, swing));
        }

        return Array.AsReadOnly(links.ToArray());
    }

    /// <summary>
    /// Builds a timeline that runs a chain along its path.
    ///
    /// One track per link, each targeting that link's own component, so a link can be retimed or removed without rebuilding the
    /// chain. Positions are absolute offsets from each link's designed position, which is why the first keyframe is zero.
    /// </summary>
    public static AnimationTimeline BuildSequence(
        MovementPath path,
        int linkCount,
        double linkSpacingMm,
        AnimationTime time,
        string timelineId,
        string timelineName,
        bool closed = false)
    {
        if (time is null) throw new ArgumentNullException(nameof(time));

        if (!closed)
        {
            // Unclosed is the default and the common case; keeping the parameter documents why the loop flag exists on the
            // timeline rather than here.
        }

        var tracks = new List<AnimationTrack>();
        var startPlacement = Place(path, linkCount, 0d, linkSpacingMm);
        var endPlacement = Place(path, linkCount, 1d, linkSpacingMm);

        for (var index = 0; index < linkCount; index++)
        {
            var start = startPlacement[index];
            var end = endPlacement[index];

            // Offsets relative to each link's own designed position, so the sequence does not teleport a chain drawn somewhere else
            // onto the path — the user is asked to draw the path where the chain is.
            var startOffset = AnimationVector.Zero;
            var endOffset = (path.PositionAt(end.PositionAlongPath) - path.PositionAt(start.PositionAlongPath));

            var frames = new List<AnimationKeyframe>
            {
                AnimationKeyframe.Create(0, AnimationInterpolation.Smooth, position: startOffset),
                AnimationKeyframe.Create(time.LastFrame, AnimationInterpolation.Smooth, position: endOffset)
            };

            tracks.Add(AnimationTrack.Create(
                timelineId + ".chain." + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "Chain link " + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                AnimationTrackTarget.Component,
                start.Id,
                frames));
        }

        return AnimationTimeline.Create(
            timelineId,
            timelineName,
            time,
            tracks,
            loop: closed,
            notes: SimplifiedBehaviourDisclaimer);
    }
}
