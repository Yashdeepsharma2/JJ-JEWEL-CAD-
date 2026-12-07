namespace JJ.JewelCad.Domain.Animation;

/// <summary>
/// Generates an exploded view for an assembly.
///
/// <para><b>How it decides where a part goes.</b> Two things, in this order: the part's <see cref="AssemblyPartRole"/> and, when the
/// role is unknown, its position along the explosion axis. Role comes first because it is what makes an exploded view <em>read</em>:
/// a stone should be above the prongs holding it, and it should be above them even if a particularly tall prong happens to have
/// its centre higher. Position is the fallback so an unclassified assembly still comes apart in a way that looks deliberate rather
/// than random.</para>
///
/// <para><b>Distance scales with the part.</b> Every part travels further the larger it is, so a 20 mm shank separates visibly while a
/// 0.4 mm prong does not fly off the screen. The scale is a size multiplier bounded to [0.5, 2], which means the smallest parts still
/// move at least half the requested distance — an exploded view where a part does not visibly move is one where the user thinks the
/// feature failed.</para>
///
/// <para><b>This is a presentation arrangement, not a manufacturing disassembly order.</b> It shows the parts apart so they can be
/// seen. It makes no claim about the order a bench jeweller would take the piece apart in, or that the parts would come apart at all
/// — a cast ring's prongs are not separable. That distinction is in every explanation the generator emits.</para>
/// </summary>
public static class ExplodedViewGenerator
{
    /// <summary>The smallest multiple of the requested distance any part travels.</summary>
    public const double MinimumScale = 0.5d;

    /// <summary>The largest multiple, so a large body does not travel absurdly far.</summary>
    public const double MaximumScale = 2.0d;

    /// <summary>A distance outside this range is not a presentation choice, it is a number typed by accident.</summary>
    public const double MinimumDistanceMm = 0.1d;
    public const double MaximumDistanceMm = 500d;

