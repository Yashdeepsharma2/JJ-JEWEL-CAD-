using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class JewelCadOptionsValidator : IValidateOptions<JewelCadOptions>
{
    public ValidateOptionsResult Validate(string? name, JewelCadOptions options)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ApplicationName) || options.ApplicationName.Length > 80) errors.Add("JewelCad:ApplicationName is required and must be at most 80 characters.");
        if (options.MaximumImportBytes is < 1 or > 250L * 1024 * 1024) errors.Add("JewelCad:MaximumImportBytes must be 1..262144000.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
