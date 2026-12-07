using System.Windows;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

public sealed class WpfTextAttachmentPicker : ITextAttachmentPicker
{
    public IReadOnlyList<string> PickTextFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Attach text notes to a design plan",
            Filter = "Supported text notes (*.txt;*.md;*.csv)|*.txt;*.md;*.csv|Text files (*.txt)|*.txt|Markdown (*.md)|*.md|CSV (*.csv)|*.csv",
            CheckFileExists = true,
            Multiselect = true,
            DereferenceLinks = true,
            RestoreDirectory = true
        };

        var owner = System.Windows.Application.Current?.MainWindow;
        var result = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return result == true ? dialog.FileNames.ToArray() : Array.Empty<string>();
    }
}
