namespace JJ.JewelCad.Contracts;

/// <summary>Connection-local feature semantics, not evidence of successful geometry execution.</summary>
public static class IpcFeatureCapabilities
{
    public const string ExplicitChannelCount = "setting.channel.explicit-count.v1";
    public static bool Valid(IReadOnlyList<string>? features)=>features is null||
        features.Count<=16&&features.All(f=>!(f is null || string.IsNullOrWhiteSpace(f))&&f.Length<=100&&!f.Any(char.IsControl))&&features.Distinct(StringComparer.Ordinal).Count()==features.Count;
    public static bool RequiresExplicitChannelCount(string operation,RhinoToolRequest payload)=>
        operation==RhinoIpcOperations.SettingOperationExecute&&payload.Setting?.SettingParameters?.Channel is not null&&
        payload.Setting.Operation is RhinoSettingOperationKind.CreateSetting or RhinoSettingOperationKind.RegenerateSetting;
    public static bool SupportsExplicitChannelCount(IpcHelloResponse welcome)=>welcome.Succeeded&&welcome.Validate() is null&&welcome.MinorVersion>=RhinoIpcOperations.SettingOperationsMinimumMinorVersion&&
        welcome.Capabilities?.Contains(ExplicitChannelCount,StringComparer.Ordinal)==true;
}
