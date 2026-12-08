using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using Rhino;
using Rhino.Display;
using Rhino.Runtime.InProcess;
using RhinoWindows.Forms.Controls;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>Experimental in-process Rhino viewport. No cross-process HWND reparenting or generated geometry.</summary>
internal sealed class EmbeddedRhinoView : UserControl, IDisposable
{
    private readonly RhinoCore _core;
    private readonly ViewportControl _viewport;
    private readonly WindowsFormsHost _host;
    private readonly ListBox _layers = new() { MinWidth = 180 };
    private readonly ComboBox _modes = new() { MinWidth = 160, DisplayMemberPath = "EnglishName" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private uint? _document;
    private bool _disposed;

    public EmbeddedRhinoView(IntPtr owner)
    {
        Dispatcher.VerifyAccess();
        _core = new RhinoCore(null, WindowStyle.Hidden, owner);
        try
        {
            if (RhinoApp.Version.Major != 8) throw new NotSupportedException("This experimental adapter targets Rhino 8 only.");
            _viewport = new ViewportControl { Dock = System.Windows.Forms.DockStyle.Fill };
            _host = new WindowsFormsHost { Child = _viewport };
            var root = new DockPanel();
            var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
            var refresh = new Button { Content = "Refresh native layers / modes", Margin = new Thickness(6) };
            refresh.Click += (_, _) => RefreshNativeState();
            var apply = new Button { Content = "Apply display mode", Margin = new Thickness(6) };
            apply.Click += (_, _) => ApplyMode();
            toolbar.Children.Add(refresh); toolbar.Children.Add(_modes); toolbar.Children.Add(apply);
            DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);
            DockPanel.SetDock(_status, Dock.Bottom); root.Children.Add(_status);
            DockPanel.SetDock(_layers, Dock.Right); root.Children.Add(_layers);
            root.Children.Add(_host);
            Content = root;
            RefreshNativeState();
        }
        catch
        {
            _host?.Dispose();
            _viewport?.Dispose();
            _core.Dispose();
            throw;
        }
    }

    private void RefreshNativeState()
    {
        Dispatcher.VerifyAccess();
        _document = null;
        _layers.Items.Clear();
        _modes.ItemsSource = DisplayModeDescription.GetDisplayModes();
        _modes.SelectedItem = ((DisplayModeDescription[])_modes.ItemsSource)
            .FirstOrDefault(mode => mode.Id == _viewport.Viewport.DisplayMode.Id);
        var doc = RhinoDoc.ActiveDoc;
        if (doc is null) { _status.Text = "Rhino core loaded; no active document. No CAD readiness claim."; return; }
        var layers = doc.Layers.Where(layer => !layer.IsDeleted).Take(2001).ToArray();
        if (layers.Length > 2000) { _status.Text = "Layer budget exceeded; no partial list shown."; return; }
        foreach (var layer in layers)
            _layers.Items.Add($"{layer.FullPath} · visible={layer.IsVisible} · locked={layer.IsLocked}");
        _document = doc.RuntimeSerialNumber;
        _status.Text = $"Experimental embedded Rhino {RhinoApp.Version.Major} · document {_document} · native viewport. Layers read-only; editing, picking and save/open integration not validated.";
        _viewport.Refresh();
    }

    private void ApplyMode()
    {
        Dispatcher.VerifyAccess();
        if (_document is null || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != _document)
        { _status.Text = "Active document changed or unavailable. Refresh first."; return; }
        if (_modes.SelectedItem is not DisplayModeDescription selected) return;
        var mode = DisplayModeDescription.GetDisplayModes().FirstOrDefault(item => item.Id == selected.Id);
        if (mode is null) { _status.Text = "Display mode removed. Refresh first."; return; }
        _viewport.Viewport.DisplayMode = mode;
        _viewport.Refresh();
    }

    public void Dispose()
    {
        Dispatcher.VerifyAccess();
        if (_disposed) return;
        _disposed = true;
        // Native controls must release their handles before the Rhino runtime exits.
        _host.Child = null;
        _viewport.Dispose();
        _host.Dispose();
        _core.Dispose();
    }
}
