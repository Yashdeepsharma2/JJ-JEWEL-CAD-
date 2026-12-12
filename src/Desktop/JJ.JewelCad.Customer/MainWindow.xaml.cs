using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using JJ.JewelCad.Customer.Controls;

namespace JJ.JewelCad.Customer;

public partial class MainWindow : Window
{
    private readonly CustomerMainViewModel _viewModel;
    private readonly IWindowPlacementStore _placementStore;
    private bool _allowClose;
    private bool _closeSaveInProgress;
    private bool _loaded;
#if EXPERIMENTAL_RHINO_INSIDE
    private JJ.JewelCad.RhinoInside.Windows.IEmbeddedRhinoSession? _embeddedRhino;
#endif
    private bool _placementRestored;

    public MainWindow(CustomerMainViewModel viewModel, IWindowPlacementStore placementStore)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _placementStore = placementStore;
        DataContext = viewModel;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.ConversationMessages.CollectionChanged += (_, _) =>
            _ = Dispatcher.BeginInvoke(() => ConversationScrollViewer.ScrollToEnd(), DispatcherPriority.Background);
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += (_, _) => { _viewModel.ClearPrivateReferenceSession(); _viewModel.DisposePackageSession(); };
        UpdatePanelColumns();
    }

    private async void ReferenceImages_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!_viewModel.IsPlanningInputEnabled || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        // Route drops through the same command gate/cancellation lifecycle as picker ingestion.
        await _viewModel.ImportDroppedImagesAsync(paths).ConfigureAwait(true);
    }

    private async void ExportSessionHistory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export private displayed session history (no attachments or keys)",
            Filter = "JSON history (*.json)|*.json", DefaultExt = ".json", AddExtension = true,
            FileName = "jewel-session-history.json", OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var snapshot = _viewModel.ExportSessionHistoryJson();
        try { await System.IO.File.WriteAllTextAsync(dialog.FileName, snapshot, new System.Text.UTF8Encoding(false)).ConfigureAwait(true); }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "History export failed. No upload was attempted. Choose a writable local location and retry.", "Export unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public async Task RestoreWindowPlacementAsync(CancellationToken cancellationToken)
    {
        if (_placementRestored) return;
        _placementRestored = true;
        try
        {
            ApplyPlacement(await _placementStore.LoadAsync(cancellationToken).ConfigureAwait(true));
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Window placement restore failed: {exception.GetType().Name}");
            ApplyPlacement(WindowPlacementState.Default);
        }

        ApplyTheme();
        UpdatePanelColumns();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;
        await RestoreWindowPlacementAsync(CancellationToken.None);
        await _viewModel.InitializeAsync(CancellationToken.None);
        if (!Environment.GetCommandLineArgs().Contains("--startup-smoke", StringComparer.Ordinal))
        {
#if EXPERIMENTAL_RHINO_INSIDE
            OpenExperimentalEmbeddedRhino();
#endif
        }
        UpdatePanelColumns();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CustomerMainViewModel.Theme)) ApplyTheme();
        if (e.PropertyName is nameof(CustomerMainViewModel.ShowToolsPanel)
            or nameof(CustomerMainViewModel.ShowAiPanel)
            or nameof(CustomerMainViewModel.ToolsPanelWidth)
            or nameof(CustomerMainViewModel.AiPanelWidth))
            UpdatePanelColumns();
    }

