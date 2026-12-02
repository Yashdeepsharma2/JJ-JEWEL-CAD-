namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class RhinoOptions
{
    public const string SectionName = "Rhino";
    public string PipeName { get; set; } = "JJ-JEWEL-CAD-Rhino-v1";
    public int MinimumMajorVersion { get; set; } = 8;
    public string PluginTargetFramework { get; set; } = "net8.0";
    public int MaximumMessageBytes { get; set; } = 1_048_576;
}
