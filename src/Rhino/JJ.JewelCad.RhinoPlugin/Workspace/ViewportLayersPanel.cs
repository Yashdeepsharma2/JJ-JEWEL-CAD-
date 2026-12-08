using System.Runtime.InteropServices;
using Eto.Drawing;
using Eto.Forms;
using Rhino;
using Rhino.Display;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Real Rhino LayerTable and active-view display controls; no proxy viewport or copied geometry.</summary>
[Guid("D16682F1-C22C-4E57-88CF-CE6006D8B3FD")]
public sealed class ViewportLayersPanel : Panel
{
    private readonly ListBox _layers = new() { Height = 260 };
    private readonly DropDown _modes = new();
    private readonly Label _status = new() { Text = "Refresh to capture the active Rhino document and viewport." };
    private Guid[] _layerIds = Array.Empty<Guid>();
    private Guid[] _modeIds = Array.Empty<Guid>();
    private uint? _document;
    private Guid? _viewport;

    public ViewportLayersPanel(uint documentSerialNumber)
    {
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = "JJ · Native viewport & layers" });
        layout.AddRow(new Label { Text = "Uses Rhino's actual active document. No geometry is created or copied." });
        layout.AddRow(_status);
        AddButton(layout, "Refresh document / view", Refresh);
        layout.AddRow(new Label { Text = "Layers · full path / native visible and locked flags" });
        layout.AddRow(_layers);
        AddButton(layout, "Make selected layer current", MakeCurrent);
        layout.AddRow(new Label { Text = "Active viewport display mode" });
        layout.AddRow(_modes);
        AddButton(layout, "Apply display mode to captured view", ApplyMode);
        layout.AddRow(new Label { Text = "Select a viewport in Rhino, then Refresh. Switching document or active view invalidates actions.\nHidden, locked, deleted and reference layers cannot become current here.\nLayer flags are read-only in this increment; use Rhino's Layers panel to edit them.\nThis panel runs inside Rhino, not an embedded WPF viewport." });
        Content = new Scrollable { Content = layout };
    }

    private void AddButton(DynamicLayout layout, string text, Action action)
    {
        var button = new Button { Text = text };
        button.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            { _status.Text = "Not applied: " + exception.Message; }
        };
        layout.AddRow(button);
    }

    private RhinoDoc CapturedDocument()
    {
        var doc = RhinoDoc.ActiveDoc ?? throw new InvalidOperationException("No active document.");
        if (_document != doc.RuntimeSerialNumber || _viewport != doc.Views.ActiveView?.ActiveViewport.Id)
            throw new InvalidOperationException("Document or active viewport changed. Refresh before applying.");
        return doc;
    }

    private void Refresh()
    {
        _document = null; _viewport = null;
        _layers.Items.Clear(); _modes.Items.Clear();
        _layerIds = Array.Empty<Guid>(); _modeIds = Array.Empty<Guid>();
        var doc = RhinoDoc.ActiveDoc ?? throw new InvalidOperationException("No active document.");
        var view = doc.Views.ActiveView ?? throw new InvalidOperationException("No active viewport.");
        var layers = doc.Layers.Where(layer => !layer.IsDeleted).Take(2001).ToArray();
        if (layers.Length > 2000) throw new InvalidOperationException("More than 2000 layers: no partial list shown. Use native Layers panel.");
        var modes = DisplayModeDescription.GetDisplayModes();
        _layerIds = layers.Select(layer => layer.Id).ToArray();
        _modeIds = modes.Select(mode => mode.Id).ToArray();
        foreach (var layer in layers)
            _layers.Items.Add($"{(layer.Index == doc.Layers.CurrentLayerIndex ? "● " : "")}{layer.FullPath} | visible={layer.IsVisible} | locked={layer.IsLocked}");
        foreach (var mode in modes) _modes.Items.Add(mode.EnglishName);
        _modes.SelectedIndex = Array.IndexOf(_modeIds, view.ActiveViewport.DisplayMode.Id);
        _document = doc.RuntimeSerialNumber;
        _viewport = view.ActiveViewport.Id;
        _status.Text = $"Document {doc.RuntimeSerialNumber} · {view.ActiveViewport.Name} · {layers.Length} layers";
    }

    private void MakeCurrent()
    {
        var doc = CapturedDocument();
        var selected = _layers.SelectedIndex;
        if (selected < 0 || selected >= _layerIds.Length) throw new InvalidOperationException("Select a layer.");
        var layer = doc.Layers.FirstOrDefault(item => item.Id == _layerIds[selected]);
        if (layer is null || layer.IsDeleted || layer.IsReference || layer.IsLocked || !layer.IsVisible)
            throw new InvalidOperationException("Layer missing or protected; refresh and choose an editable visible layer.");
        if (!doc.Layers.SetCurrentLayerIndex(layer.Index, false)) throw new InvalidOperationException("Rhino refused the current-layer change.");
        Refresh();
    }

    private void ApplyMode()
    {
        var doc = CapturedDocument();
        var selected = _modes.SelectedIndex;
        if (selected < 0 || selected >= _modeIds.Length) throw new InvalidOperationException("Select a display mode.");
        var mode = DisplayModeDescription.GetDisplayModes().FirstOrDefault(item => item.Id == _modeIds[selected])
            ?? throw new InvalidOperationException("Display mode removed; refresh.");
        var view = doc.Views.ActiveView ?? throw new InvalidOperationException("No active view.");
        view.ActiveViewport.DisplayMode = mode;
        view.Redraw();
        Refresh();
    }
}
