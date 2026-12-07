namespace JJ.JewelCad.Domain;

public sealed class GeometryValidationIssue
{
    public GeometryValidationIssue(string code, string message, GeometryValidationSeverity severity, string? parameterName = null)
    {
        Code = Guard.Required(code, nameof(code), 100);
        Message = Guard.Required(message, nameof(message), 512);
        if (!Enum.IsDefined(typeof(GeometryValidationSeverity), severity))
            throw new DomainValidationException("Validation issue severity is unsupported.", nameof(severity));
        Severity = severity;
        ParameterName = (parameterName is null || string.IsNullOrWhiteSpace(parameterName)) ? null : Guard.Required(parameterName, nameof(parameterName), 100);
    }

    public string Code { get; }
    public string Message { get; }
    public GeometryValidationSeverity Severity { get; }
    public string? ParameterName { get; }
}
