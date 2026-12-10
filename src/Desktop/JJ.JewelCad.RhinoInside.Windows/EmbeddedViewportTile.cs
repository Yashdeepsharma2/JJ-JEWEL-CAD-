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
    private readonly TextBlock _inputHint = new() { Padding = new Thickness(8, 2, 8, 4), TextWrapping = TextWrapping.Wrap };
    private readonly ViewportContextGesture _contextGesture = new();
    public ViewportControl Native { get; }
    public WorkspaceView Kind { get; }
    public event EventHandler? Activated;
    public event EventHandler? ContextRequested;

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
            ResetInputHint();
            DockPanel.SetDock(_inputHint, Dock.Bottom);
            dock.Children.Add(_inputHint);
            dock.Children.Add(_host);
            Child = dock;
            Native.MouseDown += OnMouseDown;
            Native.Enter += OnEnter;
            Native.KeyDown += OnModifierChanged;
            Native.KeyUp += OnModifierChanged;
            Native.Leave += OnInputLeave;
            Native.MouseLeave += OnInputLeave;
            Native.MouseMove += OnMouseMove;
            Native.MouseUp += OnMouseUp;
            Native.MouseCaptureChanged += OnCaptureChanged;
        }
        catch
        {
            _host.Child = null;
            Native.Dispose();
            _host.Dispose();
            throw;
        }
    }

    private void OnMouseDown(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        _contextGesture.Cancel();
        if (e.Button == System.Windows.Forms.MouseButtons.Right &&
            System.Windows.Forms.Control.ModifierKeys == System.Windows.Forms.Keys.None)
            _contextGesture.Begin(e.X, e.Y);
        UpdateInputHint();
        Activated?.Invoke(this, EventArgs.Empty);
    }

    private void OnMouseMove(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        UpdateInputHint();
        _contextGesture.Move(e.X, e.Y, e.Button == System.Windows.Forms.MouseButtons.Right &&
            System.Windows.Forms.Control.ModifierKeys == System.Windows.Forms.Keys.None);
    }

    private void UpdateInputHint()
    {
        if (_disposed) return;
        var keys = System.Windows.Forms.Control.ModifierKeys;
        _inputHint.Text = ViewportSelectionPolicy.DescribeModifiers(
            (keys & System.Windows.Forms.Keys.Shift) != 0,
            (keys & System.Windows.Forms.Keys.Control) != 0,
            (keys & System.Windows.Forms.Keys.Alt) != 0);
    }

    private void ResetInputHint() => _inputHint.Text = "Input guide — hover/click tile for modifier intent";
    private void OnModifierChanged(object? sender, System.Windows.Forms.KeyEventArgs e) => UpdateInputHint();
    private void OnInputLeave(object? sender, EventArgs e)
    {
        ResetInputHint();
        _contextGesture.Cancel();
    }

    private void OnMouseUp(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        if (_contextGesture.Release(e.X, e.Y, e.Button == System.Windows.Forms.MouseButtons.Right &&
            System.Windows.Forms.Control.ModifierKeys == System.Windows.Forms.Keys.None))
            ContextRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnCaptureChanged(object? sender, EventArgs e) => _contextGesture.Cancel();
    private void OnEnter(object? sender, EventArgs e)
    {
        UpdateInputHint();
        Activated?.Invoke(this, EventArgs.Empty);
    }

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
        Native.KeyDown -= OnModifierChanged;
        Native.KeyUp -= OnModifierChanged;
        Native.Leave -= OnInputLeave;
        Native.MouseLeave -= OnInputLeave;
        Native.MouseMove -= OnMouseMove;
        Native.MouseUp -= OnMouseUp;
        Native.MouseCaptureChanged -= OnCaptureChanged;
        _contextGesture.Cancel();
        ContextRequested = null;
        Activated = null;
        _host.Child = null;
        Native.Dispose();
        _host.Dispose();
    }
}
