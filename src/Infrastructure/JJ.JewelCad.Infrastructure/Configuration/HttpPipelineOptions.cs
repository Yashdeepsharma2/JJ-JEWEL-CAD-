namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class HttpPipelineOptions
{
    public const string SectionName = "Http";
    public int TimeoutSeconds { get; set; } = 30;
    public int MaximumRetries { get; set; } = 3;
    public int InitialBackoffMilliseconds { get; set; } = 250;
    public int MaximumBackoffSeconds { get; set; } = 8;
}
