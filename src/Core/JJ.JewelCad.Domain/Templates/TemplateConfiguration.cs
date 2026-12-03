namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// One named value inside a parameter set: the schema that constrains it, the value currently chosen, and where it sits
/// in the editor. A configuration is an ordered collection of these.
/// </summary>
public sealed class TemplateParameter
{
    public TemplateParameter(TemplateParameterSchema schema, ParametricParameterValue value)
    {
        Schema = schema ?? throw new ArgumentNullException(nameof(schema));
        var error = schema.Validate(value);
        if (error is not null) throw new DomainValidationException(error, nameof(value));
        Value = value;
    }

    public TemplateParameterSchema Schema { get; }

    public ParametricParameterValue Value { get; }

    public string Name => Schema.Name;

    public TemplateParameter WithValue(ParametricParameterValue value) => new(Schema, value);

    public double AsLengthMillimeters() => Value.Number;

    public int AsInt() => (int)Math.Round(Value.Number);

    public bool AsBoolean() => Value.Boolean;

    public string AsText() => Value.Text ?? string.Empty;
}

/// <summary>
/// A complete, validated set of parameter values for one template, grouped for editing.
///
/// Immutable: every edit returns a new configuration. That makes the "propose changes, get approval, then apply" flow
/// in T9 trivial to implement safely — the proposal and the current state cannot alias each other.
/// </summary>
public sealed class TemplateConfiguration
{
    public const int MaximumParameters = 256;

    private readonly TemplateParameter[] _parameters;
    private readonly Dictionary<string, TemplateParameter> _byName;

    public TemplateConfiguration(IEnumerable<TemplateParameter> parameters)
    {
        var list = parameters?.ToArray() ?? throw new ArgumentNullException(nameof(parameters));
        if (list.Length is < 1 or > MaximumParameters)
            throw new DomainValidationException(
                $"A template configuration holds between 1 and {MaximumParameters} parameters.", nameof(parameters));
        if (list.Any(parameter => parameter is null))
            throw new DomainValidationException("A configuration cannot contain a null parameter.", nameof(parameters));

        _byName = new Dictionary<string, TemplateParameter>(StringComparer.Ordinal);
        foreach (var parameter in list)
            if (!_byName.TryAdd(parameter.Name, parameter))
                throw new DomainValidationException(
                    $"Parameter '{parameter.Name}' appears more than once in the configuration.", nameof(parameters));

        _parameters = list;
    }

    public IReadOnlyList<TemplateParameter> Parameters => Array.AsReadOnly((TemplateParameter[])_parameters.Clone());

    public bool Has(string name) => name is not null && _byName.ContainsKey(name);

    /// <summary>The parameter, or null. Never throws for a name the template does not declare, because a UI binding may
    /// legitimately reference a parameter that a newer template version removed.</summary>
    public TemplateParameter? Parameter(string name) =>
        name is not null && _byName.TryGetValue(name, out var parameter) ? parameter : null;

    public ParametricParameterValue? Value(string name) => Parameter(name)?.Value;

    /// <summary>Parameters of one group, in schema order then name, so the editor is stable between renders.</summary>
    public IReadOnlyList<TemplateParameter> InGroup(TemplateParameterGroup group) =>
        _parameters
            .Where(parameter => parameter.Schema.Group == group)
            .OrderBy(parameter => parameter.Schema.Order)
            .ThenBy(parameter => parameter.Name, StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Returns a new configuration with one value changed, or the reason it cannot be.
    ///
    /// Refusing an unknown parameter rather than ignoring it matters: a proposal from the AI layer that names a
    /// parameter the template does not have is a mistake the user must be told about, not a no-op that looks applied.
    /// </summary>
    public TemplateConfigurationChange SetValue(string name, ParametricParameterValue value)
    {
        if (!_byName.TryGetValue(name, out var existing))
            return new TemplateConfigurationChange(null, $"Parameter '{name}' is not part of this template.");
        var error = existing.Schema.Validate(value);
        if (error is not null) return new TemplateConfigurationChange(null, error);
        if (existing.Value.Equals(value)) return new TemplateConfigurationChange(this, null);

        var updated = _parameters
            .Select(parameter => string.Equals(parameter.Name, name, StringComparison.Ordinal)
                ? parameter.WithValue(value)
                : parameter)
            .ToArray();
        return new TemplateConfigurationChange(new TemplateConfiguration(updated), null);
    }

    /// <summary>Changes several values at once, all-or-nothing. A partially applied multi-edit is the classic way a
    /// design ends up in a state no single edit could have produced.</summary>
    public TemplateConfigurationChange SetValues(IEnumerable<KeyValuePair<string, ParametricParameterValue>> values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));
        var current = this;
        var changed = new List<string>();
        foreach (var pair in values)
        {
            var result = current.SetValue(pair.Key, pair.Value);
            if (!result.IsValid) return result;
            if (result.Changed is not null)
            {
                current = result.Changed;
                changed.Add(pair.Key);
            }
        }
        return changed.Count == 0
            ? new TemplateConfigurationChange(this, null)
            : new TemplateConfigurationChange(current, null, changed);
    }

    /// <summary>A configuration restored to the template's declared defaults.</summary>
    public TemplateConfiguration ResetToDefaults() =>
        new(_parameters.Select(parameter => new TemplateParameter(parameter.Schema, parameter.Schema.DefaultValue)));

    /// <summary>Names of parameters whose value differs from the schema default. Used to show "modified" state and to
    /// decide whether a saved preset is worth saving.</summary>
    public IReadOnlyList<string> ModifiedParameters() =>
        _parameters
            .Where(parameter => !parameter.Value.Equals(parameter.Schema.DefaultValue))
            .Select(parameter => parameter.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

    /// <summary>A stable, order-independent fingerprint of the values. Two configurations with the same values produce
    /// the same text, which is what makes "is this still the template I started from" answerable.</summary>
    public string Fingerprint() =>
        string.Join("|", _parameters
            .OrderBy(parameter => parameter.Name, StringComparer.Ordinal)
            .Select(parameter => parameter.Name + "=" + Describe(parameter.Value)));

    private static string Describe(ParametricParameterValue value) => value.Kind switch
    {
        ParametricParameterKind.Length or ParametricParameterKind.Number =>
            value.Number.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        ParametricParameterKind.Boolean => value.Boolean ? "1" : "0",
        _ => value.Text ?? string.Empty
    };
}

/// <summary>
/// The outcome of a configuration edit. A refused edit carries the reason; an accepted one carries the new
/// configuration. There is no "partially applied" state.
/// </summary>
public sealed record TemplateConfigurationChange(
    TemplateConfiguration? Changed,
    string? Error,
    IReadOnlyList<string>? ChangedNames = null)
{
    public bool IsValid => Error is null;

    /// <summary>True when the edit was valid but changed nothing.</summary>
    public bool IsNoOp => Error is null && Changed is null;

    public IReadOnlyList<string> Affected => ChangedNames ?? Array.Empty<string>();
}
