namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// One editable parameter of a template, with the controls a UI should render and the rules it must enforce.
///
/// This is deliberately a *description*, not a value. The schema is shared by every instance of a template and is
/// immutable; values live in a <see cref="TemplateConfiguration"/>. Mixing the two is what makes a template system
/// where editing one design silently changes the defaults for the next.
///
/// <see cref="Group"/> and <see cref="Order"/> exist so a 40-parameter ring template can be presented as six collapsible
/// sections rather than an undifferentiated wall of numbers.
/// </summary>
public sealed class TemplateParameterSchema
{
    public const int MaximumNameLength = 100;
    public const int MaximumChoices = 100;

    private readonly string[] _choices;

    public TemplateParameterSchema(
        string name,
        string label,
        ParametricParameterKind kind,
        TemplateParameterGroup group,
        ParametricParameterValue defaultValue,
        int order = 0,
        ParametricParameterValue? minimum = null,
        ParametricParameterValue? maximum = null,
        IEnumerable<string>? choices = null,
        string? description = null,
        bool isAdvanced = false)
    {
        if ((name is null || string.IsNullOrWhiteSpace(name)) || name.Length > MaximumNameLength)
            throw new DomainValidationException(
                $"A parameter name is required and cannot exceed {MaximumNameLength} characters.", nameof(name));
        if (!Enum.IsDefined(typeof(ParametricParameterKind), kind))
            throw new DomainValidationException("Parameter kind is unsupported.", nameof(kind));
        if (!Enum.IsDefined(typeof(TemplateParameterGroup), group))
            throw new DomainValidationException("Parameter group is unsupported.", nameof(group));
        if (defaultValue is null) throw new ArgumentNullException(nameof(defaultValue));
        if (defaultValue.Kind != kind)
            throw new DomainValidationException("A default value must match its parameter kind.", nameof(defaultValue));

        Name = name;
        Label = (label is null || string.IsNullOrWhiteSpace(label)) ? name : Guard.Required(label, nameof(label), 160);
        Kind = kind;
        Group = group;
        DefaultValue = defaultValue;
        Order = order;
        Minimum = minimum;
        Maximum = maximum;
        Description = (description is null || string.IsNullOrWhiteSpace(description)) ? null : Guard.Required(description, nameof(description), 500);
        IsAdvanced = isAdvanced;

        _choices = (choices ?? Array.Empty<string>()).ToArray();
        if (_choices.Length > MaximumChoices)
            throw new DomainValidationException(
                $"A parameter cannot declare more than {MaximumChoices} choices.", nameof(choices));
        if (_choices.Any(string.IsNullOrWhiteSpace))
            throw new DomainValidationException("Parameter choices cannot be empty.", nameof(choices));
        if (kind == ParametricParameterKind.Choice && _choices.Length == 0)
            throw new DomainValidationException("A choice parameter must declare its allowed values.", nameof(choices));
        if (kind != ParametricParameterKind.Choice && _choices.Length > 0)
            throw new DomainValidationException("Only choice parameters may declare choices.", nameof(choices));

        // Bounds are meaningful only for numbers and lengths. Accepting them on a boolean would let a caller believe a
        // rule is being enforced that does not exist.
        if ((Minimum is not null || Maximum is not null) &&
            kind is not ParametricParameterKind.Number and not ParametricParameterKind.Length)
            throw new DomainValidationException(
                "Minimum and maximum apply only to number and length parameters.", nameof(minimum));
        if (Minimum is not null && Minimum.Kind != kind)
            throw new DomainValidationException("A minimum must match its parameter kind.", nameof(minimum));
        if (Maximum is not null && Maximum.Kind != kind)
            throw new DomainValidationException("A maximum must match its parameter kind.", nameof(maximum));
        if (Minimum is not null && Maximum is not null && Minimum.Number > Maximum.Number)
            throw new DomainValidationException("A parameter minimum cannot exceed its maximum.", nameof(minimum));

        var defaultError = Validate(defaultValue);
        if (defaultError is not null)
            throw new DomainValidationException(defaultError, nameof(defaultValue));
    }

