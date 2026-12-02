namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class JewelCadOptions
{
    public const string SectionName = "JewelCad";
    public string ApplicationName { get; set; } = "JJ-JEWEL-CAD";
    public string EnvironmentName { get; set; } = "Production";
    public string? SettingsFilePath { get; set; }
    public long MaximumImportBytes { get; set; } = 50 * 1024 * 1024;
}
