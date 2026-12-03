namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// One step in a template's version history: how a configuration saved at <see cref="FromVersion"/> becomes valid at
/// <see cref="ToVersion"/>.
///
/// A migration is a pure function over a configuration. It cannot read a file, call a service or consult the clock,
/// because a migration that depends on the outside world produces different results on different days — and the whole
/// point of migration is that a saved design reopens looking the way it was saved.
/// </summary>
public sealed class TemplateMigration
{
    private readonly Func<TemplateConfiguration, TemplateMigrationResult> _apply;

    public TemplateMigration(
        int fromVersion,
        int toVersion,
        string description,
        Func<TemplateConfiguration, TemplateMigrationResult> apply)
    {
        if (fromVersion < 1)
            throw new DomainValidationException("A migration must start at version 1 or later.", nameof(fromVersion));
        if (toVersion != fromVersion + 1)
            throw new DomainValidationException(
                "A migration must advance exactly one version; a jump would hide the step that was skipped.",
                nameof(toVersion));
        _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        FromVersion = fromVersion;
        ToVersion = toVersion;
        Description = Guard.Required(description, nameof(description), 300);
    }

    public int FromVersion { get; }

    public int ToVersion { get; }

    public string Description { get; }

    public TemplateMigrationResult Apply(TemplateConfiguration configuration) => _apply(configuration);

    /// <summary>Renames a parameter, keeping its value. The commonest migration by far.</summary>
    public static TemplateMigration Rename(
        int fromVersion, int toVersion, string oldName, string newName, string? description = null) =>
        new(fromVersion, toVersion,
            description ?? $"Renamed '{oldName}' to '{newName}'.",
            configuration =>
            {
                if (!configuration.Has(oldName)) return TemplateMigrationResult.Unchanged(configuration);
                if (configuration.Has(newName))
                    return TemplateMigrationResult.Failed(
                        $"Cannot rename '{oldName}' to '{newName}': the new name already exists.");

                var value = configuration.Parameter(oldName)!.Value;
                var schema = configuration.Parameter(oldName)!.Schema;
                var rebuilt = configuration.Parameters
                    .Select(parameter => string.Equals(parameter.Name, oldName, StringComparison.Ordinal)
                        ? new TemplateParameter(schema.WithName(newName, newName), value)
                        : parameter)
                    .ToArray();
                return TemplateMigrationResult.Migrated(new TemplateConfiguration(rebuilt));
            });

    /// <summary>
    /// Introduces a parameter that did not exist before, at its schema default. Used when a later version of a template
    /// exposes a control the earlier one did not.
    /// </summary>
    public static TemplateMigration Introduce(
        int fromVersion, int toVersion, TemplateParameterSchema schema, string? description = null) =>
        new(fromVersion, toVersion,
            description ?? $"Added parameter '{schema.Name}'.",
            configuration =>
            {
                if (configuration.Has(schema.Name)) return TemplateMigrationResult.Unchanged(configuration);
                var added = configuration.Parameters
                    .Append(new TemplateParameter(schema, schema.DefaultValue))
                    .ToArray();
                return TemplateMigrationResult.Migrated(new TemplateConfiguration(added));
            });

    /// <summary>
    /// Retires a parameter, dropping it and its stored value. Refused when another parameter still depends on the value,
    /// which the caller signals by supplying the dependent names.
    /// </summary>
    public static TemplateMigration Retire(
        int fromVersion, int toVersion, string name, IEnumerable<string>? dependents = null,
        string? description = null) =>
        new(fromVersion, toVersion,
            description ?? $"Retired parameter '{name}'.",
            configuration =>
            {
                if (!configuration.Has(name)) return TemplateMigrationResult.Unchanged(configuration);
                var blocking = (dependents ?? Array.Empty<string>())
                    .Where(configuration.Has).ToArray();
                if (blocking.Length > 0)
                    return TemplateMigrationResult.Failed(
                        $"Cannot retire '{name}' while {string.Join(", ", blocking)} still depend on it.");
                var remaining = configuration.Parameters
                    .Where(parameter => !string.Equals(parameter.Name, name, StringComparison.Ordinal))
                    .ToArray();
                if (remaining.Length == 0)
                    return TemplateMigrationResult.Failed(
                        $"Cannot retire '{name}': a template must keep at least one parameter.");
                return TemplateMigrationResult.Migrated(new TemplateConfiguration(remaining));
            });

    /// <summary>Rescales a numeric parameter, for when a unit or a convention changed between versions.</summary>
    public static TemplateMigration Rescale(
        int fromVersion, int toVersion, string name, double factor, string? description = null) =>
        new(fromVersion, toVersion,
            description ?? $"Rescaled '{name}' by {factor}.",
            configuration =>
            {
                if (!configuration.Has(name)) return TemplateMigrationResult.Unchanged(configuration);
                if (!Guard.IsFiniteValue(factor) || factor <= 0d)
                    return TemplateMigrationResult.Failed("A rescale factor must be positive and finite.");

                var parameter = configuration.Parameter(name)!;
                var scaled = parameter.Value.Kind switch
                {
                    ParametricParameterKind.Number => ParametricParameterValue.FromNumber(parameter.Value.Number * factor),
                    ParametricParameterKind.Length =>
                        ParametricParameterValue.FromLength(Length.From(parameter.Value.Number * factor, LengthUnit.Millimeters)),
                    _ => null
                };
                if (scaled is null)
                    return TemplateMigrationResult.Failed($"'{name}' is not numeric and cannot be rescaled.");

                var change = configuration.SetValue(name, scaled);
                return change.IsValid && change.Changed is not null
                    ? TemplateMigrationResult.Migrated(change.Changed)
                    : TemplateMigrationResult.Failed(change.Error ?? $"'{name}' did not change.");
            });
}