    public string Name { get; }

    /// <summary>The user-facing name. The parameter name itself stays a stable identifier.</summary>
    public string Label { get; }

    public ParametricParameterKind Kind { get; }

    public TemplateParameterGroup Group { get; }

    public ParametricParameterValue DefaultValue { get; }

    /// <summary>Position within its group. Ties fall back to name so ordering is always deterministic.</summary>
    public int Order { get; }

    public ParametricParameterValue? Minimum { get; }

    public ParametricParameterValue? Maximum { get; }

    public IReadOnlyList<string> Choices => Array.AsReadOnly((string[])_choices.Clone());

    public string? Description { get; }

    /// <summary>Advanced parameters are hidden behind a disclosure in the editor by default.</summary>
    public bool IsAdvanced { get; }

    /// <summary>The unit suffix a UI appends to a numeric field.</summary>
    public string UnitSuffix => Kind switch
    {
        ParametricParameterKind.Length => "mm",
        _ => string.Empty
    };

    /// <summary>
    /// Validates a candidate value against this schema, returning a message a user can act on rather than a boolean.
    ///
    /// Every message names the parameter by its <see cref="Label"/>, because "value out of range" on a form with forty
    /// fields tells the user nothing.
    /// </summary>
    public string? Validate(ParametricParameterValue? value)
    {
        if (value is null) return $"{Label} needs a value.";
        if (value.Kind != Kind)
            return $"{Label} expects a {Describe(Kind)} value, but received a {Describe(value.Kind)}.";

        switch (Kind)
        {
            case ParametricParameterKind.Number:
            case ParametricParameterKind.Length:
                if (double.IsNaN(value.Number) || double.IsInfinity(value.Number))
                    return $"{Label} must be a finite number.";
                if (Minimum is not null && value.Number < Minimum.Number)
                    return $"{Label} must be at least {Format(Minimum)}.";
                if (Maximum is not null && value.Number > Maximum.Number)
                    return $"{Label} must be at most {Format(Maximum)}.";
                return null;

            case ParametricParameterKind.Choice:
                return _choices.Contains(value.Text, StringComparer.Ordinal)
                    ? null
                    : $"{Label} must be one of: {string.Join(", ", _choices)}.";

            case ParametricParameterKind.Text:
                if ((value.Text is null || string.IsNullOrWhiteSpace(value.Text))) return $"{Label} needs a value.";
                return value.Text!.Length > 256 ? $"{Label} cannot exceed 256 characters." : null;

            default:
                return null;
        }
    }

    /// <summary>
    /// A copy of this schema under a new name, keeping every other property.
    ///
    /// Added in Phase 13 for template migration: renaming a parameter must not silently reset its range, its choices or
    /// its default, because a migrated design would then validate against a different schema than the template declares.
    /// </summary>
    public TemplateParameterSchema WithName(string name, string? label = null) =>
        new(name, label ?? Label, Kind, Group, DefaultValue, Order, Minimum, Maximum,
            _choices.Length == 0 ? null : _choices, Description, IsAdvanced);

    /// <summary>A copy of this schema with a different default. Used when a saved preset re-bases a template.</summary>
    public TemplateParameterSchema WithDefault(ParametricParameterValue value) =>
        new(Name, Label, Kind, Group, value, Order, Minimum, Maximum, _choices.Length == 0 ? null : _choices,
            Description, IsAdvanced);

    private string Format(ParametricParameterValue value) => Kind == ParametricParameterKind.Length
        ? $"{value.Number:0.###} mm"
        : $"{value.Number:0.####}";

    private static string Describe(ParametricParameterKind kind) => kind switch
    {
        ParametricParameterKind.Length => "length",
        ParametricParameterKind.Number => "number",
        ParametricParameterKind.Boolean => "yes/no",
        ParametricParameterKind.Choice => "choice",
        _ => "text"
    };

    public override string ToString() => $"{Name}:{Kind}";
}
