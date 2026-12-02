using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class RhinoOptionsValidator : IValidateOptions<RhinoOptions>
{
    public ValidateOptionsResult Validate(string? name, RhinoOptions options)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(options.PipeName) || options.PipeName.Length > 100 || options.PipeName.Any(ch => !(char.IsLetterOrDigit(ch) || ch is '-' or '_')))
            errors.Add("Rhino:PipeName must contain only letters, numbers, hyphens or underscores (max 100 chars).");
        if (options.MinimumMajorVersion < 8) errors.Add("Rhino:MinimumMajorVersion cannot be less than 8.");
        if (!string.Equals(options.PluginTargetFramework, "net8.0", StringComparison.Ordinal)) errors.Add("Rhino:PluginTargetFramework must match the approved net8.0 Rhino 8 target.");
        if (options.MaximumMessageBytes is < 1024 or > 1_048_576) errors.Add("Rhino:MaximumMessageBytes must be between 1 KiB and 1 MiB.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