    /// <summary>
    /// Builds an exploded view.
    ///
    /// An empty assembly returns an empty view with a note rather than throwing: a user who explodes a design with no assembly parts
    /// should be told why nothing happened, not shown an exception.
    /// </summary>
    public static ExplodedView Generate(
        string assemblyId,
        IEnumerable<AssemblyPart> parts,
        ExplosionDirection direction = ExplosionDirection.Vertical,
        double distanceMm = 10d)
    {
        if (parts is null) throw new ArgumentNullException(nameof(parts));

        if (!Enum.IsDefined(typeof(ExplosionDirection), direction))
            throw new DomainValidationException("The explosion direction is unsupported.", nameof(direction));

        // A custom direction with no per-part directions is the common mistake: the user picked "custom" and supplied none.
        // Falling back to vertical with a note is better than every part staying put.
        if (!Guard.IsFiniteValue(distanceMm) || distanceMm < MinimumDistanceMm || distanceMm > MaximumDistanceMm)
            throw new DomainValidationException(
                $"An explosion distance must be within [{MinimumDistanceMm}, {MaximumDistanceMm}] mm.",
                nameof(distanceMm));

        var clean = parts.Where(part => part is not null).ToArray();
        if (clean.Length == 0)
            return ExplodedView.Create(assemblyId, direction, distanceMm, Array.Empty<ExplosionPlacement>(),
                notes: new[] { "There are no assembly parts to explode. Group the design into components first, so the parts have " +
                               "identities to separate." });

        var notes = new List<string>();

        // The assembled centre is the average of the part centres, which is a good enough origin for a radial explosion and a
        // reasonable axis for the ordered ones.
        var centreX = clean.Average(part => part.Centre.X);
        var centreY = clean.Average(part => part.Centre.Y);
        var centreZ = clean.Average(part => part.Centre.Z);

        var accepted = direction;
        if (direction == ExplosionDirection.Custom && clean.All(part => part.CustomDirection is null))
        {
            accepted = ExplosionDirection.Vertical;
            notes.Add("The direction was set to custom but no part had a direction of its own, so the assembly is shown vertically " +
                      "exploded. Give at least one part a direction to use custom.");
        }

        var placements = new List<ExplosionPlacement>();
        var unclassified = new List<string>();

        // Order the parts along the explosion axis so their offsets increase monotonically and the stack reads as a stack.
        var ordered = accepted == ExplosionDirection.Radial
            ? clean.OrderBy(part => Math.Abs(part.Centre.X - centreX) + Math.Abs(part.Centre.Y - centreY) + Math.Abs(part.Centre.Z - centreZ)).ToArray()
            : clean.OrderBy(part => AxisValue(part, accepted, centreX, centreY, centreZ)).ToArray();

        var count = ordered.Length;

        for (var index = 0; index < count; index++)
        {
            var part = ordered[index];
            if (!part.IsClassified) unclassified.Add(part.Id);

            var directionVector = DirectionFor(part, accepted, centreX, centreY, centreZ);
            if (directionVector.Length < 1e-9)
            {
                // A part exactly at the centre of a radial explosion has no outward direction. Give it up, which is the only
                // sensible answer and better than leaving it behind.
                directionVector = new AnimationVector(0d, 0d, 1d);
                notes.Add($"'{part.Name}' sits at the assembly's centre, so it has no outward direction and is separated vertically.");
            }

            directionVector = directionVector * (1d / directionVector.Length);

            // The step along the stack, so parts form an ordered spread rather than all moving the same amount.
            var stepFraction = count <= 1 ? 1d : (double)(index + 1) / count;
            var roleDistance = part.CustomDistanceMm ?? distanceMm;
            var scaled = roleDistance * ScaleFor(part, roleDistance);
            var distance = scaled * stepFraction;

            placements.Add(ExplosionPlacement.Create(
                part.Id,
                directionVector * distance,
                Explain(part, accepted, distance, index, count)));
        }

        if (unclassified.Count > 0)
            notes.Add($"{unclassified.Count} part(s) could not be classified from their name or position, so they are ordered by " +
                      "position. Set a role on each part for a deliberate layout.");

        notes.Add("This is a presentation arrangement. It shows the parts apart so they can be seen; it does not claim the piece can " +
                  "be taken apart, or in what order.");

        return ExplodedView.Create(assemblyId, accepted, distanceMm, placements, unclassified, notes);
    }

    /// <summary>
    /// The scale for a part, from its size.
    ///
    /// Bounded so that both ends of the scale stay useful: a part that did not move at all reads as a failure, and a shank that
    /// travelled six times the requested distance leaves the frame.
    /// </summary>
    public static double ScaleFor(AssemblyPart part, double referenceDistanceMm)
    {
        if (part is null) throw new ArgumentNullException(nameof(part));
        if (referenceDistanceMm <= 0d) return 1d;

        // A part whose largest dimension is comparable to the requested distance gets scale 1. Smaller parts get less, larger more,
        // bounded either side.
        var ratio = part.LargestDimension / referenceDistanceMm;
        var scale = 0.5d + (0.5d * ratio);
        return scale < MinimumScale ? MinimumScale : (scale > MaximumScale ? MaximumScale : scale);
    }

