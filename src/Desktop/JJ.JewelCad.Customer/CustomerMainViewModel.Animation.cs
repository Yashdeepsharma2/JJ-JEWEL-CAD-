using JJ.JewelCad.Contracts;
using JJ.JewelCad.Customer.Animation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The shell's animation workspace: creating it, wiring its transport, and carrying its status.
///
/// <para><b>Why the workspace is created lazily and the transport is separate.</b> The measurement workspace set this pattern and it is
/// the right one: the view model is complete without a connection, and a null transport disables the operations that need one rather
/// than leaving buttons that appear to work. An animation workspace with no host can still build a sequence and show its tracks; it
/// cannot pose a frame or capture one, and it says so.</para>
///
/// <para><b>No local fallback renders frames.</b> A fallback that drew a picture of what the animation would look like would be a
/// fabricated frame, and a user comparing it to the real design would be comparing the design to an illustration. Export is unavailable
/// without a host, and states the reason.</para>
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private AnimationWorkspaceViewModel? _animationWorkspace;
    private Func<RhinoAnimationRequest, CancellationToken, Task<RhinoAnimationResult?>>? _animationTransport;
    private IRhinoAnimationGateway? _animationGateway;
    private string _animationStatus = "No animation has been built in this session.";

    /// <summary>The animation workspace, created on first use.</summary>
    public AnimationWorkspaceViewModel AnimationWorkspace => _animationWorkspace ??= new AnimationWorkspaceViewModel(
        _animationTransport,
        _animationGateway,
        ReportAnimationError,
        PromptForAnimationDirectory);

    /// <summary>Whether an animation can reach a host in this build.</summary>
    public bool IsAnimationAvailable => _animationTransport is not null;

    /// <summary>What the animation workspace last did, in the user's terms.</summary>
    public string AnimationStatus
    {
        get => _animationStatus;
        private set => SetProperty(ref _animationStatus, value);
    }

    /// <summary>
    /// Supplies the transport that sends an animation request to Rhino.
    ///
    /// Null disables posing and exporting, and every operation that needs the host says so rather than failing silently when pressed.
    /// </summary>
    public void UseAnimationTransport(
        Func<RhinoAnimationRequest, CancellationToken, Task<RhinoAnimationResult?>>? transport,
        IRhinoAnimationGateway? gateway = null)
    {
        _animationTransport = transport;
        _animationGateway = gateway;

        if (_animationWorkspace is not null)
        {
            // The workspace already exists, so it is rebuilt against the new transport. Rebuilding rather than mutating keeps the
            // commands' captured delegates consistent with the transport they call.
            _animationWorkspace = null;
            RaisePropertyChanged(nameof(AnimationWorkspace));
        }

        RaisePropertyChanged(nameof(IsAnimationAvailable));
        AnimationStatus = transport is null
            ? "No connection to Rhino, so frames cannot be shown or exported."
            : "Connected to Rhino. Frames can be shown and exported.";
    }

    /// <summary>
    /// Prompts for the directory frames are written to.
    ///
    /// Returns null when no picker is available, which disables the export command rather than exporting to a guessed path — writing a
    /// hundred PNGs into a directory the user did not choose is worse than asking.
    /// </summary>
    private string? PromptForAnimationDirectory()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose where the PNG frames are written",
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    private void ReportAnimationError(string subject, string message) =>
        AnimationStatus = $"{subject}: {message}";
}
