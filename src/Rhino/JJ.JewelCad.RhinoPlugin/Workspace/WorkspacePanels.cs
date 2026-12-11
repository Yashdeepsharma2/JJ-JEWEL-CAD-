using System.Runtime.InteropServices;
using Eto.Drawing;
using Eto.Forms;
using Rhino;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Native Rhino panel lifecycle; polling is UI-thread-only and runs only while the panel is visible.</summary>
public abstract class LiveWorkspacePanel : Panel, IPanel
{
    private readonly UITimer _refresh = new() { Interval = 0.75 };
    protected readonly Label DocumentStatus = new() { Text = "No active Rhino document." };
    protected LiveWorkspacePanel()
    {
        _refresh.Elapsed += (_, _) => RefreshSafely();
        Disposed += (_, _) => { _refresh.Stop(); _refresh.Dispose(); };
    }
    protected abstract void RefreshDocument(RhinoDoc? document);
    private void RefreshSafely()
    {
        try
        {
            var document = RhinoDoc.ActiveDoc;
            DocumentStatus.Text = document is null ? "No active Rhino document. Open or create one in Rhino." :
                $"{document.Name ?? "Untitled"} | document {document.RuntimeSerialNumber}\nRevision: {JJJewelCadPlugin.Instance?.WorkspaceRevision(document) ?? "unavailable"} | {document.ModelUnitSystem}";
            RefreshDocument(document);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            DocumentStatus.Text = "Document context unavailable. Retry after Rhino finishes its current operation.";
            RefreshDocument(null);
        }
    }
    public void PanelShown(uint documentSerialNumber, ShowPanelReason reason) { RefreshSafely(); _refresh.Start(); }
    public void PanelHidden(uint documentSerialNumber, ShowPanelReason reason) => _refresh.Stop();
    public void PanelClosing(uint documentSerialNumber, bool onCloseDocument) => _refresh.Stop();
}

