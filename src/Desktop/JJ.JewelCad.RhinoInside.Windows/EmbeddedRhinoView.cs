using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using JJ.JewelCad.RhinoInside.Windows.Policy;
using Microsoft.Win32;
using Rhino;
using Rhino.Display;
using Rhino.Input.Custom;
using Rhino.Runtime.InProcess;

namespace JJ.JewelCad.RhinoInside.Windows;

/// <summary>
/// Experimental four-view native Rhino host. Views share RhinoDoc.ActiveDoc; this does not
/// certify plugin loading, .NET runtime compatibility, geometric accuracy or file integrity.
/// </summary>
internal sealed class EmbeddedRhinoView : UserControl, IEmbeddedRhinoSession
{
    private readonly RhinoCore _core;
    private readonly NativeWorkspaceBackend _backend;
    private readonly WorkspaceCoordinator _coordinator;
    private readonly Func<bool> _mayEdit;
    private readonly List<EmbeddedViewportTile> _tiles = new();
    private readonly Grid _viewGrid = new();
    private readonly ListBox _layers = new() { MinWidth = 170, DisplayMemberPath = "StateLabel" };
    private readonly TextBox _search = new() { MaxLength = 160, Margin = new Thickness(4), ToolTip = "Filter layer full paths locally" };
    private readonly ComboBox _modes = new() { MinWidth = 140, DisplayMemberPath = "EnglishName" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
    private readonly TextBlock _documentLabel = new() { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _activeLabel = new() { Margin = new Thickness(8) };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private WorkspaceSnapshot? _snapshot;
    private WorkspaceContext? _closeApproved;
    private EmbeddedViewportTile? _active;
    private readonly ViewportLayoutPolicy _layout = new();
    private readonly Action _onDisposed;
    private bool _disposed;
    private bool _refreshing;
    private DispatcherOperation? _pendingLayoutRefresh;
    private System.Windows.Forms.ContextMenuStrip? _contextMenu;

    public EmbeddedRhinoView(IntPtr owner, Func<bool> mayEdit, Action onDisposed)
    {
        Dispatcher.VerifyAccess();
        _mayEdit = mayEdit ?? throw new ArgumentNullException(nameof(mayEdit));
        _onDisposed = onDisposed;
        // Inspect the resolved installed managed assembly before creating a native core.
        // File version (not the stable assembly identity) carries the Rhino service release.
        var rhinoAssemblyPath = typeof(RhinoApp).Assembly.Location;
        if (string.IsNullOrWhiteSpace(rhinoAssemblyPath))
            throw new NotSupportedException("Cannot establish the installed Rhino file version.");
        var fileVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(rhinoAssemblyPath);
        if (fileVersion.FileMajorPart <= 0 || fileVersion.FileMinorPart < 0)
            throw new NotSupportedException("Installed Rhino file version is unavailable.");
        NativeRuntimePolicy.Validate(Environment.Version,
            new Version(fileVersion.FileMajorPart, fileVersion.FileMinorPart));
        _core = new RhinoCore(null, WindowStyle.Hidden, owner);
        try
        {
            _backend = new NativeWorkspaceBackend();
            _coordinator = new WorkspaceCoordinator(_backend, new NativeWorkspacePrompts(this), _mayEdit);
            if (RhinoApp.Version.Major != 8)
                throw new NotSupportedException("Experimental host targets Rhino 8 only.");
            Content = BuildLayout();
            CreateViews();
            RefreshNativeState();
            _timer.Tick += OnTick;
            _timer.Start();
        }
        catch
        {
            // Preserve the startup exception while attempting every acquired resource's cleanup.
            foreach (var tile in _tiles)
            {
                try { tile.Dispose(); }
                catch (Exception failure) { System.Diagnostics.Debug.WriteLine(failure.GetType().Name); }
            }
            try { _backend?.Dispose(); }
            catch (Exception failure) { System.Diagnostics.Debug.WriteLine(failure.GetType().Name); }
            try { _core.Dispose(); }
            catch (Exception failure) { System.Diagnostics.Debug.WriteLine(failure.GetType().Name); }
            throw;
        }
    }

    private UIElement BuildLayout()
    {
        var root = new DockPanel();
        var toolbar = new WrapPanel { Margin = new Thickness(4) };
        AddButton(toolbar, "Open .3dm", OpenDocument);
        AddButton(toolbar, "Save", () => SaveDocument(false));
        AddButton(toolbar, "Save as", () => SaveDocument(true));
        AddButton(toolbar, "Refresh", RefreshNativeState);
        AddButton(toolbar, "Four views", () => SetLayout(false));
        AddButton(toolbar, "Single active view", () => SetLayout(true));
        foreach (var role in _layout.Views)
        {
            var targetRole = role;
            AddButton(toolbar, role.ToString(), () =>
            {
                Activate(_tiles.Single(tile => tile.Kind == targetRole));
                QueueLayoutRefresh(true);
            });
        }
        AddButton(toolbar, "Zoom active", () => _active?.ZoomExtents());
        AddButton(toolbar, "Zoom all", () => { foreach (var tile in _tiles) tile.ZoomExtents(); });
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        DockPanel.SetDock(_documentLabel, Dock.Top);
        root.Children.Add(_documentLabel);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(_status);
        var sidebar = BuildSidebar();
        DockPanel.SetDock(sidebar, Dock.Right);
        root.Children.Add(sidebar);
        _viewGrid.RowDefinitions.Add(new RowDefinition());
        _viewGrid.RowDefinitions.Add(new RowDefinition());
        _viewGrid.ColumnDefinitions.Add(new ColumnDefinition());
        _viewGrid.ColumnDefinitions.Add(new ColumnDefinition());
        root.Children.Add(_viewGrid);
        return root;
    }

    private UIElement BuildSidebar()
    {
        var side = new DockPanel { Width = 220, Margin = new Thickness(4) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = "NATIVE LAYERS", Margin = new Thickness(6), FontWeight = FontWeights.Bold });
        top.Children.Add(_search);
        _search.TextChanged += (_, _) => Guard(FilterLayers);
        var actions = new WrapPanel();
        AddButton(actions, "Current", () => EditLayer(LayerChange.MakeCurrent));
        AddButton(actions, "Show", () => EditLayer(LayerChange.Show));
        AddButton(actions, "Hide", () => EditLayer(LayerChange.Hide));
        AddButton(actions, "Lock", () => EditLayer(LayerChange.Lock));
        AddButton(actions, "Unlock", () => EditLayer(LayerChange.Unlock));
        top.Children.Add(actions);
        DockPanel.SetDock(top, Dock.Top);
        side.Children.Add(top);
        var bottom = new StackPanel();
        bottom.Children.Add(new TextBlock { Text = "DISPLAY MODE", Margin = new Thickness(6), FontWeight = FontWeights.Bold });
        bottom.Children.Add(_activeLabel);
        bottom.Children.Add(_modes);
        AddButton(bottom, "Apply to active tile", ApplyMode);
        AddButton(bottom, "Local AI context preview", PreviewLocalAiContext);
        bottom.Children.Add(new TextBlock
        {
            Text = "Native document, no copied geometry. Layer edits require a verified plan and approval. Viewport navigation does not change geometry.\n\nExperimental: same-document plugin bridge and runtime compatibility remain unverified.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(6)
        });
        DockPanel.SetDock(bottom, Dock.Bottom);
        side.Children.Add(bottom);
        side.Children.Add(_layers);
        return side;
    }

    private void AddButton(Panel panel, string caption, Action action)
    {
        var button = new Button { Content = caption, Margin = new Thickness(3), Padding = new Thickness(7, 4, 7, 4) };
        button.Click += (_, _) => Guard(action);
        panel.Children.Add(button);
    }

    private void Guard(Action action)
    {
        Dispatcher.VerifyAccess();
        if (_disposed) return;
        try { action(); }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            _status.Text = "Native workspace operation failed/refused (" + exception.GetType().Name + "). Inspect document state; no success or rollback assumed.";
        }
    }

