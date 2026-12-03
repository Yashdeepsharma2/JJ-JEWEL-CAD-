namespace JJ.JewelCad.Domain;

/// <summary>The operations a user (or an allow-listed AI command) can perform on a setting collection.</summary>
public enum SettingOperationKind
{
    Create = 0,
    Edit = 1,
    Regenerate = 2,
    Delete = 3,
    MoveToComponent = 4,
    InstantiateTemplate = 5,
    Restore = 6,
    CreateTemplate = 7
}

/// <summary>One entry in the operation history, so every change is auditable and reversible.</summary>
public sealed record SettingOperation(
    long Sequence,
    SettingOperationKind Kind,
    string SettingId,
    string Description,
    DateTimeOffset OccurredAt,
    string SnapshotBefore,
    string SnapshotAfter);

/// <summary>Serializable snapshot of one setting and its known geometry state (for save/restore and undo).</summary>
public sealed record SettingSnapshot(string SettingId, string Payload, int Revision, int GeneratedRevision, bool HasValidGeometry);

/// <summary>Result of a component-management operation.</summary>
public sealed record SettingOperationOutcome(
    bool Succeeded,
    SettingOperation Operation,
    IReadOnlyList<GeometryValidationIssue> Issues)
{
    public static SettingOperationOutcome Fail(SettingOperationKind kind, string settingId, string message) =>
        new(false,
            new SettingOperation(0, kind, settingId, message, DateTimeOffset.UtcNow, string.Empty, string.Empty),
            new[] { new GeometryValidationIssue("setting.operation.failed", message, GeometryValidationSeverity.Error) });
}

/// <summary>
/// Owns the collection of settings in a design: stable ids, links to gemstones and parent components, template
/// instancing, operation history, undo/recovery and save/restore. All geometry regeneration goes through the engine so
/// a failed attempt never replaces the last valid model.
/// </summary>
public sealed class SettingComponentManager
{
    public const int MaximumUndoDepth = 32;

    private readonly List<SettingDefinition> _settings = new();
    private readonly List<SettingOperation> _history = new();
    private readonly Stack<SettingSnapshot> _undo = new();
    private long _sequence;
    private readonly SettingEngine? _engine;

    public SettingComponentManager(SettingEngine? engine = null) => _engine = engine;

    public IReadOnlyList<SettingDefinition> Settings => _settings.AsReadOnly();
    public IReadOnlyList<SettingOperation> History => _history.AsReadOnly();

    /// <summary>All settings that point at a given gemstone (used to regenerate only what a stone change affects).</summary>
    public IReadOnlyList<SettingDefinition> ForGemstone(string gemstoneId)
    {
        var matches = new List<SettingDefinition>();
        foreach (var setting in _settings)
            if (string.Equals(setting.Stone.GemstoneId, gemstoneId, StringComparison.Ordinal)) matches.Add(setting);
        return matches.AsReadOnly();
    }

    /// <summary>All settings belonging to a parent component (band, head, pendant).</summary>
    public IReadOnlyList<SettingDefinition> ForComponent(string parentComponentId)
    {
        var matches = new List<SettingDefinition>();
        foreach (var setting in _settings)
            if (string.Equals(setting.ParentComponentId, parentComponentId, StringComparison.Ordinal)) matches.Add(setting);
        return matches.AsReadOnly();
    }

    public SettingDefinition? Find(string settingId)
    {
        foreach (var setting in _settings)
            if (string.Equals(setting.Id, settingId, StringComparison.Ordinal)) return setting;
        return null;
    }

    /// <summary>Adds a validated setting. Duplicate ids are rejected (stable-id guarantee).</summary>
    public SettingOperationOutcome Add(SettingDefinition definition, string description = "setting created")
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (Find(definition.Id) is not null)
            return SettingOperationOutcome.Fail(SettingOperationKind.Create, definition.Id, "A setting with this id already exists.");

        var validation = definition.Validate();
        if (!validation.IsValid)
            return new SettingOperationOutcome(false,
                new SettingOperation(0, SettingOperationKind.Create, definition.Id, description, DateTimeOffset.UtcNow, string.Empty, string.Empty),
                validation.Issues);

