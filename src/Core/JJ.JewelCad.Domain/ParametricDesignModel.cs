using System.Collections.ObjectModel;

namespace JJ.JewelCad.Domain;

public sealed class ParametricParametersChangedEventArgs : EventArgs
{
    public ParametricParametersChangedEventArgs(int revision, string[] changedParameterNames)
    {
        Revision = revision;
        ChangedParameterNames = (string[])changedParameterNames.Clone();
    }

    public int Revision { get; }
    public string[] ChangedParameterNames { get; }
}

/// <summary>Atomic, dependency-aware parameter model. Geometry regeneration is deliberately delegated to an application service.</summary>
public sealed class ParametricDesignModel
{
    private readonly Dictionary<string, ParametricParameterDefinition> _definitions;
    private readonly string[] _dependencyOrder;
    private Dictionary<string, ParametricParameterValue> _values;
    private int _revision;
    private DateTimeOffset _updatedAt;

    public ParametricDesignModel(
        string designId,
        string componentId,
        int schemaVersion,
        IEnumerable<ParametricParameterDefinition> definitions)
        : this(designId, componentId, schemaVersion, definitions, null, 0, DateTimeOffset.UtcNow)
    {
    }

    private ParametricDesignModel(
        string designId,
        string componentId,
        int schemaVersion,
        IEnumerable<ParametricParameterDefinition> definitions,
        IReadOnlyDictionary<string, ParametricParameterValue>? initialValues,
        int revision,
        DateTimeOffset updatedAt)
    {
        DesignId = Guard.Required(designId, nameof(designId), 80);
        ComponentId = Guard.Required(componentId, nameof(componentId), 80);
        if (schemaVersion < 1) throw new DomainValidationException("Parameter schema version must be positive.", nameof(schemaVersion));
        if (revision < 0) throw new DomainValidationException("Parameter revision cannot be negative.", nameof(revision));
        SchemaVersion = schemaVersion;
        _revision = revision;
        _updatedAt = updatedAt.ToUniversalTime();

        var definitionList = definitions?.ToArray() ?? throw new ArgumentNullException(nameof(definitions));
        if (definitionList.Length is < 1 or > 256)
            throw new DomainValidationException("A parametric model must define between one and 256 parameters.", nameof(definitions));
        if (definitionList.Any(definition => definition is null))
            throw new DomainValidationException("Parameter definitions cannot contain null values.", nameof(definitions));
        if (definitionList.Select(definition => definition.Name).Distinct(StringComparer.Ordinal).Count() != definitionList.Length)
            throw new DomainValidationException("Parameter names must be unique.", nameof(definitions));
        _definitions = definitionList.ToDictionary(definition => definition.Name, StringComparer.Ordinal);
        _dependencyOrder = BuildDependencyOrder(_definitions);

        _values = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        foreach (var definition in definitionList)
        {
            if (definition.IsDerived) continue;
            var value = initialValues is not null && initialValues.TryGetValue(definition.Name, out var saved)
                ? saved
                : definition.DefaultValue;
            var error = definition.ValidateValue(value);
            if (error is not null) throw new DomainValidationException(error, definition.Name);
            _values.Add(definition.Name, value);
        }

        var initialDerived = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        var initializationError = RecomputeDerived(_values, initialDerived);
        if (initializationError is not null)
            throw new DomainValidationException(initializationError, nameof(definitions));
        foreach (var pair in initialDerived) _values.Add(pair.Key, pair.Value);

        if (initialValues is not null)
        {
            foreach (var pair in initialValues)
            {
                if (!_definitions.ContainsKey(pair.Key))
                    throw new DomainValidationException($"Saved state contains unknown parameter '{pair.Key}'.", nameof(initialValues));
                if (_definitions[pair.Key].IsDerived &&
                    (!pair.Value.Equals(_values[pair.Key])))
                    throw new DomainValidationException($"Saved derived parameter '{pair.Key}' is inconsistent with its inputs.", nameof(initialValues));
            }
            if (_values.Count != initialValues.Count)
                throw new DomainValidationException("Saved state does not contain every parameter value.", nameof(initialValues));
        }
    }