    private void CreateViews()
    {
        var order = _layout.Views;
        foreach (var kind in order)
        {
            var tile = new EmbeddedViewportTile(kind);
            tile.Activated += TileActivated;
            tile.LayoutToggleRequested += TileLayoutToggleRequested;
            tile.ContextRequested += TileContextRequested;
            tile.Native.MouseDown += (_, e) => Pick(tile, e);
            _tiles.Add(tile);
            Grid.SetRow(tile, (_tiles.Count - 1) / 2);
            Grid.SetColumn(tile, (_tiles.Count - 1) % 2);
            _viewGrid.Children.Add(tile);
        }
        Activate(_tiles[1]);
    }

    private void TileContextRequested(object? sender, EventArgs e)
    {
        if (sender is not EmbeddedViewportTile tile) return;
        Guard(() =>
        {
            Activate(tile);
            // WinForms native surfaces need a native menu, not a WPF airspace overlay.
            _contextMenu?.Dispose();
            var menu = new System.Windows.Forms.ContextMenuStrip();
            _contextMenu = menu;
            menu.Items.Add("Zoom extents — " + tile.Kind, null, (_, _) => Guard(tile.ZoomExtents));
            menu.Items.Add("Single / four views", null, (_, _) => Guard(ToggleLayout));
            menu.Items.Add("Refresh views", null, (_, _) => Guard(RefreshViews));
            menu.Closed += (_, _) =>
            {
                if (ReferenceEquals(_contextMenu, menu)) _contextMenu = null;
                menu.Dispose();
            };
            try { menu.Show(tile.Native, tile.Native.PointToClient(System.Windows.Forms.Control.MousePosition)); }
            catch { _contextMenu = null; menu.Dispose(); throw; }
        });
    }

