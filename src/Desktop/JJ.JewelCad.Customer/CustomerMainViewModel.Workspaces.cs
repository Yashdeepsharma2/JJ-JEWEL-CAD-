using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>Which workspace the centre column is showing.</summary>
public enum CustomerWorkspace
{
    Design = 0,
    Materials = 1,
    Measurements = 2,

    /// <summary>The animation workspace: sequences, playback and frame export.</summary>
    Animation = 3,

    /// <summary>The rendering workspace: studio scenes, lighting, the render queue and image export.</summary>
    Rendering = 4,

    /// <summary>The export and manufacturing workspace: format evidence, file export, mesh and process validation.</summary>
    Export = 5
}

/// <summary>
/// Navigation between the shell's workspaces.
///
/// <para><b>Why this exists.</b> The material editor and the measurement workspace were both complete and neither could be
/// reached: the shell had no way to show anything but its design column. A workspace nobody can open is indistinguishable from
/// one that was never written, so the switcher is part of delivering them, not chrome around them.</para>
///
/// <para><b>Why a single enum rather than three booleans.</b> Three independent flags admit four impossible states — two
/// workspaces visible at once, or none — and WPF would happily render whichever the bindings happened to agree on. One property
/// with three values cannot represent an invalid state.</para>
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private CustomerWorkspace _activeWorkspace = CustomerWorkspace.Design;

    /// <summary>Which workspace the centre column shows.</summary>
    public CustomerWorkspace ActiveWorkspace
    {
        get => _activeWorkspace;
        private set
        {
            if (!SetProperty(ref _activeWorkspace, value)) return;

            RaisePropertyChanged(nameof(IsDesignWorkspaceVisible));
            RaisePropertyChanged(nameof(IsMaterialWorkspaceVisible));
            RaisePropertyChanged(nameof(IsMeasurementWorkspaceVisible));
            RaisePropertyChanged(nameof(IsAnimationWorkspaceVisible));
            RaisePropertyChanged(nameof(IsRenderingWorkspaceVisible));
            RaisePropertyChanged(nameof(IsExportWorkspaceVisible));
            RaisePropertyChanged(nameof(ActiveWorkspaceName));

            ShowDesignWorkspaceCommand.RaiseCanExecuteChanged();
            ShowMaterialWorkspaceCommand.RaiseCanExecuteChanged();
            ShowMeasurementWorkspaceCommand.RaiseCanExecuteChanged();
            ShowAnimationWorkspaceCommand.RaiseCanExecuteChanged();
            ShowRenderingWorkspaceCommand.RaiseCanExecuteChanged();
            ShowExportWorkspaceCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>The workspace's name, for a status line or an automation announcement.</summary>
    public string ActiveWorkspaceName => ActiveWorkspace switch
    {
        CustomerWorkspace.Materials => "Materials",
        CustomerWorkspace.Measurements => "Measurements",
        CustomerWorkspace.Animation => "Animation",
        CustomerWorkspace.Rendering => "Rendering",
        CustomerWorkspace.Export => "Export",
        _ => "Design"
    };

    public bool IsDesignWorkspaceVisible => ActiveWorkspace == CustomerWorkspace.Design;
    public bool IsMaterialWorkspaceVisible => ActiveWorkspace == CustomerWorkspace.Materials;
    public bool IsMeasurementWorkspaceVisible => ActiveWorkspace == CustomerWorkspace.Measurements;
    public bool IsAnimationWorkspaceVisible => ActiveWorkspace == CustomerWorkspace.Animation;
    public bool IsRenderingWorkspaceVisible => ActiveWorkspace == CustomerWorkspace.Rendering;
    public bool IsExportWorkspaceVisible => ActiveWorkspace == CustomerWorkspace.Export;

    /// <summary>Returns to the design workspace. Disabled when already there, so the button reflects the state.</summary>
    public RelayCommand ShowDesignWorkspaceCommand { get; private set; } = null!;

    /// <summary>Shows the material editor.</summary>
    public RelayCommand ShowMaterialWorkspaceCommand { get; private set; } = null!;

    /// <summary>Shows the measurement workspace.</summary>
    public RelayCommand ShowMeasurementWorkspaceCommand { get; private set; } = null!;

    /// <summary>Shows the animation workspace.</summary>
    public RelayCommand ShowAnimationWorkspaceCommand { get; private set; } = null!;

    /// <summary>Shows the rendering workspace.</summary>
    public RelayCommand ShowRenderingWorkspaceCommand { get; private set; } = null!;

    /// <summary>Shows the export and manufacturing workspace.</summary>
    public RelayCommand ShowExportWorkspaceCommand { get; private set; } = null!;

    /// <summary>
    /// Creates the navigation commands.
    ///
    /// Called from the main constructor. Separate from the property initialisers because each command's CanExecute closes over
    /// this instance and the others must exist first.
    /// </summary>
    private void InitialiseWorkspaceNavigation()
    {
        ShowDesignWorkspaceCommand = new RelayCommand(() => ShowWorkspace(CustomerWorkspace.Design),
            () => ActiveWorkspace != CustomerWorkspace.Design);
        ShowMaterialWorkspaceCommand = new RelayCommand(() => ShowWorkspace(CustomerWorkspace.Materials),
            () => ActiveWorkspace != CustomerWorkspace.Materials);
        ShowMeasurementWorkspaceCommand = new RelayCommand(() => ShowWorkspace(CustomerWorkspace.Measurements),
            () => ActiveWorkspace != CustomerWorkspace.Measurements);
        ShowAnimationWorkspaceCommand = new RelayCommand(() => ShowWorkspace(CustomerWorkspace.Animation),
            () => ActiveWorkspace != CustomerWorkspace.Animation);
        ShowRenderingWorkspaceCommand = new RelayCommand(() => ShowWorkspace(CustomerWorkspace.Rendering),
            () => ActiveWorkspace != CustomerWorkspace.Rendering);
        ShowExportWorkspaceCommand = new RelayCommand(() => ShowWorkspace(CustomerWorkspace.Export),
            () => ActiveWorkspace != CustomerWorkspace.Export);
    }

    /// <summary>Switches the centre column. Safe to call with the workspace already active.</summary>
    public void ShowWorkspace(CustomerWorkspace workspace)
    {
        if (!Enum.IsDefined(typeof(CustomerWorkspace), workspace))
            throw new ArgumentOutOfRangeException(nameof(workspace));

        ActiveWorkspace = workspace;
    }
}
