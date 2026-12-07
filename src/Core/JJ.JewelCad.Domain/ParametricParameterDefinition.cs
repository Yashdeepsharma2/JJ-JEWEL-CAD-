namespace JJ.JewelCad.Domain;

/// <summary>Versioned parameter metadata including type, bounds, choices and derived dependencies.</summary>
public sealed class ParametricParameterDefinition
{
    private readonly string[] _allowedChoices;
    private readonly string[] _dependencies;

    public ParametricParameterDefinition(
        string name,
        ParametricParameterKind kind,
        ParametricParameterValue defaultValue,
        ParametricParameterValue? minimum = null,
        ParametricParameterValue? maximum = null,
        string[]? allowedChoices = null,
        string[]? dependencies = null,
        ParameterFormulaKind formula = ParameterFormulaKind.None)
    {
        Name = Guard.Required(name, nameof(name), 100);
        if (!Enum.IsDefined(typeof(ParametricParameterKind), kind))
            throw new DomainValidationException("Parameter kind is unsupported.", nameof(kind));
        Kind = kind;
        DefaultValue = defaultValue ?? throw new ArgumentNullException(nameof(defaultValue));
        Minimum = minimum;
        Maximum = maximum;
        _allowedChoices = allowedChoices is null ? Array.Empty<string>() : (string[])allowedChoices.Clone();
        _dependencies = dependencies is null ? Array.Empty<string>() : (string[])dependencies.Clone();
        if (!Enum.IsDefined(typeof(ParameterFormulaKind), formula))
            throw new DomainValidationException("Parameter formula kind is unsupported.", nameof(formula));
        Formula = formula;

        ValidateValueKind(DefaultValue, nameof(defaultValue));
        if (Minimum is not null) ValidateValueKind(Minimum, nameof(minimum));
        if (Maximum is not null) ValidateValueKind(Maximum, nameof(maximum));
        if (_allowedChoices.Any(string.IsNullOrWhiteSpace) || _allowedChoices.Length > 100 ||
            _allowedChoices.Distinct(StringComparer.Ordinal).Count() != _allowedChoices.Length)
            throw new DomainValidationException("Parameter choices must be bounded, non-empty, and unique.", nameof(allowedChoices));
        if (Kind == ParametricParameterKind.Choice && (_allowedChoices.Length == 0 || !_allowedChoices.Contains(DefaultValue.Text, StringComparer.Ordinal)))
            throw new DomainValidationException("Choice parameters require an allowed default value.", nameof(allowedChoices));
        if (Kind != ParametricParameterKind.Choice && _allowedChoices.Length != 0)
            throw new DomainValidationException("Only choice parameters may declare allowed choices.", nameof(allowedChoices));
        if (_dependencies.Any(string.IsNullOrWhiteSpace) || _dependencies.Length > 32 ||
            _dependencies.Distinct(StringComparer.Ordinal).Count() != _dependencies.Length)
            throw new DomainValidationException("Parameter dependencies must be bounded, non-empty, and unique.", nameof(dependencies));
        if ((Formula == ParameterFormulaKind.None) != (_dependencies.Length == 0))
            throw new DomainValidationException("Derived parameters must declare a formula and dependencies; input parameters must not.", nameof(formula));
        if ((Minimum is not null || Maximum is not null) && Kind is not ParametricParameterKind.Number and not ParametricParameterKind.Length)
            throw new DomainValidationException("Minimum/maximum bounds are supported only for number and length parameters.", nameof(minimum));
        ValidateFormulaShape();
        ValidateBounds();
        var defaultError = ValidateValue(DefaultValue, nameof(defaultValue));
        if (defaultError is not null) throw new DomainValidationException(defaultError, nameof(defaultValue));
    }

    public string Name { get; }
    public ParametricParameterKind Kind { get; }
    public ParametricParameterValue DefaultValue { get; }
    public ParametricParameterValue? Minimum { get; }
    public ParametricParameterValue? Maximum { get; }
    public string[] AllowedChoices => (string[])_allowedChoices.Clone();
    public string[] Dependencies => (string[])_dependencies.Clone();
    public ParameterFormulaKind Formula { get; }
    public bool IsDerived => Formula != ParameterFormulaKind.None;

    public string? ValidateValue(ParametricParameterValue? value, string parameterName = "value")
    {
        if (value is null || value.Kind != Kind)
            return $"Parameter '{Name}' requires a {Kind} value.";
        if ((Kind is ParametricParameterKind.Number or ParametricParameterKind.Length) &&
            (double.IsNaN(value.Number) || double.IsInfinity(value.Number)))
            return $"Parameter '{Name}' must be finite.";
        if (Kind == ParametricParameterKind.Choice && !_allowedChoices.Contains(value.Text, StringComparer.Ordinal))
            return $"Parameter '{Name}' is not one of the allowed choices.";
        if (Kind is ParametricParameterKind.Number or ParametricParameterKind.Length)
        {
            if (Minimum is not null && value.Number < Minimum.Number)
                return $"Parameter '{Name}' is below its minimum.";
            if (Maximum is not null && value.Number > Maximum.Number)
                return $"Parameter '{Name}' exceeds its maximum.";
        }
        return null;
    }

    private void ValidateFormulaShape()
    {
        var isRingFormula = Formula is ParameterFormulaKind.CircumferenceFromDiameter or ParameterFormulaKind.DiameterFromCircumference or ParameterFormulaKind.RadiusFromDiameter or ParameterFormulaKind.DiameterFromRadius;
        if (Formula == ParameterFormulaKind.None) return;
        if (isRingFormula && (Kind != ParametricParameterKind.Length || _dependencies.Length != 1))
            throw new DomainValidationException("Ring diameter/circumference formulas require one length dependency and a length result.", nameof(Formula));
        if (!isRingFormula && (Kind != ParametricParameterKind.Number || _dependencies.Length != 2))
            throw new DomainValidationException("Arithmetic formulas require two number dependencies and a number result.", nameof(Formula));
    }

    private void ValidateBounds()
    {
        if (Minimum is not null && Maximum is not null && Minimum.Number > Maximum.Number &&
            (Kind is ParametricParameterKind.Number or ParametricParameterKind.Length))
            throw new DomainValidationException("Parameter minimum must not exceed its maximum.", nameof(Minimum));
    }

    private void ValidateValueKind(ParametricParameterValue value, string parameterName)
    {
        if (value.Kind != Kind)
            throw new DomainValidationException($"Parameter {parameterName} must have kind {Kind}.", parameterName);
    }
}
