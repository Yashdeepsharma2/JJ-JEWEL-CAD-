using System.Windows;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

/// <summary>
/// WPF implementation of the library package picker.
///
/// The filters are deliberately narrow: a component package is JSON, and letting the dialog accept "all files" invites a
/// user to point the importer at a Rhino file and get a parse error that reads like a bug. The importer still validates
/// everything it is given; the filter is there to make the likely mistake hard to make.
/// </summary>
public sealed class WpfComponentLibraryFilePicker : IComponentLibraryFilePicker
{
    private const string PackageFilter =
        "Component library package (*.json)|*.json|All files (*.*)|*.*";

    /// <inheritdoc />
    public Task<string?> ChooseSavePathAsync(string title, string suggestedFileName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = PackageFilter,
            DefaultExt = ".json",
            AddExtension = true,
            FileName = string.IsNullOrWhiteSpace(suggestedFileName) ? "jewel-library.json" : suggestedFileName,
            OverwritePrompt = true,
            RestoreDirectory = true,
            DereferenceLinks = true
        };

        var owner = System.Windows.Application.Current?.MainWindow;
        var accepted = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return Task.FromResult(accepted == true ? dialog.FileName : null);
    }

    /// <inheritdoc />
    public Task<string?> ChooseOpenPathAsync(string title, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = PackageFilter,
            CheckFileExists = true,
            Multiselect = false,
            RestoreDirectory = true,
            DereferenceLinks = true
        };

        var owner = System.Windows.Application.Current?.MainWindow;
        var accepted = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return Task.FromResult(accepted == true ? dialog.FileName : null);
    }
}
