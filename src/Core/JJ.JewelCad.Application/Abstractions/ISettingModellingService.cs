using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>Executes validated, explicitly approved typed setting operations against a live Rhino document.</summary>
public interface ISettingModellingService
{
    public Task<SettingModellingResult> ExecuteAsync(SettingModellingRequest request, CancellationToken cancellationToken);
}

/// <summary>What the application asks the host to do with a setting.</summary>
public enum SettingModellingOperation
{
    Generate = 0,
    Regenerate = 1,
    Remove = 2
}

/// <summary>A single setting operation request, already validated structurally by the application layer.</summary>
public sealed record SettingModellingRequest(
    SettingModellingOperation Operation,
    SettingDefinition Definition,
    string ApprovalId,
    string DocumentId,
    string DesignId,
    string ComponentId,
    string DocumentRevision,
    string SettingId);

/// <summary>Builds a request bound to the stable setting/design/component ids and the current document revision.</summary>
public static class SettingModellingRequests
{
    public static SettingModellingRequest For(
        SettingModellingOperation operation,
        SettingDefinition definition,
        string approvalId,
        string documentId,
        string designId,
        string componentId,
        string documentRevision)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        return new SettingModellingRequest(
            operation, definition, approvalId, documentId, designId, componentId, documentRevision, definition.Id);
    }
}

/// <summary>Result of a setting operation: the geometry that was generated plus the host's object ids.</summary>
public sealed record SettingModellingResult(
    bool Succeeded,
    string SettingId,
    int Revision,
    IReadOnlyList<SettingHostObject> Objects,
    SettingGenerationResult? Geometry,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string? FailureCode)
{
    public static SettingModellingResult Failure(string settingId, int revision, string code, string message) =>
        new(false, settingId, revision, Array.Empty<SettingHostObject>(),
            null,
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) }, code);
}

/// <summary>One created Rhino object, keyed by the stable setting id so links survive regeneration.</summary>
public sealed record SettingHostObject(string UserStringKey, Guid ObjectId, string PartLabel, double VolumeCubicMillimeters);