[Guid("F0785E0C-4247-4479-86EE-A1DD5349A028")]
public sealed class JewelleryPropertiesPanel : LiveWorkspacePanel
{
    private readonly TextArea _properties = new() { ReadOnly = true, Height = 330, Wrap = true };
    private readonly TextBox _search = new() { PlaceholderText = "Search command categories…" };
    private readonly StackLayout _commands = new() { Spacing = 5 };
    private readonly Label _commandStatus = new() { Text = "Native commands operate on the active Rhino document." };
    private bool _hasDocument;
    private string? _selectedCategory;
    private bool _millimetreDocument;
    public JewelleryPropertiesPanel(uint documentSerialNumber)
    {
        var layout = new DynamicLayout { Padding = new Padding(10), DefaultSpacing = new Size(6, 8) };
        layout.AddRow(new Label { Text = "JJ-JEWEL-CAD — Jewellery Properties & Tools" });
        layout.AddRow(DocumentStatus);
        layout.AddRow(_properties);
        var masterStudio = new Button { Text = "Master Design Studio — existing tools / selected-object receipts" };
        masterStudio.Click += (_,_) => Panels.OpenPanel(typeof(MasterDesignStudioPanel).GUID);
        layout.AddRow(masterStudio);

        var smartLibrary = new Button { Text = "Smart Components — browse / edit selected / replace" };
        smartLibrary.Click += (_,_) => Panels.OpenPanel(typeof(SmartComponentLibraryPanel).GUID);
        layout.AddRow(smartLibrary);
        var rendering = new Button { Text = "Rendering & Visualization — same Rhino document" };
        rendering.Click += (_,_) => Panels.OpenPanel(typeof(JewelleryRenderingPanel).GUID);
        layout.AddRow(rendering);
        var animation = new Button { Text = "Animation Studio — camera preview / viewport sequence" };
        var intelligentSetting=new Button { Text = "Intelligent Stone Setting — analyze / configure / review" };
        intelligentSetting.Click+=(_,_)=>Panels.OpenPanel(typeof(IntelligentSettingPanel).GUID);layout.AddRow(intelligentSetting);
        layout.AddRow(new Label { Text = "Advanced AI setting planning is not connected to this panel. Existing reviewed AI prong/bezel proposal routes remain separate; no complete provider-to-Rhino automation claim." });
        var decoration=new Button { Text = "Surface Decoration / Engraving Designer — explicit local review" };
        decoration.Click+=(_,_)=>Panels.OpenPanel(typeof(DecorationDesignerPanel).GUID);layout.AddRow(decoration);
        layout.AddRow(new Label { Text = "Advanced AI decoration generation/history is not connected. No image-to-decoration or arbitrary script execution claim." });
        var patterns = new Button { Text = "Advanced Pattern & Array Designer" };
        patterns.Click += (_,_) => Panels.OpenPanel(typeof(PatternDesignerPanel).GUID);
        layout.AddRow(patterns);
        var surfaces = new Button { Text = "Advanced Curve / NURBS / SubD Workshop" };
        surfaces.Click += (_,_) => Panels.OpenPanel(typeof(SurfaceWorkshopPanel).GUID);
        layout.AddRow(surfaces);
        var files = new Button { Text = "CAD Files — native archive inspection / export" };
        files.Click += (_,_) => Panels.OpenPanel(typeof(CadFileWorkspacePanel).GUID);
        layout.AddRow(files);
        var manufacturing = new Button { Text = "Manufacturing preparation / STL" };
        manufacturing.Click += (_,_) => Panels.OpenPanel(typeof(JewelleryManufacturingPanel).GUID);
        layout.AddRow(manufacturing);
        animation.Click += (_,_) => Panels.OpenPanel(typeof(JewelleryAnimationPanel).GUID);
        layout.AddRow(animation);
        layout.AddRow(new Label { Text = "Command access (not a replacement for the pending top ribbon)" });
        layout.AddRow(_search);
        layout.AddRow(_commandStatus);
        layout.AddRow(_commands);
        layout.Add(null);
        _search.TextChanged += (_, _) => RebuildCommands();
        RebuildCommands();
        Content = new Scrollable { Content = layout };
    }
    private void RebuildCommands()
    {
        _commands.Items.Clear();
        var query = _search.Text ?? string.Empty;
        foreach (var command in JJ.JewelCad.Application.Cad.NativeCadCommandCatalog.Commands.Where(c =>
            (c.Category + " " + c.Name).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
        {
            var unavailable = JJ.JewelCad.Application.Cad.NativeCadCommandCatalog.UnavailableReason(command.Id, _hasDocument, _selectedCategory, _millimetreDocument);
            var button = new Button { Text = command.Category + " · " + command.Name + "…", Enabled = unavailable is null,
                ToolTip = unavailable ?? "Typed parameter form and explicit approval; source not runtime verified." };
            button.Click += (_, _) =>
            {
                var document = RhinoDoc.ActiveDoc;
                if (document is not null) NativeCadCommandDispatcher.Run(document, command.Id);
            };
            _commands.Items.Add(button);
        }
        foreach (var entry in WorkspaceCommandCatalog.Items.Where(c =>
            (c.Category + " " + c.Name).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
        {
            var button = new Button { Text = entry.Category + " · " + entry.Name + (entry.Action is null ? " — unavailable" : ""),
                Enabled = _hasDocument && entry.Action is not null, ToolTip = entry.Availability };
            button.Click += (_, _) =>
            {
                if (entry.Action is null || RhinoDoc.ActiveDoc is null) return;
                var document = RhinoDoc.ActiveDoc;
                if (document is null) return;
                switch (entry.Action)
                {
                    case WorkspaceAction.OpenFileWorkspace: Panels.OpenPanel(typeof(CadFileWorkspacePanel).GUID); break;
                    case WorkspaceAction.OpenProperties: Panels.OpenPanel(typeof(JewelleryPropertiesPanel).GUID); break;
                    case WorkspaceAction.OpenSettings: Panels.OpenPanel(typeof(IntelligentSettingPanel).GUID); break;
                    case WorkspaceAction.OpenComponents: Panels.OpenPanel(typeof(SmartComponentLibraryPanel).GUID); break;
                    case WorkspaceAction.OpenPatterns: Panels.OpenPanel(typeof(PatternDesignerPanel).GUID); break;
                    case WorkspaceAction.OpenRendering: Panels.OpenPanel(typeof(JewelleryRenderingPanel).GUID); break;
                    case WorkspaceAction.OpenManufacturing: Panels.OpenPanel(typeof(JewelleryManufacturingPanel).GUID); break;
                    case WorkspaceAction.OpenLayers: Panels.OpenPanel(typeof(ViewportLayersPanel).GUID); break;
                    case WorkspaceAction.OpenHistory: Panels.OpenPanel(typeof(OperationHistoryPanel).GUID); break;
                    case WorkspaceAction.OpenSurface: Panels.OpenPanel(typeof(SurfaceWorkshopPanel).GUID); break;
                    case WorkspaceAction.Redraw: document.Views.Redraw(); break;
                    case WorkspaceAction.ZoomExtents:
                        document.Views.ActiveView?.ActiveViewport.ZoomExtents();
                        document.Views.Redraw();
                        break;
                    case WorkspaceAction.Deselect:
                        document.Objects.UnselectAll();
                        document.Views.Redraw();
                        break;
                }
                _commandStatus.Text = "Typed host action/panel requested. Opening a panel does not execute its tools or certify native results.";
            };
            _commands.Items.Add(button);
        }
        if (_commands.Items.Count == 0) _commands.Items.Add(new Label { Text = "No matching commands." });
    }
    protected override void RefreshDocument(RhinoDoc? document)
    {
        var selected = document?.Objects.GetSelectedObjects(false, false).Take(65).ToArray();
        var category = selected is { Length: 1 } && selected[0].Attributes.GetUserString("JJ.JewelCad.Managed") == "1" ?
            selected[0].Attributes.GetUserString("JJ.JewelCad.Category") : null;
        var millimetres = document?.ModelUnitSystem == UnitSystem.Millimeters;
        if (_hasDocument != (document is not null) || _selectedCategory != category || _millimetreDocument != millimetres)
        {
            _hasDocument = document is not null; _selectedCategory = category; _millimetreDocument = millimetres;
            RebuildCommands();
        }
        if (document is null || selected is null) { SetProperties("No live selection. Properties cleared."); return; }
        if (selected.Length == 0) { SetProperties("Select an object in Rhino to inspect actual properties.\nNo geometry parameters are inferred from appearance."); return; }
        var lines = new List<string>();
        foreach (var obj in selected.Take(64))
        {
            var layer = document.Layers.FindIndex(obj.Attributes.LayerIndex);
            lines.Add($"Object: {obj.Id}\nName: {obj.Attributes.Name}\nType: {obj.ObjectType}\nLayer: {layer?.Name ?? "unavailable"}");
            foreach (var key in new[] { "DesignId", "ComponentId", "Category", "ParameterVersion", "Parameters" })
            {
                var value = obj.Attributes.GetUserString("JJ.JewelCad." + key);
                if (!string.IsNullOrEmpty(value)) lines.Add(key + ": " + (value.Length > 4000 ? value.Substring(0, 4000) + " [truncated]" : value));
            }
            lines.Add("Material assignment index: " + obj.Attributes.MaterialIndex + " (not a certified metal or purity)");
            lines.Add("Use matching registered native edit controls above where available; unsupported edits stay disabled. Manufacturing measurements are not performed by this property summary.\n");
        }
        if (selected.Length > 64) lines.Add("Selection truncated to 64 objects. Refine selection in Rhino.");
        SetProperties(string.Join("\n", lines));
    }
    private void SetProperties(string text) { if (_properties.Text != text) _properties.Text = text; }
}
