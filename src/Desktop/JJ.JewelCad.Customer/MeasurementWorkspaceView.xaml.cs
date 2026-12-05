using System.Windows.Controls;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The measurement workspace view.
///
/// No logic in the code-behind: every control is a binding to <see cref="MeasurementWorkspaceViewModel"/>, so the workspace can be
/// tested without a window. This is the view the Phase 16 report recorded as missing; the view model it renders was already
/// complete.
/// </summary>
public partial class MeasurementWorkspaceView : UserControl
{
    public MeasurementWorkspaceView()
    {
        InitializeComponent();
    }
}