        _undo.Push(Snapshot(definition.Id));
        _settings.Add(definition);
        Record(SettingOperationKind.Create, definition, description);
        return new SettingOperationOutcome(true, _history[_history.Count - 1], Array.Empty<GeometryValidationIssue>());
    }

    /// <summary>Replaces a setting after an edit. Invalid edits are rejected and the previous definition is kept.</summary>
    public SettingOperationOutcome Replace(SettingDefinition updated, string description = "setting edited")
    {
        if (updated is null) throw new ArgumentNullException(nameof(updated));
        var index = _settings.FindIndex(candidate => string.Equals(candidate.Id, updated.Id, StringComparison.Ordinal));
        if (index < 0)
            return SettingOperationOutcome.Fail(SettingOperationKind.Edit, updated.Id, "The setting does not exist.");

        var validation = updated.Validate();
        if (!validation.IsValid)
            return new SettingOperationOutcome(false,
                new SettingOperation(0, SettingOperationKind.Edit, updated.Id, description, DateTimeOffset.UtcNow, string.Empty, string.Empty),
                validation.Issues);

        _undo.Push(Snapshot(updated.Id));
        _settings[index] = updated;
        Record(SettingOperationKind.Edit, updated, description);
        return new SettingOperationOutcome(true, _history[_history.Count - 1], Array.Empty<GeometryValidationIssue>());
    }

    /// <summary>Regenerates one setting. On failure the stored definition and last-good geometry are both preserved.</summary>
    public SettingRegenerationOutcome Regenerate(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (_engine is null)
            return SettingRegenerationOutcome.Failed(definition, new[]
            {
                new GeometryValidationIssue("setting.engine.missing", "No setting engine is attached to this manager.", GeometryValidationSeverity.Error)
            });

        var outcome = _engine.Generate(definition);
        if (outcome.Succeeded)
        {
            var index = _settings.FindIndex(candidate => string.Equals(candidate.Id, definition.Id, StringComparison.Ordinal));
            if (index >= 0) _settings[index] = outcome.Setting;
            Record(SettingOperationKind.Regenerate, outcome.Setting, $"regenerated {outcome.Setting.Name}");
        }
        return outcome;
    }

    /// <summary>Regenerates only the settings affected by a changed gemstone, leaving every other setting untouched.</summary>
    public IReadOnlyList<SettingRegenerationOutcome> RegenerateForStone(SettingStoneReference updatedStone)
    {
        if (updatedStone is null) throw new ArgumentNullException(nameof(updatedStone));
        var outcomes = new List<SettingRegenerationOutcome>();
        foreach (var setting in ForGemstone(updatedStone.GemstoneId))
        {
            var retargeted = setting.WithStone(updatedStone, "gemstone geometry updated", "catalogue");
            outcomes.Add(Regenerate(retargeted));
        }
        return outcomes.AsReadOnly();
    }

    public SettingOperationOutcome Delete(string settingId, string description = "setting deleted")
    {
        var index = _settings.FindIndex(candidate => string.Equals(candidate.Id, settingId, StringComparison.Ordinal));
        if (index < 0) return SettingOperationOutcome.Fail(SettingOperationKind.Delete, settingId, "The setting does not exist.");
        var removed = _settings[index];
        _undo.Push(Snapshot(removed.Id));
        _settings.RemoveAt(index);
        _engine?.Forget(settingId);
        Record(SettingOperationKind.Delete, removed, description);
        return new SettingOperationOutcome(true, _history[_history.Count - 1], Array.Empty<GeometryValidationIssue>());
    }

    public SettingOperationOutcome MoveToComponent(string settingId, string parentComponentId, SettingComponentRole role)
    {
        var setting = Find(settingId);
        if (setting is null) return SettingOperationOutcome.Fail(SettingOperationKind.MoveToComponent, settingId, "The setting does not exist.");
        var moved = setting.WithParent(parentComponentId, role);
        var outcome = Replace(moved, $"moved to component '{parentComponentId}'");
        if (!outcome.Succeeded) return outcome;
        Record(SettingOperationKind.MoveToComponent, moved, $"role set to {role}");
        return new SettingOperationOutcome(true, _history[_history.Count - 1], Array.Empty<GeometryValidationIssue>());
    }

    public SettingOperationOutcome CreateTemplate(string settingId, string templateName)
    {
        var setting = Find(settingId);
        if (setting is null) return SettingOperationOutcome.Fail(SettingOperationKind.CreateTemplate, settingId, "The setting does not exist.");
        SettingDefinition template;
        try { template = setting.AsTemplate(templateName); }
        catch (DomainValidationException exception)
        {
            return SettingOperationOutcome.Fail(SettingOperationKind.CreateTemplate, settingId, exception.Message);
        }
        var outcome = Add(template, $"template created from '{setting.Name}'");
        if (!outcome.Succeeded) return outcome;
        Record(SettingOperationKind.CreateTemplate, template, template.Name);
        return new SettingOperationOutcome(true, _history[_history.Count - 1], Array.Empty<GeometryValidationIssue>());
    }

    public SettingOperationOutcome Instantiate(string templateId, SettingStoneReference stone, string name, string? parentComponentId, SettingComponentRole role)
    {
        var template = Find(templateId);
        if (template is null || !template.IsTemplate)
            return SettingOperationOutcome.Fail(SettingOperationKind.InstantiateTemplate, templateId, "No template with that id exists.");
        SettingDefinition instance;
        try { instance = template.Instantiate(stone, name, parentComponentId, role); }
        catch (DomainValidationException exception)
        {
            return SettingOperationOutcome.Fail(SettingOperationKind.InstantiateTemplate, templateId, exception.Message);
        }
        var outcome = Add(instance, $"instantiated from template '{template.Name}'");
        if (!outcome.Succeeded) return outcome;
        Record(SettingOperationKind.InstantiateTemplate, instance, instance.Name);
        return new SettingOperationOutcome(true, _history[_history.Count - 1], Array.Empty<GeometryValidationIssue>());
    }

    /// <summary>Undoes the most recent destructive operation (edit, add, delete, move).</summary>
    public bool Undo(out string message)
    {
        if (_undo.Count == 0)
        {
            message = "Nothing to undo.";
            return false;
        }
        var snapshot = _undo.Pop();
        var definition = Find(snapshot.SettingId);
        var restored = SettingPersistence.Deserialize(snapshot.Payload);
        if (restored is null)
        {
            message = "The undo snapshot could not be read.";
            return false;
        }

        if (definition is null) _settings.Add(restored);
        else _settings[_settings.FindIndex(candidate => string.Equals(candidate.Id, restored.Id, StringComparison.Ordinal))] = restored;

        Record(SettingOperationKind.Restore, restored, "undo");
        message = $"Restored '{restored.Name}' to revision {restored.Revision}.";
        return true;
    }

    /// <summary>Every setting as a persistable snapshot (configuration JSON + geometry state).</summary>
    public IReadOnlyList<SettingSnapshot> Save()
    {
        var snapshots = new List<SettingSnapshot>(_settings.Count);
        foreach (var setting in _settings)
        {
            var hasGeometry = _engine?.LastValidResult(setting.Id) is not null;
            snapshots.Add(new SettingSnapshot(setting.Id, SettingPersistence.Serialize(setting), setting.Revision, setting.GeneratedRevision, hasGeometry));
        }
        return snapshots.AsReadOnly();
    }

    /// <summary>Restores a saved design. Settings that fail to deserialize are skipped and reported, never silently dropped.</summary>
    public IReadOnlyList<GeometryValidationIssue> Restore(IReadOnlyList<SettingSnapshot> snapshots)
    {
        if (snapshots is null) throw new ArgumentNullException(nameof(snapshots));
        var issues = new List<GeometryValidationIssue>();
        _settings.Clear();
        foreach (var snapshot in snapshots)
        {
            var definition = SettingPersistence.Deserialize(snapshot.Payload);
            if (definition is null)
            {
                issues.Add(new GeometryValidationIssue("setting.restore.invalid",
                    $"Setting '{snapshot.SettingId}' could not be restored from its saved payload.", GeometryValidationSeverity.Error));
                continue;
            }
            if (!string.Equals(definition.Id, snapshot.SettingId, StringComparison.Ordinal))
                issues.Add(new GeometryValidationIssue("setting.restore.id_mismatch",
                    $"Restored setting id '{definition.Id}' does not match the snapshot id '{snapshot.SettingId}'.",
                    GeometryValidationSeverity.Warning));
            _settings.Add(definition);
            Record(SettingOperationKind.Restore, definition, "restored from save");
        }
        return issues.AsReadOnly();
    }

    private SettingSnapshot Snapshot(string settingId)
    {
        var setting = Find(settingId);
        if (setting is null) return new SettingSnapshot(settingId, string.Empty, 0, 0, false);
        return new SettingSnapshot(settingId, SettingPersistence.Serialize(setting), setting.Revision, setting.GeneratedRevision,
            _engine?.LastValidResult(settingId) is not null);
    }

    private void Record(SettingOperationKind kind, SettingDefinition definition, string description)
    {
        var before = _settings.FindIndex(candidate => string.Equals(candidate.Id, definition.Id, StringComparison.Ordinal));
        _sequence++;
        _history.Add(new SettingOperation(_sequence, kind, definition.Id, description, DateTimeOffset.UtcNow,
            before >= 0 ? SettingPersistence.Serialize(definition) : string.Empty,
            SettingPersistence.Serialize(definition)));
        if (_history.Count > 500) _history.RemoveRange(0, _history.Count - 500);
        if (_undo.Count > MaximumUndoDepth)
        {
            // Trim oldest undo entries by rebuilding the stack.
            var kept = _undo.ToArray();
            _undo.Clear();
            for (var index = Math.Min(MaximumUndoDepth, kept.Length) - 1; index >= 0; index--) _undo.Push(kept[index]);
        }
    }
}
