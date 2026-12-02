namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class DiagnosticOptions
{
    public const string SectionName = "Diagnostics";
    public string? LogDirectory { get; set; }
    public long MaximumLogFileBytes { get; set; } = 10 * 1024 * 1024;
    public int RetentionDays { get; set; } = 14;
    public bool EnableConsole { get; set; }
}
