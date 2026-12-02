using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class HttpPipelineOptionsValidator : IValidateOptions<HttpPipelineOptions>
{
    public ValidateOptionsResult Validate(string? name, HttpPipelineOptions options)
    {
        var errors = new List<string>();
        if (options.TimeoutSeconds is < 1 or > 300) errors.Add("Http:TimeoutSeconds must be 1..300.");
        if (options.MaximumRetries is < 0 or > 5) errors.Add("Http:MaximumRetries must be 0..5.");
        if (options.InitialBackoffMilliseconds is < 50 or > 10_000) errors.Add("Http:InitialBackoffMilliseconds must be 50..10000.");
        if (options.MaximumBackoffSeconds is < 1 or > 60) errors.Add("Http:MaximumBackoffSeconds must be 1..60.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
