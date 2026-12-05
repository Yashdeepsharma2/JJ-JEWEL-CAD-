using System.Windows.Controls;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The rendering workspace view.
///
/// <para>No rendering logic in the code-behind: every control binds to <see cref="RenderingWorkspaceViewModel"/>, so the workspace can be
/// driven and checked without a window. That matters more here than elsewhere, because the thing this screen produces is a file, and a
/// file is only evidence if the path that wrote it can be exercised without a human clicking a button.</para>
///
/// <para>There is no timer and no image preview control. The first would poll a render that reports its own progress; the second would
/// require decoding the written image back through a WPF BitmapImage, and this build has no viewer that has been verified against what the
/// host actually wrote. The file's path is shown, and opening its folder is a command, so a user inspects the real file rather than a
/// thumbnail this project produced.</para>
/// </summary>
public partial class RenderingWorkspaceView : UserControl
{
    public RenderingWorkspaceView() => InitializeComponent();
}
