using System.Windows.Controls;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The export and manufacturing workspace view.
///
/// <para>No export logic in the code-behind: every control binds to <see cref="ExportWorkspaceViewModel"/>, so the path that writes a file can be
/// exercised without a window. That matters more here than in the render workspace, because what this screen produces is a file someone will
/// manufacture from.</para>
///
/// <para>There is no progress bar and no preview. The host answers synchronously per operation and the operations are short at jewellery scale; a
/// progress bar would be a decoration that reports nothing. There is no geometry preview for the same reason the render workspace has none: this build
/// has no verified way to show what a written file contains, and a thumbnail this project drew itself would be exactly the kind of fake evidence the
/// brief forbids. The file's path and size are shown instead, and reopening the real file is a command.</para>
/// </summary>
public partial class ExportWorkspaceView : UserControl
{
    public ExportWorkspaceView() => InitializeComponent();
}
