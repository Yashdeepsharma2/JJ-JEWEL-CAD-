namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// Fluent builders for parameter schemas and configurations, so a preset reads as a description of a ring rather than
/// as thirty lines of constructor noise.
///
/// Every builder here produces objects that validate themselves on construction, so a malformed built-in template fails
/// the moment the catalogue is loaded rather than the first time a customer clicks it.
/// </summary>
public static class TemplateParameters
{
    /// <summary>A length in millimetres. Ranges are declared so the editor can clamp a slider and reject typed input.</summary>
    public static TemplateParameterSchema Length(
        string name, string label, TemplateParameterGroup group, double defaultValue,
        double minimum, double maximum, int order = 0, string? description = null, bool isAdvanced = false) =>
        new(name, label, ParametricParameterKind.Length, group,
            ParametricParameterValue.FromLength(JJ.JewelCad.Domain.Length.From(defaultValue, LengthUnit.Millimeters)),
            order,
            ParametricParameterValue.FromLength(JJ.JewelCad.Domain.Length.From(minimum, LengthUnit.Millimeters)),
            ParametricParameterValue.FromLength(JJ.JewelCad.Domain.Length.From(maximum, LengthUnit.Millimeters)),
            description: description,
            isAdvanced: isAdvanced);

    /// <summary>A dimensionless number, used for counts and ratios.</summary>
    public static TemplateParameterSchema Number(
        string name, string label, TemplateParameterGroup group, double defaultValue,
        double minimum, double maximum, int order = 0, string? description = null, bool isAdvanced = false) =>
        new(name, label, ParametricParameterKind.Number, group,
            ParametricParameterValue.FromNumber(defaultValue),
            order,
            ParametricParameterValue.FromNumber(minimum),
            ParametricParameterValue.FromNumber(maximum),
            description: description,
            isAdvanced: isAdvanced);

    public static TemplateParameterSchema Flag(
        string name, string label, TemplateParameterGroup group, bool defaultValue,
        int order = 0, string? description = null, bool isAdvanced = false) =>
        new(name, label, ParametricParameterKind.Boolean, group,
            ParametricParameterValue.FromBoolean(defaultValue),
            order,
            description: description,
            isAdvanced: isAdvanced);

    /// <summary>
    /// A fixed choice. The list is the engine's own vocabulary, so a template can never offer a style the engine would
    /// reject — that is the whole point of declaring choices rather than accepting free text.
    /// </summary>
    public static TemplateParameterSchema Choice(
        string name, string label, TemplateParameterGroup group, string defaultValue,
        IEnumerable<string> choices, int order = 0, string? description = null, bool isAdvanced = false)
    {
        var options = choices.ToArray();
        if (!options.Contains(defaultValue, StringComparer.Ordinal))
            throw new DomainValidationException(
                $"The default '{defaultValue}' for parameter '{name}' is not one of its choices.", nameof(defaultValue));
        return new TemplateParameterSchema(name, label, ParametricParameterKind.Choice, group,
            ParametricParameterValue.FromText(defaultValue, choice: true),
            order,
            choices: options,
            description: description,
            isAdvanced: isAdvanced);
    }

    /// <summary>Free text with a authored default, used for monogram initials.</summary>
    public static TemplateParameterSchema Text(
        string name, string label, TemplateParameterGroup group, string defaultValue,
        int order = 0, string? description = null) =>
        new(name, label, ParametricParameterKind.Text, group,
            ParametricParameterValue.FromText(defaultValue),
            order,
            description: description);

    /// <summary>
    /// Turns schemas into a configuration that starts at the declared defaults.
    ///
    /// The schemas are also kept on the template, so the editor can render controls and the renderer can read the very
    /// same range checks — one source of truth for what a parameter means.
    /// </summary>
    public static TemplateConfiguration Configure(params TemplateParameterSchema[] schemas)
    {
        if (schemas is null || schemas.Length == 0)
            throw new DomainValidationException("A template requires at least one parameter.");
        var duplicates = schemas.GroupBy(schema => schema.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        if (duplicates.Length > 0)
            throw new DomainValidationException(
                $"Duplicate parameter names: {string.Join(", ", duplicates)}.", nameof(schemas));
        return new TemplateConfiguration(schemas.Select(schema => new TemplateParameter(schema, schema.DefaultValue)));
    }
}
