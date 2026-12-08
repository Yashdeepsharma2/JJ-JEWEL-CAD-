using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using JJ.JewelCad.RhinoInside.Windows.Policy;
using Rhino.Display;
using RhinoWindows.Forms.Controls;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>One real native view. Projection failure refuses construction, never relabels the wrong camera.</summary>
internal sealed class EmbeddedViewportTile : Border, IDisposable
{
    private readonly WindowsFormsHost _host;
    private bool _disposed;
    public ViewportControl Native { get; }
    public WorkspaceView Kind { get; }
    public event EventHandler? Activated;

    public EmbeddedViewportTile(WorkspaceView kind)
    {
        Kind = kind;
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "BorderBrush");
        Margin = new Thickness(2);
        Native = new ViewportControl { Dock = System.Windows.Forms.DockStyle.Fill };
        _host = new WindowsFormsHost { Child = Native };
        try
        {
            var projection = kind switch
            {
                WorkspaceView.Top => DefinedViewportProjection.Top,
                WorkspaceView.Front => DefinedViewportProjection.Front,
                WorkspaceView.Right => DefinedViewportProjection.Right,
                _ => DefinedViewportProjection.Perspective
            };
            if (!Native.Viewport.SetProjection(projection, kind.ToString(), true))
                throw new InvalidOperationException("Rhino refused the requested viewport projection.");
            var dock = new DockPanel();
            var caption = new TextBlock { Text = kind.ToString(), Padding = new Thickness(8, 4, 8, 4) };
            caption.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            DockPanel.SetDock(caption, Dock.Top);
            dock.Children.Add(caption);
            dock.Children.Add(_host);
            Child = dock;
            Native.MouseDown += OnMouseDown;
            Native.Enter += OnEnter;
        }
        catch
        {
            _host.Child = null;
            Native.Dispose();
            _host.Dispose();
            throw;
        }
    }

    private void OnMouseDown(object? sender, System.Windows.Forms.MouseEventArgs e) => Activated?.Invoke(this, EventArgs.Empty);
    private void OnEnter(object? sender, EventArgs e) => Activated?.Invoke(this, EventArgs.Empty);

    public void ZoomExtents()
    {
        if (!Native.Viewport.ZoomExtents()) throw new InvalidOperationException("Rhino could not zoom extents.");
        Native.Refresh();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Native.MouseDown -= OnMouseDown;
        Native.Enter -= OnEnter;
        _host.Child = null;
        Native.Dispose();
        _host.Dispose();
    }
}
