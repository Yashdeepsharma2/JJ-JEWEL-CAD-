using Eto.Forms;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Shared host boundary for native AND IPC callers. Never trusts an AI/provider approval as viewport consent.</summary>
internal static class NativeHostPreviewApproval
{
    internal static bool Review(RhinoDoc document, IEnumerable<GeometryBase> geometry, string operation, string recipe,
        CancellationToken cancellationToken = default, DateTimeOffset? deadline = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (deadline.HasValue && deadline.Value <= DateTimeOffset.UtcNow) return false;
        var plugin = JJJewelCadPlugin.Instance;
        var revision = plugin?.WorkspaceRevision(document);
        if (revision is null || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber) return false;
        using var preview = new NativeGeometryPreview(document, geometry);
        using var dialog = new Dialog<bool> { Title = "JJ — final geometry approval: " + operation };
        var layout = NativePatternConnectorTools.Layout();
        layout.AddRow(new Label { Text = "Actual prepared output is shown as blue Rhino wires. Existing geometry is not hidden or replaced.\nApprove commits this prepared output; Cancel leaves document unchanged. No collision/fit/manufacturing certification.\nThis approval is local only, including when the request came from AI or IPC." });
        layout.AddRow(new TextArea { Text = recipe.Length <= 64000 ? recipe : "Recipe exceeds review budget; operation refused.", ReadOnly = true, Height = 200, Wrap = true });
        var accept = new Button { Text = "Approve previewed output", Enabled = recipe.Length <= 64000 };
        var cancel = new Button { Text = "Cancel" };
        accept.Click += (_, _) => dialog.Close(true); cancel.Click += (_, _) => dialog.Close(false);
        dialog.AbortButton = cancel; layout.AddRow(cancel, accept); dialog.Content = layout;
        preview.Show();
        var approved = dialog.ShowModal(RhinoEtoApp.MainWindow);
        preview.Hide();
        cancellationToken.ThrowIfCancellationRequested();
        return approved && (!deadline.HasValue || deadline.Value > DateTimeOffset.UtcNow) && plugin!.WorkspaceRevision(document) == revision &&
            RhinoDoc.ActiveDoc?.RuntimeSerialNumber == document.RuntimeSerialNumber;
    }
}