/// <summary>The outcome of applying one migration: the new configuration, or why the migration could not run.</summary>
public sealed record TemplateMigrationResult(TemplateConfiguration? Configuration, string? Error, bool Applied)
{
    public bool Succeeded => Error is null;

    public static TemplateMigrationResult Migrated(TemplateConfiguration configuration) =>
        new(configuration ?? throw new ArgumentNullException(nameof(configuration)), null, true);

    public static TemplateMigrationResult Unchanged(TemplateConfiguration configuration) =>
        new(configuration ?? throw new ArgumentNullException(nameof(configuration)), null, false);

    public static TemplateMigrationResult Failed(string error) =>
        new(null, Guard.Required(error, nameof(error), 400), false);
}

/// <summary>
/// The migration chain for one template id.
///
/// Applied in order from the recorded version to the current one. A gap in the chain is refused rather than skipped: a
/// configuration that jumped from v1 to v4 without the v2 and v3 steps would be missing every parameter those versions
/// added, and would look migrated while being wrong.
/// </summary>
public sealed class TemplateMigrationChain
{
    public const int MaximumMigrations = 64;

    private readonly Dictionary<int, TemplateMigration> _fromVersion = new();

    public TemplateMigrationChain(string templateId, IEnumerable<TemplateMigration> migrations)
    {
        TemplateId = Guard.Required(templateId, nameof(templateId), 64);
        if (migrations is null) throw new ArgumentNullException(nameof(migrations));
        foreach (var migration in migrations)
        {
            if (migration is null) throw new ArgumentException("A migration cannot be null.", nameof(migrations));
            if (_fromVersion.ContainsKey(migration.FromVersion))
                throw new DomainValidationException(
                    $"Template '{templateId}' already has a migration from version {migration.FromVersion}.",
                    nameof(migrations));
            _fromVersion[migration.FromVersion] = migration;
        }
        if (_fromVersion.Count > MaximumMigrations)
            throw new DomainValidationException(
                $"A template cannot carry more than {MaximumMigrations} migrations.", nameof(migrations));
    }

    public string TemplateId { get; }

    public int HighestVersion =>
        _fromVersion.Count == 0 ? 1 : _fromVersion.Values.Max(migration => migration.ToVersion);

    public IReadOnlyList<TemplateMigration> Migrations =>
        _fromVersion.Values.OrderBy(migration => migration.FromVersion).ToArray();

    /// <summary>
    /// Brings a configuration from <paramref name="fromVersion"/> to <paramref name="toVersion"/>.
    ///
    /// Every step is applied in turn, and the first failure stops the chain and reports itself. Partially migrated
    /// configurations are never returned: a half-migrated design is worse than a design that would not open, because the
    /// user would edit it and save the damage.
    /// </summary>
    public TemplateMigrationOutcome Migrate(TemplateConfiguration configuration, int fromVersion, int toVersion)
    {
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (fromVersion < 1 || toVersion < 1)
            return TemplateMigrationOutcome.Failed(
                $"Versions must be 1 or later (asked for {fromVersion} to {toVersion}).");
        if (toVersion < fromVersion)
            return TemplateMigrationOutcome.Failed(
                $"Cannot migrate backwards from version {fromVersion} to {toVersion}. Open the design in the " +
                "application version that saved it.");
        if (toVersion == fromVersion)
            return TemplateMigrationOutcome.AlreadyCurrent(configuration, fromVersion);

        var current = configuration;
        var applied = new List<string>();

        for (var version = fromVersion; version < toVersion; version++)
        {
            if (!_fromVersion.TryGetValue(version, out var migration))
                return TemplateMigrationOutcome.Failed(
                    $"No migration is registered from version {version} of '{TemplateId}'. The design cannot be " +
                    "opened at this version; install the application version that can upgrade it.");

            var result = migration.Apply(current);
            if (!result.Succeeded)
                return TemplateMigrationOutcome.Failed(
                    $"Migrating '{TemplateId}' from version {version} failed: {result.Error}");
            if (result.Configuration is not null) current = result.Configuration;
            if (result.Applied) applied.Add(migration.Description);
        }

        return TemplateMigrationOutcome.Migrated(current, fromVersion, toVersion, applied);
    }
}

/// <summary>The result of a migration chain: the upgraded configuration, or the reason it stopped.</summary>
public sealed record TemplateMigrationOutcome(
    TemplateConfiguration? Configuration,
    string? Error,
    int FromVersion,
    int ToVersion,
    IReadOnlyList<string> AppliedSteps)
{
    public bool Succeeded => Error is null;

    public bool Changed => AppliedSteps.Count > 0;

    /// <summary>A user-facing summary, so the browser can tell the customer their saved design was updated.</summary>
    public string Summary => !Succeeded
        ? Error!
        : Changed
            ? $"Updated from version {FromVersion} to {ToVersion}: {string.Join(" ", AppliedSteps)}"
            : $"Already at version {ToVersion}.";

    public static TemplateMigrationOutcome AlreadyCurrent(TemplateConfiguration configuration, int version) =>
        new(configuration, null, version, version, Array.Empty<string>());

    public static TemplateMigrationOutcome Migrated(
        TemplateConfiguration configuration, int fromVersion, int toVersion, IReadOnlyList<string> applied) =>
        new(configuration, null, fromVersion, toVersion, applied);

    public static TemplateMigrationOutcome Failed(string error) =>
        new(null, Guard.Required(error, nameof(error), 400), 0, 0, Array.Empty<string>());
}
