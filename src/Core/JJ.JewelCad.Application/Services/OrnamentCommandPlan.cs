using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>
/// The only ornament operations an AI or automation is permitted to request. This is a closed set: a model cannot emit
/// free-form geometry, a script, or a Rhino call. It can only name one of these builders with validated parameters, and
/// the resulting plan is re-validated by the domain before anything reaches Rhino.
/// </summary>
public enum OrnamentCommandKind
{
    CreateEarring = 0,
    CreatePendant = 1,
    CreateNecklace = 2,
    CreateClasp = 3,
    PaveStones = 4,
    RepeatComponent = 5,
    ConnectComponents = 6
}

/// <summary>One typed, allow-listed step in an ornament plan.</summary>
public sealed class OrnamentCommand
{
    public OrnamentCommand(OrnamentCommandKind kind, string targetComponentId,
        IReadOnlyDictionary<string, string>? parameters = null,
        IReadOnlyDictionary<string, int>? counts = null,
        IReadOnlyDictionary<string, bool>? flags = null)
    {
        if (!Enum.IsDefined(typeof(OrnamentCommandKind), kind))
            throw new DomainValidationException("The ornament command kind is unsupported.", nameof(kind));
        Kind = kind;
        TargetComponentId = Guard.StableId(targetComponentId, nameof(targetComponentId));
        Parameters = OrnamentCommandPlan.Normalise(parameters, 40, "parameters");
        Counts = OrnamentCommandPlan.NormaliseCounts(counts, 20);
        Flags = OrnamentCommandPlan.NormaliseFlags(flags, 20);
        foreach (var pair in Parameters)
        {
            if (!OrnamentCommandPlan.IsNumeric(pair.Value))
                throw new DomainValidationException(
                    $"The parameter '{pair.Key}' must be a number to be accepted by a typed command.",
                    nameof(parameters));
        }
    }

    public OrnamentCommandKind Kind { get; }
    public string TargetComponentId { get; }
    public IReadOnlyDictionary<string, string> Parameters { get; }
    public IReadOnlyDictionary<string, int> Counts { get; }
    public IReadOnlyDictionary<string, bool> Flags { get; }

    public double Number(string key, double fallback) =>
        Parameters.TryGetValue(key, out var text) &&
        double.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    public int Count(string key, int fallback) => Counts.TryGetValue(key, out var value) ? value : fallback;

    public bool Flag(string key, bool fallback) => Flags.TryGetValue(key, out var value) ? value : fallback;

    public string? Text(string key) => Parameters.TryGetValue(key, out var value) ? value : null;
}

/// <summary>
/// A validated ornament plan: an ordered list of typed commands against a design, with every step resolved into a real
/// domain configuration and measured against the engine before the plan is offered to the user.
/// </summary>
public sealed class OrnamentCommandPlan
{
    public const int MaximumSteps = 64;

    public OrnamentCommandPlan(string planId, string designId, OrnamentCategory category,
        IEnumerable<OrnamentCommand> commands, string requestedBy)
    {
        PlanId = Guard.StableId(planId, nameof(planId));
        DesignId = Guard.Required(designId, nameof(designId), 160);
        if (!Enum.IsDefined(typeof(OrnamentCategory), category))
            throw new DomainValidationException("The ornament category is unsupported.", nameof(category));
        Category = category;
        RequestedBy = Guard.Required(requestedBy, nameof(requestedBy), 200);
        var list = commands?.ToList() ?? throw new ArgumentNullException(nameof(commands));
        if (list.Count is < 1 or > MaximumSteps)
            throw new DomainValidationException(
                $"An ornament plan must contain between 1 and {MaximumSteps} typed commands.", nameof(commands));

        // Two commands writing the same component is ambiguous, so a plan is one command per target.
        var targets = new HashSet<string>(list.Select(command => command.TargetComponentId), StringComparer.Ordinal);
        if (targets.Count != list.Count)
            throw new DomainValidationException(
                "Each ornament plan command must target a distinct component identifier.", nameof(commands));

        Commands = list.AsReadOnly();
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public string PlanId { get; }
    public string DesignId { get; }
    public OrnamentCategory Category { get; }
    public string RequestedBy { get; }
    public DateTimeOffset CreatedAt { get; }
    public IReadOnlyList<OrnamentCommand> Commands { get; }

    internal static IReadOnlyDictionary<string, string> Normalise(
        IReadOnlyDictionary<string, string>? source, int maximum, string name)
    {
        if (source is null) return new Dictionary<string, string>(StringComparer.Ordinal);
        if (source.Count > maximum)
            throw new DomainValidationException($"At most {maximum} {name} are accepted.", name);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in source)
        {
            if ((pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || pair.Key.Length > 40)
                throw new DomainValidationException($"A {name} key must be 1-40 characters.", name);
            if (pair.Value is null || pair.Value.Length > 120)
                throw new DomainValidationException($"The {name} value for '{pair.Key}' must be 1-120 characters.", name);
            if (!result.TryAdd(pair.Key, pair.Value))
                throw new DomainValidationException($"The {name} key '{pair.Key}' is duplicated.", name);
        }
        return result;
    }

    internal static IReadOnlyDictionary<string, int> NormaliseCounts(IReadOnlyDictionary<string, int>? source, int maximum)
    {
        if (source is null) return new Dictionary<string, int>(StringComparer.Ordinal);
        if (source.Count > maximum)
            throw new DomainValidationException($"At most {maximum} counts are accepted.", "counts");
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var pair in source)
        {
            if ((pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || pair.Key.Length > 40)
                throw new DomainValidationException("A count key must be 1-40 characters.", "counts");
            if (pair.Value is < 0 or > 100_000)
                throw new DomainValidationException($"The count '{pair.Key}' must be within [0, 100000].", "counts");
            if (!result.TryAdd(pair.Key, pair.Value))
                throw new DomainValidationException($"The count key '{pair.Key}' is duplicated.", "counts");
        }
        return result;
    }

    internal static IReadOnlyDictionary<string, bool> NormaliseFlags(IReadOnlyDictionary<string, bool>? source, int maximum)
    {
        if (source is null) return new Dictionary<string, bool>(StringComparer.Ordinal);
        if (source.Count > maximum)
            throw new DomainValidationException($"At most {maximum} flags are accepted.", "flags");
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var pair in source)
        {
            if ((pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || pair.Key.Length > 40)
                throw new DomainValidationException("A flag key must be 1-40 characters.", "flags");
            if (!result.TryAdd(pair.Key, pair.Value))
                throw new DomainValidationException($"The flag key '{pair.Key}' is duplicated.", "flags");
        }
        return result;
    }

    internal static bool IsNumeric(string value) =>
        double.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out _);
}
