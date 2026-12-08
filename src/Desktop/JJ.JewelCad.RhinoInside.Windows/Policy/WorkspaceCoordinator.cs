using System;
using System.Linq;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

/// <summary>
/// Synchronous UI-thread policy for native file/layer operations. No scripts, geometry generation,
/// fabricated IDs, or silent document adoption. Native SDK actions remain independently validated.
/// </summary>
public sealed class WorkspaceCoordinator
{
    private readonly IWorkspaceBackend _backend;
    private readonly IWorkspacePrompts _prompts;
    private readonly Func<bool> _mayEdit;
    private bool _busy;

    public WorkspaceCoordinator(IWorkspaceBackend backend, IWorkspacePrompts prompts, Func<bool> mayEdit)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _prompts = prompts ?? throw new ArgumentNullException(nameof(prompts));
        _mayEdit = mayEdit ?? throw new ArgumentNullException(nameof(mayEdit));
    }

    public bool IsBusy => _busy;

    public WorkspaceResult Save(bool saveAs = false) => Run(() => SaveCore(saveAs));

    public WorkspaceResult Open(string path) => Run(() =>
    {
        var target = WorkspacePathPolicy.Validate(path);
        if (!_backend.FileExists(target)) return WorkspaceResult.Failure("Document file no longer exists.");
        var original = _backend.Capture();
        if (WorkspacePathPolicy.SameFile(original.FilePath, target))
            return WorkspaceResult.Cancel("That document is already active; not reopened.");
        var decision = ResolveUnsaved("open another document", original);
        if (!decision.Succeeded) return decision;
        var current = _backend.Capture();
        // Saving may legitimately update revision, but never silently replace the active document.
        if (current.Context.Document != original.Context.Document)
            return WorkspaceResult.Failure("Active document changed while preparing open.");
        if (!_backend.FileExists(target)) return WorkspaceResult.Failure("Target file disappeared before open.");
        if (!_backend.Open(target, current.Context))
            return WorkspaceResult.Failure("Rhino did not confirm document open. Inspect the current document; no success assumed.");
        var opened = _backend.Capture();
        if (!WorkspacePathPolicy.SameFile(opened.FilePath, target))
            return WorkspaceResult.Failure("Rhino returned a different document path. Inspect before editing.");
        return WorkspaceResult.Success("Document open confirmed. Refreshing native viewport and layer state.");
    });

    public WorkspaceResult PrepareClose() => Run(() =>
    {
        var original = _backend.Capture();
        var decision = ResolveUnsaved("close the embedded workspace", original);
        if (!decision.Succeeded) return decision;
        var current = _backend.Capture();
        if (current.Context.Document != original.Context.Document)
            return WorkspaceResult.Failure("Active document changed during close approval; close cancelled.");
        return WorkspaceResult.Success("Document close approved. No runtime disposal has occurred yet.");
    });

    public WorkspaceResult ChangeLayer(WorkspaceSnapshot displayed, Guid layerId, LayerChange change) => Run(() =>
    {
        if (displayed is null) throw new ArgumentNullException(nameof(displayed));
        if (!Enum.IsDefined(typeof(LayerChange), change)) throw new ArgumentException("Unsupported layer action.");
        if (!_mayEdit()) return WorkspaceResult.Failure("A current verified machine plan is required to edit layers.");
        var current = _backend.Capture();
        if (!displayed.Context.Matches(current.Context))
            return WorkspaceResult.Failure("Layer/document state changed. Refresh before applying.");
        var layer = current.Layers.FirstOrDefault(item => item.Id == layerId);
        if (layer is null) return WorkspaceResult.Failure("Selected layer no longer exists.");
        var refusal = LayerRefusal(layer, change);
        if (refusal is not null) return WorkspaceResult.Failure(refusal);
        if (!_prompts.ConfirmLayerChange(layer, change)) return WorkspaceResult.Cancel("Layer edit cancelled.");
        if (!_mayEdit()) return WorkspaceResult.Failure("Machine plan is no longer verified; no edit applied.");
        var approved = _backend.Capture();
        if (!current.Context.Matches(approved.Context))
            return WorkspaceResult.Failure("Document changed during approval. Refresh and review again.");
        if (!_backend.ChangeLayer(layer.Id, change, approved.Context))
            return WorkspaceResult.Failure("Rhino did not confirm the layer edit; refresh and inspect. Undo may be required.");
        var after = _backend.Capture();
        if (after.Context.Document != approved.Context.Document)
            return WorkspaceResult.Failure("Active document changed after the layer edit. Inspect native document state.");
        var edited = after.Layers.FirstOrDefault(item => item.Id == layerId);
        if (edited is null || !LayerPostcondition(edited, change))
            return WorkspaceResult.Failure("Layer postcondition not confirmed; refresh and inspect before continuing.");
        return WorkspaceResult.Success("Native layer change confirmed. Rhino Undo is available; geometry was not replaced.");
    });

    public static string? LayerRefusal(WorkspaceLayer layer, LayerChange change)
    {
        if (layer.Reference) return "Reference layers are protected.";
        if (layer.Current && change is LayerChange.Hide or LayerChange.Lock)
            return "The current layer cannot be hidden or locked here. Choose another current layer first.";
        if (change == LayerChange.MakeCurrent && (!layer.Visible || layer.Locked))
            return "Only a visible, unlocked layer may become current.";
        if (layer.Locked && change is not LayerChange.Unlock)
            return "Unlock the layer explicitly before other edits.";
        return null;
    }

    private static bool LayerPostcondition(WorkspaceLayer layer, LayerChange change) => change switch
    {
        LayerChange.MakeCurrent => layer.Current,
        LayerChange.Show => layer.Visible,
        LayerChange.Hide => !layer.Visible,
        LayerChange.Lock => layer.Locked,
        LayerChange.Unlock => !layer.Locked,
        _ => false
    };

    private WorkspaceResult SaveCore(bool saveAs)
    {
        var before = _backend.Capture();
        var path = saveAs || string.IsNullOrWhiteSpace(before.FilePath)
            ? _prompts.ChooseSavePath(before.FilePath)
            : before.FilePath;
        if (path is null) return WorkspaceResult.Cancel("Save cancelled; document remains open.");
        path = WorkspacePathPolicy.Validate(path);
        if (_backend.FileExists(path) && !WorkspacePathPolicy.SameFile(path, before.FilePath) && !_prompts.ConfirmOverwrite(path))
            return WorkspaceResult.Cancel("Overwrite declined; document remains open.");
        var approved = _backend.Capture();
        if (!before.Context.Matches(approved.Context))
            return WorkspaceResult.Failure("Document changed during save approval. Retry after inspection.");
        if (!_backend.Save(path, approved.Context))
            return WorkspaceResult.Failure("Rhino did not confirm save. Document remains open; do not discard changes.");
        var after = _backend.Capture();
        if (after.Context.Document != before.Context.Document || after.Modified ||
            !WorkspacePathPolicy.SameFile(after.FilePath, path) || !_backend.FileExists(path))
            return WorkspaceResult.Failure("Save postconditions not confirmed. Document remains open; inspect native file state.");
        return WorkspaceResult.Success("Native .3dm save confirmed; no independent save/reopen integrity certification.");
    }

    private WorkspaceResult ResolveUnsaved(string operation, WorkspaceSnapshot original)
    {
        if (!original.Modified) return WorkspaceResult.Success("No unsaved changes reported.");
        var decision = _prompts.DecideUnsaved(operation, original);
        var afterPrompt = _backend.Capture();
        if (!original.Context.Matches(afterPrompt.Context))
            return WorkspaceResult.Failure("Document changed while the unsaved-changes prompt was open.");
        return decision switch
        {
            UnsavedDecision.Save => SaveCore(false),
            UnsavedDecision.Discard => WorkspaceResult.Success("Explicit discard approved; Modified flag has not been cleared."),
            _ => WorkspaceResult.Cancel("Operation cancelled; unsaved document preserved.")
        };
    }

    private WorkspaceResult Run(Func<WorkspaceResult> action)
    {
        if (_busy) return WorkspaceResult.Failure("Another workspace operation is in progress.");
        _busy = true;
        try { return action(); }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            // Do not persist provider/config values or imply native rollback on exceptions.
            return WorkspaceResult.Failure("Workspace operation refused/failed (" + exception.GetType().Name + "). Inspect the document; no success or rollback assumed.");
        }
        finally { _busy = false; }
    }
}
