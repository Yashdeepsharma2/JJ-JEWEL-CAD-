using System.Drawing;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Real Rhino display-only wire preview. Owns copies; never adds/deletes document objects or alters selection.</summary>
internal sealed class NativeGeometryPreview : DisplayConduit, IDisposable
{
    private readonly RhinoDoc _document;
    private readonly GeometryBase[] _breps;
    private readonly DisplayMaterial? _material;
    private bool _disposed;
    internal NativeGeometryPreview(RhinoDoc document, IEnumerable<GeometryBase> breps, Rhino.DocObjects.Material? material = null)
    {
        _document = document;
        var owned = new List<GeometryBase>();
        try
        {
            foreach (var brep in breps)
            {
                if (owned.Count >= 512 || !brep.IsValid || brep is not (Brep or Curve or Mesh or SubD)) throw new ArgumentException("Preview budget/geometry invalid.");
                owned.Add(brep.Duplicate());
            }
            if (owned.Count == 0) throw new ArgumentException("No valid geometry to preview.");
            _breps = owned.ToArray();
            _material = material is null ? null : new DisplayMaterial(material);
        }
        catch { foreach (var brep in owned) brep.Dispose(); throw; }
    }
    internal void Show() { if (_disposed) throw new ObjectDisposedException(nameof(NativeGeometryPreview)); Enabled = true; _document.Views.Redraw(); }
    internal void Hide() { Enabled = false; try { _document.Views.Redraw(); } catch { /* display failure must not mutate geometry */ } }
    protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e)
    {
        if (_disposed || e.RhinoDoc?.RuntimeSerialNumber != _document.RuntimeSerialNumber) return;
        foreach (var brep in _breps) e.IncludeBoundingBox(brep.GetBoundingBox(true));
    }
    protected override void PostDrawObjects(DrawEventArgs e)
    {
        if (_disposed || e.RhinoDoc?.RuntimeSerialNumber != _document.RuntimeSerialNumber ||
            RhinoDoc.ActiveDoc?.RuntimeSerialNumber != _document.RuntimeSerialNumber) return;
        foreach (var brep in _breps)
        {
            if (brep is Brep body)
            {
                if (_material is not null) e.Display.DrawBrepShaded(body, _material);
                e.Display.DrawBrepWires(body, Color.DeepSkyBlue);
            }
            else if (brep is SubD subd) e.Display.DrawSubDWires(subd, Color.DeepSkyBlue, 1f);
            else if (brep is Mesh mesh)
            {
                if (_material is not null) e.Display.DrawMeshShaded(mesh, _material);
                e.Display.DrawMeshWires(mesh, Color.DeepSkyBlue);
            }
            else if (brep is Curve curve) e.Display.DrawCurve(curve, Color.DeepSkyBlue);
        }
    }
    public void Dispose()
    {
        if (_disposed) return;
        Hide(); _disposed = true;
        foreach (var brep in _breps) brep.Dispose();
        _material?.Dispose();
    }
}
