namespace JJ.JewelCad.RhinoPlugin;

internal sealed class RhinoPluginOptions
{
    public RhinoPluginOptions()
    {
    }

    public const string DefaultPipeName = "JJ-JEWEL-CAD-Rhino-v1";
    public const int MaximumMessageBytes = 1_048_576;
    public const int RequestTimeoutSeconds = 10;

    public string PipeName { get; } = DefaultPipeName;
    public int MaximumMessageSizeBytes { get; } = MaximumMessageBytes;
}
