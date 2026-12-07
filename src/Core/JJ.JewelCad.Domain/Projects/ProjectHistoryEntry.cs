namespace JJ.JewelCad.Domain.Projects;

public enum ProjectOperationKind
{
    RingCreation, GemstoneInsertion, ProngGeneration, SettingModification, ComponentInsertion,
    GeometryTransformation, MaterialChange, RenderingSceneChange, AnimationChange,
    ManufacturingValidation, Export, ProjectSaved, VersionCreated, VersionRestored, BackupCreated
}

/// <summary>Recorded observation, not an undo command or an AI-generated account.</summary>
public sealed class ProjectHistoryEntry
{
    public ProjectHistoryEntry(Guid id, Guid projectId, DateTimeOffset timestamp,
        ProjectOperationKind operation, string description, string? userId = null,
        IEnumerable<Guid>? affectedObjectIds = null, IEnumerable<KeyValuePair<string, string>>? metadata = null)
    {
        if (id == Guid.Empty || projectId == Guid.Empty || timestamp == default)
            throw new DomainValidationException("History requires IDs and a timestamp.", nameof(id));
        if (!Enum.IsDefined(typeof(ProjectOperationKind), operation))
            throw new DomainValidationException("Unknown history operation.", nameof(operation));
        Id = id; ProjectId = projectId; Timestamp = timestamp.ToUniversalTime(); Operation = operation;
        Description = Guard.Required(description, nameof(description), 4000);
        UserId = (userId is null || string.IsNullOrWhiteSpace(userId)) ? null : Guard.Required(userId, nameof(userId), 200);
        var objects = (affectedObjectIds ?? Array.Empty<Guid>()).Take(10001).ToArray();
        if (objects.Length > 10000 || objects.Contains(Guid.Empty))
            throw new DomainValidationException("Invalid history object references.", nameof(affectedObjectIds));
        AffectedObjectIds = Array.AsReadOnly(objects.Distinct().ToArray());
        var data = (metadata ?? Array.Empty<KeyValuePair<string, string>>()).Take(65).ToArray();
        if (data.Length > 64 || data.GroupBy(pair => pair.Key, StringComparer.Ordinal).Any(g => g.Count() > 1))
            throw new DomainValidationException("History metadata is too large or has duplicate keys.", nameof(metadata));
        Metadata = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(data.ToDictionary(
            pair => Guard.Required(pair.Key, nameof(metadata), 80),
            pair => Guard.Required(pair.Value, nameof(metadata), 2000), StringComparer.Ordinal));
    }
    public Guid Id { get; }
    public Guid ProjectId { get; }
    public DateTimeOffset Timestamp { get; }
    public ProjectOperationKind Operation { get; }
    public string Description { get; }
    public string? UserId { get; }
    public IReadOnlyList<Guid> AffectedObjectIds { get; }
    public IReadOnlyDictionary<string, string> Metadata { get; }
    public bool IsReversible => false;
    public const string HistoryNotice = "Recorded history is not Rhino undo. Entries do not imply a restorable version exists.";
}