    public event EventHandler<ParametricParametersChangedEventArgs>? ParametersChanged;

    public string DesignId { get; }
    public string ComponentId { get; }
    public int SchemaVersion { get; }
    public int Revision => _revision;
    public DateTimeOffset UpdatedAt => _updatedAt;
    public IReadOnlyDictionary<string, ParametricParameterDefinition> Definitions =>
        new ReadOnlyDictionary<string, ParametricParameterDefinition>(_definitions);
    public IReadOnlyDictionary<string, ParametricParameterValue> Values =>
        new ReadOnlyDictionary<string, ParametricParameterValue>(_values);

    public ParametricParameterValue GetValue(string name) =>
        _values.TryGetValue(name, out var value)
            ? value
            : throw new DomainValidationException($"Parameter '{name}' is not defined.", nameof(name));

    public ParameterUpdateResult TrySetValue(string name, ParametricParameterValue value) =>
        TrySetValues(new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal) { [name] = value }, _revision);

    /// <summary>Atomic multi-input edit with optimistic revision check. No geometry mutation or thread-safety guarantee.</summary>
    public ParameterUpdateResult TrySetValues(IReadOnlyDictionary<string, ParametricParameterValue> updates, int expectedRevision)
    {
        if (updates is null) throw new ArgumentNullException(nameof(updates));
        if (expectedRevision != _revision)
            return ParameterUpdateResult.Failure("Parameter revision changed; review current values before applying edits.", _revision);
        if (updates.Count > 256)
            return ParameterUpdateResult.Failure("A parameter edit is limited to 256 inputs.", _revision);
        var candidate = new Dictionary<string, ParametricParameterValue>(_values, StringComparer.Ordinal);
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in updates)
        {
            if (!_definitions.TryGetValue(pair.Key, out var definition))
                return ParameterUpdateResult.Failure($"Parameter '{pair.Key}' is not defined.", _revision);
            if (definition.IsDerived)
                return ParameterUpdateResult.Failure($"Derived parameter '{pair.Key}' cannot be edited directly.", _revision);
            var error = definition.ValidateValue(pair.Value);
            if (error is not null) return ParameterUpdateResult.Failure(error, _revision);
            if (_values[pair.Key].Equals(pair.Value)) continue;
            candidate[pair.Key] = pair.Value;
            changed.Add(pair.Key);
        }
        if (changed.Count == 0) return ParameterUpdateResult.Success(Array.Empty<string>(), _revision);
        if (_revision == int.MaxValue)
            return ParameterUpdateResult.Failure("Parameter revision has reached its supported limit.", _revision);
        var recomputed = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        var formulaError = RecomputeDerived(candidate, recomputed, changed);
        if (formulaError is not null) return ParameterUpdateResult.Failure(formulaError, _revision);
        foreach (var pair in recomputed) candidate[pair.Key] = pair.Value;
        _values = candidate;
        _revision++;
        _updatedAt = DateTimeOffset.UtcNow;
        var changedNames = _dependencyOrder.Where(changed.Contains).ToArray();
        ParametersChanged?.Invoke(this, new ParametricParametersChangedEventArgs(_revision, changedNames));
        return ParameterUpdateResult.Success(changedNames, _revision);
    }

    public ParametricModelSnapshot CreateSnapshot() =>
        new(DesignId, ComponentId, SchemaVersion, _revision, _updatedAt, _values);

    public static ParametricDesignModel Restore(
        IEnumerable<ParametricParameterDefinition> definitions,
        ParametricModelSnapshot snapshot)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        return new ParametricDesignModel(
            snapshot.DesignId,
            snapshot.ComponentId,
            snapshot.SchemaVersion,
            definitions,
            snapshot.Values,
            snapshot.Revision,
            snapshot.UpdatedAt);
    }

    private string? RecomputeDerived(
        IReadOnlyDictionary<string, ParametricParameterValue> current,
        IDictionary<string, ParametricParameterValue> output,
        ISet<string>? changed = null)
    {
        foreach (var name in _dependencyOrder)
        {
            var definition = _definitions[name];
            if (!definition.IsDerived) continue;
            var inputs = definition.Dependencies.Select(dependency =>
                output.TryGetValue(dependency, out var newlyComputed) ? newlyComputed : current[dependency]).ToArray();
            ParametricParameterValue result;
            try
            {
                result = Evaluate(definition, inputs);
            }
            catch (Exception exception) when (exception is DomainValidationException or DivideByZeroException or OverflowException)
            {
                return $"Could not evaluate parameter '{name}': {exception.Message}";
            }

            var error = definition.ValidateValue(result);
            if (error is not null) return error;
            output[name] = result;
            if (changed is not null && (!current.TryGetValue(name, out var prior) || !prior.Equals(result)))
                changed.Add(name);
        }
        return null;
    }

    private static ParametricParameterValue Evaluate(ParametricParameterDefinition definition, ParametricParameterValue[] inputs)
    {
        if (definition.Formula is ParameterFormulaKind.CircumferenceFromDiameter or ParameterFormulaKind.DiameterFromCircumference or ParameterFormulaKind.RadiusFromDiameter or ParameterFormulaKind.DiameterFromRadius)
        {
            if (definition.Kind != ParametricParameterKind.Length || inputs.Length != 1 || inputs[0].Kind != ParametricParameterKind.Length)
                throw new DomainValidationException("Ring diameter/circumference formulas require one length input and one length output.", definition.Name);
            var source = inputs[0].AsLength();
            var factor = definition.Formula switch {
                ParameterFormulaKind.CircumferenceFromDiameter => Math.PI,
                ParameterFormulaKind.DiameterFromCircumference => 1d / Math.PI,
                ParameterFormulaKind.RadiusFromDiameter => 0.5d,
                _ => 2d };
            var result = Length.Multiply(source, factor);
            return ParametricParameterValue.FromLength(result);
        }

        if (definition.Kind != ParametricParameterKind.Number || inputs.Length != 2 || inputs.Any(input => input.Kind != ParametricParameterKind.Number))
            throw new DomainValidationException("Arithmetic formulas require two dimensionless number inputs and one number output.", definition.Name);

        var left = inputs[0].AsNumber();
        var right = inputs[1].AsNumber();
        var resultNumber = definition.Formula switch
        {
            ParameterFormulaKind.Add => left + right,
            ParameterFormulaKind.Subtract => left - right,
            ParameterFormulaKind.Multiply => left * right,
            ParameterFormulaKind.Divide when right != 0d => left / right,
            ParameterFormulaKind.Divide => throw new DivideByZeroException("The divisor is zero."),
            _ => throw new DomainValidationException("Unsupported derived parameter formula.", definition.Name)
        };
        if (double.IsNaN(resultNumber) || double.IsInfinity(resultNumber))
            throw new OverflowException("The derived parameter is not finite.");
        return ParametricParameterValue.FromNumber(resultNumber);
    }

    private static string[] BuildDependencyOrder(IReadOnlyDictionary<string, ParametricParameterDefinition> definitions)
    {
        var temporary = new HashSet<string>(StringComparer.Ordinal);
        var permanent = new HashSet<string>(StringComparer.Ordinal);
        var order = new List<string>(definitions.Count);

        void Visit(string name)
        {
            if (permanent.Contains(name)) return;
            if (!temporary.Add(name)) throw new DomainValidationException($"Parameter dependency cycle includes '{name}'.", nameof(definitions));
            var definition = definitions[name];
            foreach (var dependency in definition.Dependencies)
            {
                if (!definitions.ContainsKey(dependency))
                    throw new DomainValidationException($"Parameter '{name}' depends on unknown parameter '{dependency}'.", nameof(definitions));
                Visit(dependency);
            }
            temporary.Remove(name);
            permanent.Add(name);
            order.Add(name);
        }

        foreach (var name in definitions.Keys.OrderBy(key => key, StringComparer.Ordinal)) Visit(name);
        return order.ToArray();
    }
}