#if EXPERIMENTAL_RHINO_INSIDE
    private void OpenExperimentalEmbeddedRhino()
    {
        // Explicit experimental launch consent: normal released builds do not start an unvalidated native runtime.
        if (MessageBox.Show(this,
            "Start experimental in-process Rhino? Requires licensed Rhino 8. Four-view input, document persistence, native teardown and CAD bridge integration require validation. No automatic document replacement or geometry generation is performed.",
            "Experimental Rhino host", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            var viewport = JJ.JewelCad.RhinoInside.Windows.EmbeddedRhinoBootstrap.Create(
                new System.Windows.Interop.WindowInteropHelper(this).Handle, () => _viewModel.HasCurrentVerifiedMachinePlan);
            _embeddedRhino = viewport as JJ.JewelCad.RhinoInside.Windows.IEmbeddedRhinoSession;
            var studios = CenterDesignBorder.Child;
            CenterDesignBorder.Child = null;
            var tabs = new System.Windows.Controls.TabControl();
            tabs.Items.Add(new System.Windows.Controls.TabItem { Header = "Rhino · experimental", Content = viewport });
            tabs.Items.Add(new System.Windows.Controls.TabItem { Header = "Design studios", Content = studios });
            CenterDesignBorder.Child = tabs;
            NativeHostNotice.Text = "Experimental same-process Rhino is active. Native file commands use guarded host operations; geometry accuracy, four-view interaction and teardown still require native qualification.";
            CommandManager.InvalidateRequerySuggested();
            Closed += (_, _) => { _embeddedRhino?.Dispose(); _embeddedRhino = null; };
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, "Embedded Rhino could not start (" + exception.GetType().Name + "). No simulated viewport substituted. Check the installed Rhino version/license and experimental build dependencies.",
                "Rhino host unavailable", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
#endif

    private void Plan_Click(object sender, RoutedEventArgs e) => ((App)System.Windows.Application.Current).ShowMachinePlan();

    private void ApplyTheme()
    {
        if (System.Windows.Application.Current is App app) app.ApplyTheme(_viewModel.Theme);
    }

    private void ApplyPlacement(WindowPlacementState placement)
    {
        var state = placement is { IsValid: true } ? placement : WindowPlacementState.Default;
        Width = Math.Clamp(state.Width, MinWidth, 8_000);
        Height = Math.Clamp(state.Height, MinHeight, 6_000);
        _viewModel.ToolsPanelWidth = state.ToolsPanelWidth;
        _viewModel.AiPanelWidth = state.AiPanelWidth;
        _viewModel.ShowToolsPanel = state.ShowToolsPanel;
        _viewModel.ShowAiPanel = state.ShowAiPanel;

        if (state.Left.HasValue && state.Top.HasValue && IsVisibleOnVirtualScreen(state.Left.Value, state.Top.Value, Width, Height))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = state.Left.Value;
            Top = state.Top.Value;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        WindowState = state.IsMaximized ? WindowState.Maximized : WindowState.Normal;
        UpdatePanelColumns();
    }

    private static bool IsVisibleOnVirtualScreen(double left, double top, double width, double height)
    {
        var virtualWidth = SystemParameters.VirtualScreenWidth;
        var virtualHeight = SystemParameters.VirtualScreenHeight;
        if (virtualWidth <= 0 || virtualHeight <= 0) return true;

        var screenLeft = SystemParameters.VirtualScreenLeft;
        var screenTop = SystemParameters.VirtualScreenTop;
        var screenRight = screenLeft + virtualWidth;
        var screenBottom = screenTop + virtualHeight;
        const double visibleCaptionPixels = 96;
        return left < screenRight - visibleCaptionPixels && left + width > screenLeft + visibleCaptionPixels &&
            top < screenBottom - visibleCaptionPixels && top + Math.Min(height, 120) > screenTop + 24;
    }

    private void UpdatePanelColumns()
    {
        var showTools = _viewModel.ShowToolsPanel;
        ToolsPanelColumn.Width = showTools ? new GridLength(_viewModel.ToolsPanelWidth, GridUnitType.Pixel) : new GridLength(0);
        ToolsSplitterColumn.Width = showTools ? new GridLength(5, GridUnitType.Pixel) : new GridLength(0);
        ToolLibraryPanel.Visibility = showTools ? Visibility.Visible : Visibility.Collapsed;
        ToolsGridSplitter.Visibility = showTools ? Visibility.Visible : Visibility.Collapsed;

        var showAi = _viewModel.ShowAiPanel;
        AiPanelColumn.Width = showAi ? new GridLength(_viewModel.AiPanelWidth, GridUnitType.Pixel) : new GridLength(0);
        AiSplitterColumn.Width = showAi ? new GridLength(5, GridUnitType.Pixel) : new GridLength(0);
        AiWorkspacePanel.Visibility = showAi ? Visibility.Visible : Visibility.Collapsed;
        AiGridSplitter.Visibility = showAi ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToolsGridSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (ToolsPanelColumn.ActualWidth > 0) _viewModel.ToolsPanelWidth = ToolsPanelColumn.ActualWidth;
    }

    private void AiGridSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (AiPanelColumn.ActualWidth > 0) _viewModel.AiPanelWidth = AiPanelColumn.ActualWidth;
    }

    private void FindTools_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = true;
        e.Handled = true;
    }

    private void FindTools_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!_viewModel.ShowToolsPanel) _viewModel.ShowToolsPanel = true;
        _ = Dispatcher.BeginInvoke(() => ToolLibraryPanel.FocusSearchBox(), DispatcherPriority.Input);
        e.Handled = true;
    }

    private async void StoreProviderCredential_Click(object sender, RoutedEventArgs e)
    {
        var secret = ProviderApiKeyBox.Password;
        ProviderApiKeyBox.Clear();
        await _viewModel.StoreProviderCredentialAsync(secret, CancellationToken.None);
    }

    private async void ClearProviderCredential_Click(object sender, RoutedEventArgs e) =>
        await _viewModel.ClearProviderCredentialAsync(CancellationToken.None);

    private async void ResetLayout_Click(object sender, RoutedEventArgs e)
    {
        // UI preferences only: no document, tool proposal, provider or entitlement mutation.
        _viewModel.ToolsPanelWidth = WindowPlacementState.Default.ToolsPanelWidth;
        _viewModel.AiPanelWidth = WindowPlacementState.Default.AiPanelWidth;
        _viewModel.ShowToolsPanel = true;
        _viewModel.ShowAiPanel = true;
        UpdatePanelColumns();
        try { await _placementStore.SaveAsync(CapturePlacement(), CancellationToken.None); }
        catch (Exception exception)
        {
            Debug.WriteLine($"Layout reset could not be persisted: {exception.GetType().Name}");
            MessageBox.Show(this, "The panels were reset for this session, but the layout could not be saved. Check access to your local settings folder.",
                "Workspace layout", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void NativeFile_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = false;
#if EXPERIMENTAL_RHINO_INSIDE
        if (!_allowClose && !_closeSaveInProgress && _embeddedRhino is not null)
            e.CanExecute = e.Command == ApplicationCommands.Open
                ? _embeddedRhino.CanOpenDocument : _embeddedRhino.CanSaveDocument;
#endif
        e.Handled = true;
    }

    private void NativeFile_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        e.Handled = true;
#if EXPERIMENTAL_RHINO_INSIDE
        if (_allowClose || _closeSaveInProgress || _embeddedRhino is null) return;
        try
        {
            if (e.Command == ApplicationCommands.Open && _embeddedRhino.CanOpenDocument)
                _embeddedRhino.OpenDocument();
            else if ((e.Command == ApplicationCommands.Save || e.Command == ApplicationCommands.SaveAs) && _embeddedRhino.CanSaveDocument)
                _embeddedRhino.SaveDocument(e.Command == ApplicationCommands.SaveAs);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Native file operation failed: {exception.GetType().Name}");
            MessageBox.Show(this, "The native file operation did not return a confirmed outcome. Inspect the active Rhino document and destination before retrying. No save or rollback is assumed.",
                "Rhino file operation", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { CommandManager.InvalidateRequerySuggested(); }
#endif
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void About_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(this,
            $"JJ-JEWEL-CAD Customer Workspace\nEnvironment: {_viewModel.EnvironmentName}\n\nSame-process Rhino embedding is experimental and requires a qualified native build. This application does not launch a separate Rhino process automatically. Opening a panel or creating a plan is not geometry execution; approved typed operations remain required.",
            "About JJ-JEWEL-CAD", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
#if EXPERIMENTAL_RHINO_INSIDE
        if (_closeSaveInProgress && !_allowClose) { e.Cancel = true; return; }
        if (_embeddedRhino is not null && !_embeddedRhino.RequestClose())
        {
            e.Cancel = true;
            _allowClose = false;
            _closeSaveInProgress = false;
            return;
        }
#endif
        if (_allowClose) return;
        e.Cancel = true;
        if (_closeSaveInProgress) return;
        _closeSaveInProgress = true;

        _viewModel.CancelPendingOperations();
        try
        {
            await _viewModel.SavePreferencesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Application preferences could not be saved during close: {exception.GetType().Name}");
        }

        try
        {
            await _placementStore.SaveAsync(CapturePlacement(), CancellationToken.None);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Window placement could not be saved during close: {exception.GetType().Name}");
        }

        _allowClose = true;
        Close();
    }

    private WindowPlacementState CapturePlacement()
    {
        var normalBounds = new Rect(
            double.IsFinite(Left) ? Left : 0,
            double.IsFinite(Top) ? Top : 0,
            double.IsFinite(ActualWidth) && ActualWidth > 0 ? ActualWidth : WindowPlacementState.Default.Width,
            double.IsFinite(ActualHeight) && ActualHeight > 0 ? ActualHeight : WindowPlacementState.Default.Height);
        var bounds = WindowState == WindowState.Normal ? normalBounds : RestoreBounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height))
            bounds = normalBounds;

        var width = Math.Clamp(bounds.Width, WindowPlacementState.MinimumWidth, 8_000);
        var height = Math.Clamp(bounds.Height, WindowPlacementState.MinimumHeight, 6_000);
        var left = double.IsFinite(bounds.Left) ? Math.Clamp(bounds.Left, -100_000, 100_000) : (double?)null;
        var top = double.IsFinite(bounds.Top) ? Math.Clamp(bounds.Top, -100_000, 100_000) : (double?)null;
        var toolsWidth = Math.Clamp(_viewModel.ToolsPanelWidth, 210, 480);
        var aiWidth = Math.Clamp(_viewModel.AiPanelWidth, 300, 560);

        return new WindowPlacementState(
            width,
            height,
            left,
            top,
            WindowState == WindowState.Maximized,
            toolsWidth,
            aiWidth,
            _viewModel.ShowToolsPanel,
            _viewModel.ShowAiPanel);
    }
}
