namespace JJ.JewelCad.Customer;

/// <summary>
/// The shell's rendering workspace: creating it, wiring its transport and carrying its status.
///
/// <para><b>Why it is created lazily with a nullable transport.</b> The pattern is the measurement and animation workspaces': the view model is
/// complete without a connection. A user can build scenes, edit the studio, queue renders and set output dimensions with no Rhino attached.
/// What they cannot do is apply a scene or capture an image, and every control that needs the host says so rather than appearing to work and
/// then reporting that nothing happened.</para>
///
/// <para><b>Why a null transport is not a hidden failure.</b> The output panel's capture status reads "not checked in this session" until a
/// capability request comes back, so the failure is visible on the screen before a user presses anything. A rendering screen that looked
/// ready and then silently produced no file would be the worst possible outcome for a feature whose entire product is a file.</para>
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private RenderingWorkspaceViewModel? _renderingWorkspace;
    private Func<Contracts.RhinoRenderRequest, CancellationToken, Task<Contracts.RhinoRenderResult?>>? _renderTransport;
    private string _renderingStatus = "No render has been run in this session.";

    /// <summary>The rendering workspace, created on first use.</summary>
    public RenderingWorkspaceViewModel RenderingWorkspace => _renderingWorkspace ??= new RenderingWorkspaceViewModel(
        _renderTransport,
        ReportRenderingError,
        PromptForRenderDirectory);

    /// <summary>Whether a render can reach a host in this build.</summary>
    public bool IsRenderingAvailable => _renderTransport is not null;

    /// <summary>What the rendering workspace last did, in the user's terms.</summary>
    public string RenderingStatus
    {
        get => _renderingStatus;
        private set => SetProperty(ref _renderingStatus, value);
    }

    /// <summary>
    /// Supplies the transport that sends a rendering request to Rhino.
    ///
    /// Null leaves the workspace usable for building scenes and refuses every operation that needs the host, with the reason.
    /// </summary>
    public void UseRenderTransport(
        Func<Contracts.RhinoRenderRequest, CancellationToken, Task<Contracts.RhinoRenderResult?>>? transport)
    {
        _renderTransport = transport;

        // A workspace already built holds the old delegate, so it is discarded and rebuilt on next use. Keeping it would leave the screen
        // talking to a host that is no longer there.
        if (_renderingWorkspace is not null)
        {
            _renderingWorkspace = null;
            RaisePropertyChanged(nameof(RenderingWorkspace));
        }

        RaisePropertyChanged(nameof(IsRenderingAvailable));
    }

    private void ReportRenderingError(string title, string message) =>
        RenderingStatus = $"{title}: {message}";

    /// <summary>
    /// Asks the user where renders should be written.
    ///
    /// A folder picker is used rather than a text box so a typed path cannot point at a folder that does not exist; the workspace still
    /// validates that the result is usable before it queues anything.
    /// </summary>
    private string? PromptForRenderDirectory()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose a folder for rendered images",
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