    private void TileLayoutToggleRequested(object? sender, EventArgs e)
    {
        if (sender is EmbeddedViewportTile tile) Guard(() => { Activate(tile); ToggleLayout(); });
    }

    private void TileActivated(object? sender, EventArgs e)
    {
        if (sender is EmbeddedViewportTile tile) Guard(() => Activate(tile));
    }

    private void Activate(EmbeddedViewportTile tile, bool refreshModes = false)
    {
        var changed = !ReferenceEquals(_active, tile);
        _layout.Activate(tile.Kind);
        _active = tile;
        _activeLabel.Text = tile.Kind + " tile";
        foreach (var item in _tiles)
            item.SetResourceReference(Border.BorderBrushProperty, ReferenceEquals(item, tile) ? "AccentBrush" : "BorderBrush");
        if (changed || refreshModes)
        {
            var modes = DisplayModeDescription.GetDisplayModes();
            _modes.ItemsSource = modes;
            _modes.SelectedItem = modes.FirstOrDefault(mode => mode.Id == tile.Native.Viewport.DisplayMode.Id);
        }
        if (_layout.IsSingleView && changed) ArrangeViews();
    }

    private void ToggleLayout()
    {
        SetLayout(!_layout.IsSingleView);
    }

    private void SetLayout(bool single)
    {
        _layout.SetSingleView(single);
        ArrangeViews();
        QueueLayoutRefresh(true);
    }

