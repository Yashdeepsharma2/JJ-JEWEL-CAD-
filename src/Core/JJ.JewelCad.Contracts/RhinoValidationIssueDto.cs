namespace JJ.JewelCad.Contracts;

public sealed class RhinoValidationIssueDto
{
    public RhinoValidationIssueDto(string code, string message, RhinoValidationSeverity severity)
    {
        Code = code;
        Message = message;
        Severity = severity;
    }

    public string Code { get; }
    public string Message { get; }
    public RhinoValidationSeverity Severity { get; }

    public string? Validate() =>
        IsBounded(Code, 128) && IsBounded(Message, 512) && Enum.IsDefined(typeof(RhinoValidationSeverity), Severity)
            ? null
            : "Validation issue contains an invalid bounded field.";

    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
