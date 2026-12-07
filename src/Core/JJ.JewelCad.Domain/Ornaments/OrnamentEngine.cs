namespace JJ.JewelCad.Domain;

/// <summary>
/// Default ornament engine. Dispatches to generators by category and keeps the last valid geometry per component, so
/// a failed edit can never destroy a model that already worked — the same guarantee the setting engine makes.
/// </summary>
public sealed class OrnamentEngine : IOrnamentEngine
{
    public const string EngineVersion = "ornament-engine/1.0.0";
    public const int MaximumRetainedResults = 4096;

    private readonly List<IOrnamentGenerator> _generators = new();
    private readonly Dictionary<string, OrnamentGenerationResult> _lastValid = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OrnamentComponent> _lastValidComponents = new(StringComparer.Ordinal);

    public OrnamentEngine(IEnumerable<IOrnamentGenerator> generators)
    {
        if (generators is null) throw new ArgumentNullException(nameof(generators));
        foreach (var generator in generators)
        {
            if (generator is null) throw new ArgumentException("A generator cannot be null.", nameof(generators));
            _generators.Add(generator);
        }
        if (_generators.Count == 0)
            throw new DomainValidationException("An ornament engine requires at least one generator.", nameof(generators));
    }

    /// <summary>Engine with the three built-in families registered.</summary>
    public static OrnamentEngine CreateDefault() => new(new IOrnamentGenerator[]
    {
        new EarringGenerator(),
        new PendantGenerator(),
        new NecklaceGenerator()
    });

    public IReadOnlyList<IOrnamentGenerator> Generators => Array.AsReadOnly(_generators.ToArray());

    public OrnamentRegenerationOutcome Generate(OrnamentComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));

        OrnamentGenerationResult result;
        try
        {
            var generator = ResolveGenerator(component.Category);
            if (generator is null)
            {
                result = OrnamentGenerationResult.Failure(component.ComponentId, "ornament.generator.missing",
                    $"No generator is registered for the {component.Category} category.");
            }
            else
            {
                result = generator.Generate(component);
            }
        }
        catch (DomainValidationException exception)
        {
            // A geometry rejection is a normal, reportable outcome — never an unhandled crash mid-document-edit.
            result = OrnamentGenerationResult.Failure(component.ComponentId, "ornament.geometry.rejected", exception.Message);
        }
        catch (ArgumentException exception)
        {
            result = OrnamentGenerationResult.Failure(component.ComponentId, "ornament.geometry.invalid", exception.Message);
        }

        if (result.Succeeded && result.IsValid)
        {
            Retain(component, result);
            return OrnamentRegenerationOutcome.Ok(component, result);
        }

        var code = result.Issues.FirstOrDefault(issue => issue.Severity == GeometryValidationSeverity.Error)?.Code
                   ?? "ornament.generation.failed";
        _lastValidComponents.TryGetValue(component.ComponentId, out var previous);
        return OrnamentRegenerationOutcome.Failed(component, result, previous, code);
    }

    public bool HasValidModel(string componentId) =>
        !(componentId is null || string.IsNullOrWhiteSpace(componentId)) && _lastValid.ContainsKey(componentId);

    public OrnamentGenerationResult? LastValid(string componentId) =>
        !(componentId is null || string.IsNullOrWhiteSpace(componentId)) && _lastValid.TryGetValue(componentId, out var result) ? result : null;

    public IReadOnlyList<OrnamentGenerationResult> LastValidAll() => Array.AsReadOnly(_lastValid.Values.ToArray());

    /// <summary>The component that produced a retained model — the recovery point after a failed edit.</summary>
    public OrnamentComponent? LastValidComponent(string componentId) =>
        !(componentId is null || string.IsNullOrWhiteSpace(componentId)) && _lastValidComponents.TryGetValue(componentId, out var component) ? component : null;

    /// <summary>Drops retained state for one component (after a deliberate delete).</summary>
    public void Forget(string componentId)
    {
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId))) return;
        _lastValid.Remove(componentId);
        _lastValidComponents.Remove(componentId);
    }

    private void Retain(OrnamentComponent component, OrnamentGenerationResult result)
    {
        if (_lastValid.Count >= MaximumRetainedResults && !_lastValid.ContainsKey(component.ComponentId))
        {
            // Evict the oldest key deterministically rather than growing without bound.
            foreach (var key in _lastValid.Keys)
            {
                if (string.Equals(key, component.ComponentId, StringComparison.Ordinal)) continue;
                _lastValid.Remove(key);
                _lastValidComponents.Remove(key);
                break;
            }
        }
        _lastValid[component.ComponentId] = result;
        _lastValidComponents[component.ComponentId] = component;
    }

    private IOrnamentGenerator? ResolveGenerator(OrnamentCategory category)
    {
        foreach (var generator in _generators)
            if (generator.Category == category) return generator;
        return null;
    }
}