    private void QueueLayoutRefresh(bool focusActive)
    {
        _pendingLayoutRefresh?.Abort();
        var target = _active;
        _pendingLayoutRefresh = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _pendingLayoutRefresh = null;
            if (_disposed || !IsVisible) return;
            Guard(() =>
            {
                foreach (var tile in _tiles.Where(item => item.Visibility == Visibility.Visible))
                    tile.Native.Refresh();
                // Only explicit view/layout actions request focus. Refresh/resize never steal text-entry focus.
                if (focusActive && target is not null && ReferenceEquals(_active, target) && target.IsVisible)
                    target.FocusNative();
            });
        }));
    }

    private void ArrangeViews()
    {
        foreach (var placement in _layout.Capture())
        {
            var tile = _tiles.Single(item => item.Kind == placement.View);
            tile.Visibility = placement.Visible ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetRow(tile, placement.Row);
            Grid.SetColumn(tile, placement.Column);
            Grid.SetRowSpan(tile, placement.RowSpan);
            Grid.SetColumnSpan(tile, placement.ColumnSpan);
        }
        QueueLayoutRefresh(false);
    }

    private void Pick(EmbeddedViewportTile tile, System.Windows.Forms.MouseEventArgs mouse)
    {
        var modifiers = System.Windows.Forms.Control.ModifierKeys;
        var intent = ViewportSelectionPolicy.FromInput(
            mouse.Button == System.Windows.Forms.MouseButtons.Left,
            (modifiers & System.Windows.Forms.Keys.Shift) != 0,
            (modifiers & System.Windows.Forms.Keys.Control) != 0,
            (modifiers & System.Windows.Forms.Keys.Alt) != 0);
        if (!intent.ShouldPick || _disposed) return;
        Guard(() =>
        {
            var before = _backend.Capture();
            var doc = RhinoDoc.ActiveDoc ?? throw new InvalidOperationException("No document to select from.");
            using var pick = new PickContext();
            pick.PickStyle = PickStyle.PointPick;
            // Adapted from McNeel's Rhino 8 SampleWinFormsApp; see third-party notices.
            pick.SubObjectSelectionEnabled = intent.SubObjects;
            pick.SetPickTransform(tile.Native.Viewport.GetPickTransform(mouse.Location));
            var found = doc.Objects.PickObjects(pick).ToArray();
            try
            {
                ViewportSelectionPolicy.ValidateHitCount(found.Length);
                if (!before.Context.Matches(_backend.Capture().Context))
                    throw new InvalidOperationException("Document changed during selection.");
                var selected = found.Where(reference => reference.Object() is { IsLocked: false, IsHidden: false, IsReference: false }).ToArray();
                if (!intent.Extend) doc.Objects.UnselectAll();
                if (intent.SubObjects)
                {
                    foreach (var reference in selected)
                    {
                        if (reference.GeometryComponentIndex.Index >= 0)
                            reference.Object().SelectSubObject(reference.GeometryComponentIndex, true, true);
                    }
                    _status.Text = "Native sub-object selection requested. Inspect viewport highlighting; geometry unchanged.";
                }
                else
                {
                    doc.Objects.Select(selected);
                    _status.Text = selected.Length + " native object reference(s) selected. Geometry unchanged.";
                }
                RefreshViews();
            }
            finally
            {
                foreach (var reference in found) reference.Dispose();
            }
        });
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_disposed || _refreshing || _coordinator.IsBusy) return;
        // Detect stale panels without mutating native state or auto-adopting a new document.
        Guard(() =>
        {
            if (RhinoDoc.ActiveDoc is null)
            {
                _snapshot = null;
                _layers.ItemsSource = null;
                _documentLabel.Text = "No active Rhino document.";
                return;
            }
            var current = _backend.Capture();
            _documentLabel.Text = DocumentLabel(current);
            if (_snapshot is not null && !_snapshot.Context.Matches(current.Context))
            {
                _snapshot = null;
                _layers.ItemsSource = null;
                _status.Text = "Native document/layers changed. Refresh before applying edits.";
            }
        });
    }

    private static string DocumentLabel(WorkspaceSnapshot snapshot) =>
        "Rhino document " + snapshot.Context.Document + " · " +
        (string.IsNullOrWhiteSpace(snapshot.FilePath) ? "Untitled" : System.IO.Path.GetFileName(snapshot.FilePath)) +
        (snapshot.Modified ? " · UNSAVED CHANGES" : " · native document reports saved") +
        " · " + snapshot.Layers.Count + " layers";

    private void RefreshNativeState()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            _snapshot = null;
            _layers.ItemsSource = null;
            if (RhinoDoc.ActiveDoc is null)
            {
                _documentLabel.Text = "Rhino loaded; no active document. Open a .3dm to continue.";
                return;
            }
            var current = _backend.Capture();
            _snapshot = current;
            _documentLabel.Text = DocumentLabel(current);
            FilterLayers();
            if (_active is not null) Activate(_active, refreshModes: true);
            RefreshViews();
        }
        finally { _refreshing = false; }
    }

    private void FilterLayers()
    {
        var selected = (_layers.SelectedItem as WorkspaceLayer)?.Id;
        var rows = _snapshot is null ? null : ViewportLayoutPolicy.FilterLayers(_snapshot.Layers, _search.Text);
        _layers.ItemsSource = rows;
        _layers.SelectedItem = rows?.FirstOrDefault(layer => layer.Id == selected);
    }

    private void EditLayer(LayerChange change)
    {
        if (_snapshot is null || _layers.SelectedItem is not WorkspaceLayer layer)
        {
            _status.Text = "Refresh and select a native layer first.";
            return;
        }
        Show(_coordinator.ChangeLayer(_snapshot, layer.Id, change));
    }

    public bool CanOpenDocument => !_disposed && !_coordinator.IsBusy;
    public bool CanSaveDocument => CanOpenDocument && RhinoDoc.ActiveDoc is not null;

    public void SaveDocument(bool saveAs)
    {
        Dispatcher.VerifyAccess();
        if (!CanSaveDocument) return;
        Show(_coordinator.Save(saveAs));
    }

    public void OpenDocument()
    {
        Dispatcher.VerifyAccess();
        if (!CanOpenDocument) return;
        var dialog = new OpenFileDialog
        {
            Title = "Open native Rhino document",
            Filter = "Rhino model (*.3dm)|*.3dm",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        if (RhinoDoc.ActiveDoc is null)
        {
            var succeeded = _backend.OpenInitial(dialog.FileName);
            Show(succeeded ? WorkspaceResult.Success("Initial native document open confirmed.") :
                WorkspaceResult.Failure("Initial open not confirmed. Inspect native document state."));
        }
        else Show(_coordinator.Open(dialog.FileName));
    }

    private void Show(WorkspaceResult result)
    {
        // Refresh does not erase the operation result, including uncertain failure outcomes.
        RefreshNativeState();
        _status.Text = result.Message;
        if (!result.Succeeded) _closeApproved = null;
    }

    private LocalAiContext CaptureLocalAiContext()
    {
        Dispatcher.VerifyAccess();
        var before = _backend.Capture();
        var document = RhinoDoc.ActiveDoc ?? throw new InvalidOperationException("No active document.");
        var rows = document.Objects.GetSelectedObjects(false, false)
            .Take(LocalAiContext.MaximumSelection + 1).Select(item =>
            {
                var layer = document.Layers[item.Attributes.LayerIndex];
                if (layer is null || layer.IsDeleted)
                    throw new InvalidOperationException("A selected object's layer changed; recapture context.");
                return new LocalAiObject(item.Id, layer.Id, item.Geometry.ObjectType.ToString(),
                    item.IsHidden, item.IsLocked, item.IsReference);
            }).ToArray();
        var result = new LocalAiContext(before.Context, document.ModelUnitSystem.ToString(),
            document.ModelAbsoluteTolerance, before.Layers.Count,
            _active?.Kind ?? throw new InvalidOperationException("No active native tile."), rows);
        if (!before.Context.Matches(_backend.Capture().Context))
            throw new InvalidOperationException("Native document changed during context capture.");
        return result;
    }

    private void PreviewLocalAiContext()
    {
        // Explicit local pull only. No MCP listener, provider call, clipboard write or script engine.
        var captured = CaptureLocalAiContext();
        var json = captured.ToPreviewJson();
        if (!captured.Matches(CaptureLocalAiContext()))
            throw new InvalidOperationException("Selection/document changed; capture a fresh context.");
        var content = new DockPanel { Margin = new Thickness(12) };
        var warning = new TextBlock
        {
            Text = "LOCAL SNAPSHOT — not live state or execution approval. No upload. Names, paths, user strings, geometry and credentials are excluded. Whole-object references only; sub-object target intent is not captured.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        DockPanel.SetDock(warning, Dock.Top);
        content.Children.Add(warning);
        content.Children.Add(new TextBox
        {
            Text = json, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        new Window
        {
            Title = "JJ local AI context — no upload", Owner = Window.GetWindow(this),
            Width = 740, Height = 600, Content = content,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        }.ShowDialog();
        _status.Text = "Local AI snapshot preview closed. No provider request or geometry operation was performed.";
    }

    private void ApplyMode()
    {
        if (_active is null || _modes.SelectedItem is not DisplayModeDescription selected) return;
        if (_snapshot is null || !_snapshot.Context.Matches(_backend.Capture().Context))
        {
            _status.Text = "Document changed. Refresh before applying the display mode.";
            return;
        }
        var mode = DisplayModeDescription.GetDisplayModes().FirstOrDefault(item => item.Id == selected.Id)
            ?? throw new InvalidOperationException("Display mode was removed.");
        _active.Native.Viewport.DisplayMode = mode;
        _active.Native.Refresh();
        _status.Text = "Display mode applied to " + _active.Kind + ". Geometry unchanged.";
    }

    private void RefreshViews()
    {
        foreach (var tile in _tiles) tile.Native.Refresh();
    }

    public bool RequestClose()
    {
        Dispatcher.VerifyAccess();
        if (_disposed || RhinoDoc.ActiveDoc is null) return true;
        try
        {
            var current = _backend.Capture();
            if (_closeApproved?.Matches(current.Context) == true) return true;
            var result = _coordinator.PrepareClose();
            _status.Text = result.Message;
            if (!result.Succeeded) return false;
            _closeApproved = _backend.Capture().Context;
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            _status.Text = "Cannot confirm safe close (" + exception.GetType().Name + "). Inspect/save the native document first.";
            return false;
        }
    }

    public void Dispose()
    {
        Dispatcher.VerifyAccess();
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTick;
        _pendingLayoutRefresh?.Abort();
        _pendingLayoutRefresh = null;
        // A backend/menu failure must not prevent releasing native controls/core.
        var failures = new List<Exception>();
        try { _contextMenu?.Dispose(); }
        catch (Exception exception) { failures.Add(exception); }
        _contextMenu = null;
        try { _backend.Dispose(); }
        catch (Exception exception) { failures.Add(exception); }
        foreach (var tile in _tiles)
        {
            try { tile.Dispose(); }
            catch (Exception exception) { failures.Add(exception); }
        }
        _tiles.Clear();
        try { _core.Dispose(); }
        catch (Exception exception) { failures.Add(exception); }
        try { _onDisposed(); }
        catch (Exception exception) { failures.Add(exception); }
        if (failures.Count > 0)
            System.Diagnostics.Debug.WriteLine("Native host teardown failures: " + string.Join(", ", failures.Select(error => error.GetType().Name)));
    }
}
