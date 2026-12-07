namespace JJ.JewelCad.Contracts;

/// <summary>
/// Closed typed setting command. Mutations require a one-time approval id; inspection must not carry one and must not
/// carry a parameter payload. Exactly one setting payload is accepted per request.
/// </summary>
public sealed class RhinoSettingRequest
{
    public RhinoSettingRequest(
        RhinoSettingOperationKind operation,
        string? documentId,
        string? designId,
        string? componentId,
        string? settingId,
        string? approvalId,
        RhinoSettingParameters? settingParameters = null)
    {
        Operation = operation;
        DocumentId = documentId;
        DesignId = designId;
        ComponentId = componentId;
        SettingId = settingId;
        ApprovalId = approvalId;
        SettingParameters = settingParameters;
    }

    public RhinoSettingOperationKind Operation { get; }
    public string? DocumentId { get; }
    public string? DesignId { get; }
    public string? ComponentId { get; }

    /// <summary>Stable setting id (32 hex characters) so regeneration targets exactly one setting.</summary>
    public string? SettingId { get; }
    public string? ApprovalId { get; }
    public RhinoSettingParameters? SettingParameters { get; }

    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(RhinoSettingOperationKind), Operation))
            return "The setting operation is unsupported.";
        if (!IsBounded(DocumentId, 200) || !IsStableId(DesignId) || !IsStableId(ComponentId))
            return "A setting operation requires a bounded document id and stable design/component identifiers.";
        if (!IsStableId(SettingId))
            return "A setting operation requires a stable 32-character setting id.";

        var mutatesDocument = Operation is RhinoSettingOperationKind.CreateSetting
            or RhinoSettingOperationKind.RegenerateSetting or RhinoSettingOperationKind.RemoveSetting;
        if (mutatesDocument && !IsApprovalId(ApprovalId))
            return "A valid one-time approval identifier is required for a setting mutation.";
        if (!mutatesDocument && ApprovalId is not null)
            return "Read-only setting inspection must not carry an approval identifier.";

        if (mutatesDocument && Operation != RhinoSettingOperationKind.RemoveSetting)
        {
            if (SettingParameters is null) return "Setting parameters are required for creation or regeneration.";
            return SettingParameters.Validate();
        }
        if (Operation == RhinoSettingOperationKind.RemoveSetting && SettingParameters is not null)
            return "Removing a setting does not accept a parameter payload.";
        if (!mutatesDocument && SettingParameters is not null)
            return "Setting inspection does not accept a parameter payload.";
        return null;
    }

    private static bool IsApprovalId(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool IsStableId(string? value) => IsBounded(value, 80) && (Guid.TryParse(value, out _) || IsHex32(value));
    private static bool IsHex32(string? value) => value is not null && value.Length == 32 && value.All(Uri.IsHexDigit);
    private static bool IsBounded(string? value, int maximumLength) =>
        !(value is null || string.IsNullOrWhiteSpace(value)) && value.Length <= maximumLength && !value.Any(char.IsControl);
}
