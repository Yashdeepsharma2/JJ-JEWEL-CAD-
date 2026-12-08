using System;
using System.Globalization;
using System.IO;
using System.Linq;
using JJ.JewelCad.RhinoInside.Windows.Policy;
using Rhino;
using Rhino.DocObjects;
using Rhino.FileIO;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>Rhino SDK operations only. Caller dispatches on the owning UI thread.</summary>
internal sealed class NativeWorkspaceBackend : IWorkspaceBackend, IDisposable
{
    private long _epoch;
    private bool _disposed;

    public NativeWorkspaceBackend()
    {
        RhinoDoc.AddRhinoObject += Changed;
        RhinoDoc.DeleteRhinoObject += Changed;
        RhinoDoc.ReplaceRhinoObject += Changed;
        RhinoDoc.UndeleteRhinoObject += Changed;
        RhinoDoc.ModifyObjectAttributes += Changed;
        RhinoDoc.LayerTableEvent += Changed;
        RhinoDoc.DocumentPropertiesChanged += Changed;
        RhinoDoc.NewDocument += Changed;
        RhinoDoc.CloseDocument += Changed;
        RhinoDoc.EndOpenDocument += Changed;
    }

    private void Changed(object? sender, EventArgs e) => _epoch++;

    private static RhinoDoc Active() =>
        RhinoDoc.ActiveDoc ?? throw new InvalidOperationException("No active Rhino document.");

    public WorkspaceSnapshot Capture()
    {
        if (_disposed) throw new InvalidOperationException("Native workspace is closed.");
        var doc = Active();
        var epoch = _epoch;
        var layers = doc.Layers.Where(layer => !layer.IsDeleted)
            .Take(WorkspaceSnapshot.MaximumLayers + 1)
            .Select(layer => new WorkspaceLayer(layer.Id, layer.FullPath,
                layer.IsVisible, layer.IsLocked, layer.IsReference,
                layer.Index == doc.Layers.CurrentLayerIndex)).ToArray();
        if (_epoch != epoch || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != doc.RuntimeSerialNumber)
            throw new InvalidOperationException("Document changed while capturing layers.");
        // Modified/path supplement the event epoch. No hash is treated as hardware or file attestation.
        var revision = epoch.ToString(CultureInfo.InvariantCulture) + ":" + doc.Modified + ":" + doc.Path;
        return new WorkspaceSnapshot(new WorkspaceContext(doc.RuntimeSerialNumber, revision),
            doc.Path, doc.Modified, layers);
    }

    public bool FileExists(string path) => File.Exists(WorkspacePathPolicy.Validate(path));

    private RhinoDoc Expected(WorkspaceContext expected)
    {
        if (!expected.Matches(Capture().Context)) throw new InvalidOperationException("Stale native document context.");
        return Active();
    }

    public bool Save(string path, WorkspaceContext expected)
    {
        var doc = Expected(expected);
        path = WorkspacePathPolicy.Validate(path);
        using var options = new FileWriteOptions
        {
            WriteSelectedObjectsOnly = false,
            WriteGeometryOnly = false,
            WriteUserData = true,
            IncludeHistory = true,
            SuppressDialogBoxes = false
        };
        // Never set Modified=false by hand. Coordinator requires native path/dirty/file postconditions.
        return doc.WriteFile(path, options);
    }

    public bool OpenInitial(string path)
    {
        if (_disposed || RhinoDoc.ActiveDoc is not null) return false;
        path = WorkspacePathPolicy.Validate(path);
        if (!File.Exists(path) || !RhinoDoc.OpenFile(path)) return false;
        var opened = RhinoDoc.ActiveDoc;
        return opened is not null && WorkspacePathPolicy.SameFile(opened.Path, path);
    }

    public bool Open(string path, WorkspaceContext expected)
    {
        Expected(expected);
        path = WorkspacePathPolicy.Validate(path);
        if (!File.Exists(path)) return false;
        // Rhino retains its own unsaved-change handling as a second safety boundary.
        return RhinoDoc.OpenFile(path);
    }

    public bool ChangeLayer(Guid layerId, LayerChange change, WorkspaceContext expected)
    {
        var doc = Expected(expected);
        var original = doc.Layers.FirstOrDefault(layer => layer.Id == layerId && !layer.IsDeleted);
        if (original is null || original.IsReference) return false;
        var snapshot = new WorkspaceLayer(original.Id, original.FullPath, original.IsVisible,
            original.IsLocked, original.IsReference, original.Index == doc.Layers.CurrentLayerIndex);
        if (WorkspaceCoordinator.LayerRefusal(snapshot, change) is not null) return false;
        // Do not implicitly override a hidden/locked parent hierarchy.
        var parentId = original.ParentLayerId;
        var ancestors = 0;
        while (parentId != Guid.Empty)
        {
            if (++ancestors > 128) return false;
            var parent = doc.Layers.FirstOrDefault(layer => layer.Id == parentId && !layer.IsDeleted);
            if (parent is null || !parent.IsVisible || parent.IsLocked || parent.IsReference) return false;
            parentId = parent.ParentLayerId;
        }
        var undo = doc.BeginUndoRecord("JJ embedded workspace layer edit");
        if (undo == 0) return false;
        var applied = false;
        var ended = false;
        try
        {
            if (change == LayerChange.MakeCurrent)
                applied = doc.Layers.SetCurrentLayerIndex(original.Index, false);
            else
            {
                using var edited = original.Duplicate() as Layer;
                if (edited is null) return false;
                switch (change)
                {
                    case LayerChange.Show: edited.IsVisible = true; break;
                    case LayerChange.Hide: edited.IsVisible = false; break;
                    case LayerChange.Lock: edited.IsLocked = true; break;
                    case LayerChange.Unlock: edited.IsLocked = false; break;
                    default: return false;
                }
                applied = doc.Layers.Modify(edited, original.Index, false);
            }
        }
        finally
        {
            ended = doc.EndUndoRecord(undo);
            doc.Views.Redraw();
        }
        return applied && ended;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RhinoDoc.AddRhinoObject -= Changed;
        RhinoDoc.DeleteRhinoObject -= Changed;
        RhinoDoc.ReplaceRhinoObject -= Changed;
        RhinoDoc.UndeleteRhinoObject -= Changed;
        RhinoDoc.ModifyObjectAttributes -= Changed;
        RhinoDoc.LayerTableEvent -= Changed;
        RhinoDoc.DocumentPropertiesChanged -= Changed;
        RhinoDoc.NewDocument -= Changed;
        RhinoDoc.CloseDocument -= Changed;
        RhinoDoc.EndOpenDocument -= Changed;
    }
}
