using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class DiagnosticOptionsValidator : IValidateOptions<DiagnosticOptions>
{
    public ValidateOptionsResult Validate(string? name, DiagnosticOptions options)
    {
        var errors = new List<string>();
        if (options.MaximumLogFileBytes is < 65_536 or > 100L * 1024 * 1024) errors.Add("Diagnostics:MaximumLogFileBytes must be between 64 KiB and 100 MiB.");
        if (options.RetentionDays is < 1 or > 365) errors.Add("Diagnostics:RetentionDays must be between 1 and 365 days.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
