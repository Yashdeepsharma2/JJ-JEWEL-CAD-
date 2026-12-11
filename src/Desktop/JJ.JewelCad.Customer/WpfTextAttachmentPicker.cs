using System.Windows;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

public sealed class WpfTextAttachmentPicker : ITextAttachmentPicker
{
    public IReadOnlyList<string> PickTextFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Attach documents for local text review",
            Filter = "Supported documents (*.txt;*.md;*.csv;*.docx)|*.txt;*.md;*.csv;*.docx|Word document (*.docx)|*.docx|UTF-8 text (*.txt;*.md;*.csv)|*.txt;*.md;*.csv",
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