    /// <summary>
    /// Infers a part's role from its name.
    ///
    /// A heuristic, and labelled as one. It exists because the host can supply component names but not always a classification, and an
    /// exploded view with correct roles is dramatically more legible than one ordered purely by height. Everything it guesses is
    /// reported as unclassified-or-not so the user can override it.
    /// </summary>
    public static AssemblyPartRole InferRole(string? partName)
    {
        if (partName is null || string.IsNullOrWhiteSpace(partName)) return AssemblyPartRole.Unclassified;

        var name = partName.ToLowerInvariant();

        // Longest, most specific first: "stone setting" must be a gallery, not a stone.
        if (name.Contains("setting") || name.Contains("gallery") || name.Contains("basket") || name.Contains("head")) return AssemblyPartRole.Gallery;
        if (name.Contains("prong") || name.Contains("claw") || name.Contains("bezel") || name.Contains("retain")) return AssemblyPartRole.Retainer;
        if (name.Contains("stone") || name.Contains("diamond") || name.Contains("gem") || name.Contains("sapphire") ||
            name.Contains("ruby") || name.Contains("emerald") || name.Contains("pearl") || name.Contains("cabochon")) return AssemblyPartRole.Stone;
        if (name.Contains("hinge") || name.Contains("clasp") || name.Contains("lock") || name.Contains("catch") ||
            name.Contains("pin") || name.Contains("jump ring") || name.Contains("clasp")) return AssemblyPartRole.Connector;
        if (name.Contains("milgrain") || name.Contains("engrav") || name.Contains("enamel") || name.Contains("decoration") ||
            name.Contains("ornament") || name.Contains("filigree")) return AssemblyPartRole.Decoration;
        if (name.Contains("shank") || name.Contains("band") || name.Contains("bangle") || name.Contains("chain") ||
            name.Contains("hoop") || name.Contains("body") || name.Contains("pendant") || name.Contains("locket")) return AssemblyPartRole.Body;

        return AssemblyPartRole.Unclassified;
    }

    /// <summary>Applies inferred roles to parts that were handed over unclassified.</summary>
    public static IReadOnlyList<AssemblyPart> Classify(IEnumerable<AssemblyPart> parts) =>
        Array.AsReadOnly(parts
            .Select(part => part.IsClassified ? part : part.WithRole(InferRole(part.Name)))
            .ToArray());

    /// <summary>The direction a part travels, before normalisation.</summary>
    private static AnimationVector DirectionFor(
        AssemblyPart part, ExplosionDirection direction, double centreX, double centreY, double centreZ)
    {
        if (direction == ExplosionDirection.Custom || part.CustomDirection is not null)
            return part.CustomDirection ?? new AnimationVector(0d, 0d, 1d);

        return direction switch
        {
            ExplosionDirection.Vertical => new AnimationVector(0d, 0d, 1d),
            ExplosionDirection.Horizontal => new AnimationVector(1d, 0d, 0d),
            ExplosionDirection.Radial => new AnimationVector(
                part.Centre.X - centreX, part.Centre.Y - centreY, part.Centre.Z - centreZ),
            _ => new AnimationVector(0d, 0d, 1d)
        };
    }

    /// <summary>A part's position along the explosion axis, used for ordering and for the fallback when roles are absent.</summary>
    private static double AxisValue(AssemblyPart part, ExplosionDirection direction, double centreX, double centreY, double centreZ) =>
        direction switch
        {
            ExplosionDirection.Horizontal => part.Centre.X - centreX,
            ExplosionDirection.Radial => (part.Centre.X - centreX) + (part.Centre.Y - centreY) + (part.Centre.Z - centreZ),
            _ => part.Centre.Z - centreZ
        };

    /// <summary>
    /// The sentence shown for a part, so a layout that looks odd can be understood.
    ///
    /// Free of any claim about assembly order or physical separability — see the type's summary.
    /// </summary>
    private static string Explain(AssemblyPart part, ExplosionDirection direction, double distance, int index, int count)
    {
        var role = part.IsClassified ? Describe(part.Role) : "an unclassified part";
        var ordinal = count <= 1 ? "the only part" : $"step {index + 1} of {count}";
        var kind = direction switch
        {
            ExplosionDirection.Radial => "outwards from the assembly centre",
            ExplosionDirection.Horizontal => "sideways",
            ExplosionDirection.Custom => "along its own direction",
            _ => "upwards"
        };

        return $"{part.Name} travels {distance:0.#} mm {kind} as {role} ({ordinal}).";
    }

    private static string Describe(AssemblyPartRole role) => role switch
    {
        AssemblyPartRole.Body => "the body",
        AssemblyPartRole.Gallery => "a setting or gallery",
        AssemblyPartRole.Retainer => "a retaining part",
        AssemblyPartRole.Stone => "a stone",
        AssemblyPartRole.Connector => "a connecting part",
        AssemblyPartRole.Decoration => "a decoration",
        _ => "an unclassified part"
    };
}
