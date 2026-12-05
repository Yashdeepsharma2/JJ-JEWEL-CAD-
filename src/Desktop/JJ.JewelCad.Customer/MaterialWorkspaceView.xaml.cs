using System.Windows.Controls;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The Material Editor view.
///
/// The code-behind holds no logic. Everything the view can do is a binding to <see cref="MaterialWorkspaceViewModel"/>, which is
/// the reason the approval gate can be tested without a window: there is no behaviour hiding in a click handler.
/// </summary>
public partial class MaterialWorkspaceView : UserControl
{
    public MaterialWorkspaceView()
    {
        InitializeComponent();
    }
}
