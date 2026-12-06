using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Contracts.Cad;
using Rhino;
using Rhino.Commands;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class NativeGemstoneEditTool
{
    internal static Result Run(RhinoDoc document, bool placement)
    {
        try
        {
            var plugin = JJJewelCadPlugin.Instance;
            var revision = plugin?.WorkspaceRevision(document);
            if (plugin is null || revision is null) return Result.Failure;
            var selected = document.Objects.GetSelectedObjects(false, false).Take(2).ToArray();
            if (selected.Length != 1) { RhinoApp.WriteLine("Select exactly one managed gemstone."); return Result.Failure; }
            var item = selected[0];
            if (!plugin.TryReadNativeGemstoneParameters(document, item, out var original, out var error) || original is null)
            { RhinoApp.WriteLine(error ?? "Stored gemstone context unavailable."); return Result.Failure; }
            var component = item.Attributes.GetUserString("JJ.JewelCad.ComponentId");
            var design = item.Attributes.GetUserString("JJ.JewelCad.DesignId");
            if (!Guid.TryParse(component, out _) || !Guid.TryParse(design, out _) || ManagedGemstonePose.HasSettingDependencies(document, component!))
            { RhinoApp.WriteLine("Identity invalid or linked settings exist. Individual stone edit refused; use an assembly-aware workflow."); return Result.Failure; }
            if (placement)
            {
                if (document.ModelUnitSystem != UnitSystem.Millimeters || !ManagedGemstonePose.TryRead(item.Attributes, out var priorPose))
                { RhinoApp.WriteLine("Native pose editing currently requires a millimetre document and valid placement metadata."); return Result.Failure; }
                using var form = new GemstonePoseDialog(priorPose);
                if (!form.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow) || form.Pose is null) return Result.Cancel;
                using var review = new PoseReviewDialog(form.Pose, component!, revision);
                if (!review.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow)) return Result.Cancel;
                if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
                { RhinoApp.WriteLine("Stale document; reopen the edit."); return Result.Failure; }
                using var build = RhinoGemstoneGeometryEngine.Create(original, document.ModelAbsoluteTolerance, out var validation);
                if (build is null || !validation.IsValid || !ManagedGemstonePose.Apply(build.Brep, document, form.Pose)) return Result.Failure;
                if (!NativeHostPreviewApproval.Review(document, new[] { build.Brep }, "Gemstone placement", JsonSerializer.Serialize(form.Pose))) return Result.Cancel;
                if (plugin.WorkspaceRevision(document) != revision) return Result.Failure;
                using var priorGeometry = item.Geometry.Duplicate();
                using var priorAttributes = item.Attributes.Duplicate();
                using var attributes = item.Attributes.Duplicate();
                attributes.SetUserString(ManagedGemstonePose.Key, JsonSerializer.Serialize(form.Pose, ManagedGemstonePose.Options));
                var undo = document.BeginUndoRecord("JJ gemstone placement");
                if (undo == 0) { RhinoApp.WriteLine("Undo unavailable; nothing changed."); return Result.Failure; }
                var objectId = item.Id;
                var replaced = false;
                try
                {
                    replaced = document.Objects.Replace(objectId, build.Brep);
                    if (!replaced) { RhinoApp.WriteLine("Rhino rejected placement; original preserved."); return Result.Failure; }
                    if (!document.Objects.ModifyAttributes(objectId, attributes, true))
                    {
                        var restored = document.Objects.Replace(objectId, priorGeometry, false);
                        var restoredAttributes = document.Objects.ModifyAttributes(objectId, priorAttributes, true);
                        RhinoApp.WriteLine(restored && restoredAttributes ? "Placement metadata failed; original restored." : "PARTIAL FAILURE: placement rollback failed. Inspect geometry before any retry.");
                        return Result.Failure;
                    }
                    RhinoApp.WriteLine("Gemstone placement applied; object identity retained. No linked setting was modified.");
                    return Result.Success;
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
                {
                    var restored = !replaced || document.Objects.Replace(objectId, priorGeometry, false);
                    var restoredAttributes = !replaced || document.Objects.ModifyAttributes(objectId, priorAttributes, true);
                    RhinoApp.WriteLine(restored && restoredAttributes ? "Placement failed; original restored." : "PARTIAL FAILURE: placement rollback failed. Inspect Rhino before retrying.");
                    return Result.Failure;
                }
                finally { document.EndUndoRecord(undo); if (replaced) document.Views.Redraw(); }
            }
            using var editor = new GemstoneParameterDialog(original);
            if (!editor.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow) || editor.Parameters is null) return Result.Cancel;
            using var approval = new GemstoneReviewDialog(editor.Parameters, revision, editing: true);
            if (!approval.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
            { RhinoApp.WriteLine("Stale document; reopen the edit."); return Result.Failure; }
            var request = new RhinoGemstoneRequest(RhinoGemstoneOperationKind.RegenerateGemstone,
                document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), design, component,
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), editor.Parameters);
            var envelope = new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                RhinoIpcOperations.GemstoneOperationExecute, revision, DateTimeOffset.UtcNow.AddMinutes(1), RhinoToolRequest.ForGemstone(request));
            var result = plugin.ExecuteNativeGemstone(document, envelope, CancellationToken.None);
            RhinoApp.WriteLine(result.Succeeded ? "Gemstone dimensions regenerated through existing service; component identity and native placement retained." :
                $"Gemstone edit failed: {result.ErrorCode}; {result.Message}. Geometry changed: {result.GeometryChanged}.");
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or JsonException)
        { RhinoApp.WriteLine("Gemstone edit did not complete. Inspect Rhino state before retrying."); return Result.Failure; }
    }
}
internal sealed class GemstonePoseDialog : Dialog<bool>
{
    internal RhinoGemstonePose? Pose { get; private set; }
    internal GemstonePoseDialog(RhinoGemstonePose prior)
    {
        Title = "JJ — Absolute gemstone placement";
        var x = Field(100, prior.XMm); var y = Field(100, prior.YMm); var z = Field(100, prior.ZMm); var angle = Field(180, prior.RotationZDegrees);
        var apply = new Button { Text = "Review placement" };
        apply.Click += (_, _) => { Pose = new RhinoGemstonePose(x.Value, y.Value, z.Value, angle.Value); if (Pose.Validate() is null) Close(true); };
        var cancel = new Button { Text = "Cancel" }; cancel.Click += (_, _) => Close(false); AbortButton = cancel; DefaultButton = apply;
        var reset = new Button { Text = "Reset to current" }; reset.Click += (_, _) => { x.Value = prior.XMm; y.Value = prior.YMm; z.Value = prior.ZMm; angle.Value = prior.RotationZDegrees; };
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = "Absolute XYZ from engine origin in mm; rotation around world Z only. Linked settings are not moved." });
        layout.AddRow(new Label { Text = "X (mm)" }, x); layout.AddRow(new Label { Text = "Y (mm)" }, y); layout.AddRow(new Label { Text = "Z (mm)" }, z);
        layout.AddRow(new Label { Text = "Z rotation (degrees)" }, angle); layout.AddRow(reset, cancel, apply); Content = layout;
    }
    private static NumericStepper Field(double max, double value) => new() { MinValue = -max, MaxValue = max, Value = value, DecimalPlaces = 3, Increment = 0.1 };
}
internal sealed class PoseReviewDialog : Dialog<bool>
{
    internal PoseReviewDialog(RhinoGemstonePose pose, string component, string revision)
    {
        Title = "JJ — Approve gemstone placement";
        var yes = new Button { Text = "Approve geometry change" }; yes.Click += (_, _) => Close(true);
        var no = new Button { Text = "Reject / Cancel" }; no.Click += (_, _) => Close(false); AbortButton = no;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = $"Component {component}\nRevision {revision}\nAbsolute XYZ {pose.XMm}, {pose.YMm}, {pose.ZMm} mm; Z rotation {pose.RotationZDegrees}°.\nChanges actual geometry. Not an assembly-wide edit." });
        layout.AddRow(no, yes); Content = layout;
    }
}
