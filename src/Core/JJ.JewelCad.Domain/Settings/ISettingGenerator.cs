namespace JJ.JewelCad.Domain;

/// <summary>
/// Generates the real metal geometry for one setting family. Implementations are pure and host-independent:
/// no Rhino, no WPF, no I/O. A generator may only return a result containing errors; it never throws for
/// user-supplied parameters (it may throw for programming errors such as null arguments).
/// </summary>
public interface ISettingGenerator
{
    /// <summary>The setting family this generator owns.</summary>
    public SettingCategory Category { get; }

    /// <summary>Human-readable engine version stamped on every result.</summary>
    public string EngineVersion { get; }

    /// <summary>
    /// Builds the setting geometry. <paramref name="definition"/> is fully validated first; when validation fails
    /// the returned result carries the errors and no parts.
    /// </summary>
    public SettingGenerationResult Generate(SettingDefinition definition);
}

/// <summary>
/// The orchestrator the application layer talks to. Keeps the last valid model per setting so a failed
/// regeneration can never destroy working geometry.
/// </summary>
public interface ISettingEngine
{
    /// <summary>Registers the generators that are available in this build.</summary>
    public IReadOnlyList<ISettingGenerator> Generators { get; }

    /// <summary>Generates (or regenerates) a setting, preserving the previous valid model when this attempt fails.</summary>
    public SettingRegenerationOutcome Generate(SettingDefinition definition);

    /// <summary>Returns the last known good result for a setting id, or null when none exists.</summary>
    public SettingGenerationResult? LastValidResult(string settingId);

    /// <summary>True when the definition's parameters or stone changed after the last successful generation.</summary>
    public bool NeedsRegeneration(SettingDefinition definition);
}
