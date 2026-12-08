using System.Windows;
using JJ.JewelCad.RhinoInside.Windows.Policy;
using Microsoft.Win32;

namespace JJ.JewelCad.RhinoInside.Windows;

internal sealed class NativeWorkspacePrompts : IWorkspacePrompts
{
    private readonly FrameworkElement _owner;

    public NativeWorkspacePrompts(FrameworkElement owner) => _owner = owner;
    private Window Owner => Window.GetWindow(_owner);

    public UnsavedDecision DecideUnsaved(string operation, WorkspaceSnapshot snapshot)
    {
        var decision = MessageBox.Show(Owner,
            "The active Rhino document has unsaved changes. Save before you " + operation + "?\n\nYes: save. No: explicitly discard. Cancel: keep working.\nThe document's Modified flag will not be cleared to suppress Rhino prompts.",
            "Unsaved Rhino document", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        return decision switch
        {
            MessageBoxResult.Yes => UnsavedDecision.Save,
            MessageBoxResult.No => UnsavedDecision.Discard,
            _ => UnsavedDecision.Cancel
        };
    }

    public string? ChooseSavePath(string? existingPath)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save native Rhino document",
            Filter = "Rhino model (*.3dm)|*.3dm",
            DefaultExt = ".3dm",
            AddExtension = true,
            OverwritePrompt = false,
            CheckPathExists = true,
            FileName = string.IsNullOrWhiteSpace(existingPath) ? "Untitled.3dm" : System.IO.Path.GetFileName(existingPath)
        };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public bool ConfirmOverwrite(string path) => MessageBox.Show(Owner,
        "Replace this existing .3dm file?\n" + path + "\n\nKeep a separate backup of important work.",
        "Confirm native file replacement", MessageBoxButton.YesNo, MessageBoxImage.Warning,
        MessageBoxResult.No) == MessageBoxResult.Yes;

    public bool ConfirmLayerChange(WorkspaceLayer layer, LayerChange change) => MessageBox.Show(Owner,
        change + " on layer:\n" + layer.Path + "\n\nThis changes native document layer state. It does not replace geometry. Rhino Undo will be recorded.",
        "Approve layer edit", MessageBoxButton.YesNo, MessageBoxImage.Question,
        MessageBoxResult.No) == MessageBoxResult.Yes;
}
