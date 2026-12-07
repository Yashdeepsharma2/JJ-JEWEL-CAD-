namespace JJ.JewelCad.Domain;

/// <summary>
/// Default setting engine: dispatches to the generator for the setting's family and keeps the last valid geometry per
/// setting id. A failed regeneration returns the previous model untouched — a broken parameter set can never destroy
/// geometry that already worked.
/// </summary>
public sealed class SettingEngine : ISettingEngine
{
    private readonly Dictionary<SettingCategory, ISettingGenerator> _generators;
    private readonly Dictionary<string, SettingGenerationResult> _lastValid = new(StringComparer.Ordinal);
    private readonly List<SettingDefinition> _lastValidDefinitions = new();

    public SettingEngine(IEnumerable<ISettingGenerator> generators)
    {
        if (generators is null) throw new ArgumentNullException(nameof(generators));
        _generators = new Dictionary<SettingCategory, ISettingGenerator>();
        foreach (var generator in generators)
        {
            if (generator is null) throw new ArgumentException("A generator cannot be null.", nameof(generators));
            if (_generators.ContainsKey(generator.Category))
                throw new DomainValidationException($"Two generators claim the {generator.Category} category.", nameof(generators));
            _generators.Add(generator.Category, generator);
        }
        if (_generators.Count == 0)
            throw new DomainValidationException("A setting engine requires at least one generator.", nameof(generators));
    }

    /// <summary>Engine with the five built-in families registered.</summary>
    public static SettingEngine CreateDefault() => new(new ISettingGenerator[]
    {
        new ProngSettingGenerator(),
        new BezelSettingGenerator(),
        new ChannelSettingGenerator(),
        new PaveSettingGenerator(),
        new AdvancedSettingGenerator()
    });

    public IReadOnlyList<ISettingGenerator> Generators => Array.AsReadOnly(_generators.Values.ToArray());

    public SettingRegenerationOutcome Generate(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));

        if (!_generators.TryGetValue(definition.Category, out var generator))
            return SettingRegenerationOutcome.Failed(definition, new[]
            {
                new GeometryValidationIssue("setting.generator.missing",
                    $"No generator is registered for the {definition.Category} family.", GeometryValidationSeverity.Error)
            });

        // Structural validation first: unknown categories, bad enums and out-of-range dimensions never reach geometry.
        if (definition.Configuration.Category != definition.Category)
            return SettingRegenerationOutcome.Failed(definition, new[]
            {
                new GeometryValidationIssue("setting.configuration.mismatch",
                    "The stored configuration does not belong to the setting's family.", GeometryValidationSeverity.Error)
            });

        SettingGenerationResult result;
        try
        {
            result = generator.Generate(definition);
        }
        catch (DomainValidationException exception)
        {
            return SettingRegenerationOutcome.Failed(definition, new[]
            {
                new GeometryValidationIssue("setting.generation.invalid", exception.Message, GeometryValidationSeverity.Error)
            });
        }

        if (!result.IsValid)
            return SettingRegenerationOutcome.Failed(definition, result.Issues);

        _lastValid[definition.Id] = result;
        var existing = _lastValidDefinitions.FindIndex(candidate => string.Equals(candidate.Id, definition.Id, StringComparison.Ordinal));
        if (existing >= 0) _lastValidDefinitions[existing] = definition;
        else _lastValidDefinitions.Add(definition);

        return SettingRegenerationOutcome.Success(definition, result);
    }

    public SettingGenerationResult? LastValidResult(string settingId)
    {
        if ((settingId is null || string.IsNullOrWhiteSpace(settingId))) return null;
        return _lastValid.TryGetValue(settingId, out var result) ? result : null;
    }

    /// <summary>The exact definition that produced the last valid geometry (the recovery point after a failed edit).</summary>
    public SettingDefinition? LastValidDefinition(string settingId)
    {
        if ((settingId is null || string.IsNullOrWhiteSpace(settingId))) return null;
        foreach (var definition in _lastValidDefinitions)
            if (string.Equals(definition.Id, settingId, StringComparison.Ordinal)) return definition;
        return null;
    }

    public bool NeedsRegeneration(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (definition.IsGeometryOutdated) return true;
        var last = LastValidDefinition(definition.Id);
        if (last is null) return true;
        if (last.Revision != definition.Revision) return true;
        return !string.Equals(last.Stone.StoneSignature, definition.Stone.StoneSignature, StringComparison.Ordinal);
    }

    /// <summary>Drops stored geometry (used when a setting is deleted from the design).</summary>
    public void Forget(string settingId)
    {
        if ((settingId is null || string.IsNullOrWhiteSpace(settingId))) return;
        _lastValid.Remove(settingId);
        _lastValidDefinitions.RemoveAll(candidate => string.Equals(candidate.Id, settingId, StringComparison.Ordinal));
    }
}
