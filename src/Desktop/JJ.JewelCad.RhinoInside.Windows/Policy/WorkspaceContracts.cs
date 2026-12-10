using System;
using System.Collections.Generic;
using System.Linq;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

public enum WorkspaceView
{
    Top,
    Perspective,
    Front,
    Right
}

public enum UnsavedDecision
{
    Cancel,
    Save,
    Discard
}

public enum LayerChange
{
    MakeCurrent,
    Show,
    Hide,
    Lock,
    Unlock
}

public sealed class WorkspaceContext
{
    public WorkspaceContext(uint document, string revision)
    {
        if (document == 0) throw new ArgumentOutOfRangeException(nameof(document));
        if (string.IsNullOrWhiteSpace(revision)) throw new ArgumentException("Revision is required.", nameof(revision));
        Document = document;
        Revision = revision;
    }

    public uint Document { get; }
    public string Revision { get; }

    public bool Matches(WorkspaceContext? other) =>
        other is not null && Document == other.Document &&
        string.Equals(Revision, other.Revision, StringComparison.Ordinal);
}

public sealed class WorkspaceLayer
{
    public WorkspaceLayer(Guid id, string path, bool visible, bool locked, bool reference, bool current)
    {
        if (id == Guid.Empty) throw new ArgumentException("Layer identity is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Layer path is required.", nameof(path));
        Id = id;
        Path = path;
        Visible = visible;
        Locked = locked;
        Reference = reference;
        Current = current;
    }

    public Guid Id { get; }
    public string Path { get; }
    public bool Visible { get; }
    public bool Locked { get; }
    public bool Reference { get; }
    public bool Current { get; }
    public string StateLabel => $"{(Current ? "● " : "")}{Path} · {(Visible ? "visible" : "hidden")} · {(Locked ? "locked" : "editable")}{(Reference ? " · reference" : "")}";
}

public sealed class WorkspaceSnapshot
{
    public const int MaximumLayers = 2000;

    public WorkspaceSnapshot(WorkspaceContext context, string? filePath, bool modified,
        IEnumerable<WorkspaceLayer> layers)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        FilePath = filePath;
        Modified = modified;
        var copy = layers?.Take(MaximumLayers + 1).ToArray() ?? throw new ArgumentNullException(nameof(layers));
        if (copy.Length > MaximumLayers) throw new InvalidOperationException("Layer budget exceeded; partial lists are not accepted.");
        if (copy.Any(layer => layer is null)) throw new ArgumentException("Null layer row.", nameof(layers));
        if (copy.Select(layer => layer.Id).Distinct().Count() != copy.Length)
            throw new ArgumentException("Duplicate layer identities.", nameof(layers));
        if (copy.Count(layer => layer.Current) > 1)
            throw new ArgumentException("More than one current layer.", nameof(layers));
        Layers = Array.AsReadOnly(copy);
    }

    public WorkspaceContext Context { get; }
    public string? FilePath { get; }
    public bool Modified { get; }
    public IReadOnlyList<WorkspaceLayer> Layers { get; }
}

/// <summary>Explicit native boundary. Implementations must never clear Modified to suppress prompts.</summary>
public interface IWorkspaceBackend
{
    public WorkspaceSnapshot Capture();
    public bool FileExists(string path);
    public bool Save(string path, WorkspaceContext expected);
    public bool Open(string path, WorkspaceContext expected);
    public bool ChangeLayer(Guid layerId, LayerChange change, WorkspaceContext expected);
}

public interface IWorkspacePrompts
{
    public UnsavedDecision DecideUnsaved(string operation, WorkspaceSnapshot snapshot);
    public string? ChooseSavePath(string? existingPath);
    public bool ConfirmOverwrite(string path);
    public bool ConfirmLayerChange(WorkspaceLayer layer, LayerChange change);
}

public sealed class WorkspaceResult
{
    private WorkspaceResult(bool succeeded, bool cancelled, string message)
    {
        Succeeded = succeeded;
        Cancelled = cancelled;
        Message = message;
    }

    public bool Succeeded { get; }
    public bool Cancelled { get; }
    public string Message { get; }
    public static WorkspaceResult Success(string message) => new(true, false, message);
    public static WorkspaceResult Cancel(string message) => new(false, true, message);
    public static WorkspaceResult Failure(string message) => new(false, false, message);
}
