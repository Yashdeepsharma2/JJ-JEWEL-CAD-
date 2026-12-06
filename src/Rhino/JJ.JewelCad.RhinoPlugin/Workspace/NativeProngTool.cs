using System.Globalization;
using System.Security.Cryptography;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Commands;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class NativeProngTool
{
    internal static Result Run(RhinoDoc document, bool bezel = false)
    {
        try
        {
            // Existing setting engine emits mm geometry; do not silently place that in an inch document.
            if (document.ModelUnitSystem != UnitSystem.Millimeters)
            { RhinoApp.WriteLine("Selected-stone setting creation currently requires a millimetre document. No units were changed."); return Result.Failure; }
            var plugin = JJJewelCadPlugin.Instance;
            var revision = plugin?.WorkspaceRevision(document);
            if (plugin is null || revision is null) { RhinoApp.WriteLine("JJ services unavailable."); return Result.Failure; }
            var selected = document.Objects.GetSelectedObjects(false, false).Take(2).ToArray();
            if (selected.Length != 1) { RhinoApp.WriteLine("Select exactly one managed JJ gemstone first."); return Result.Failure; }
            if (!plugin.TryReadNativeStone(document, selected[0], out var stone, out var error) || stone is null)
            { RhinoApp.WriteLine(error ?? "Selected gemstone is unsupported."); return Result.Failure; }
            if (!ManagedGemstonePose.TryRead(selected[0].Attributes, out var pose) || pose.XMm != 0 || pose.YMm != 0 || pose.ZMm != 0 || pose.RotationZDegrees != 0)
            { RhinoApp.WriteLine("Setting creation currently requires origin-based stone placement. Assembly-aware placement is not yet implemented."); return Result.Failure; }
            var designId = selected[0].Attributes.GetUserString("JJ.JewelCad.DesignId");
            if (!Guid.TryParse(designId, out _)) { RhinoApp.WriteLine("Stone design identity is missing; no setting created."); return Result.Failure; }
            using NativeSettingParameterDialog editor = bezel ? new BezelParameterDialog(stone) : new ProngParameterDialog(stone);
            if (!editor.ShowModal(RhinoEtoApp.MainWindow) || editor.Parameters is null) return Result.Cancel;
            var parameters = editor.Parameters;
            using var review = new ProngReviewDialog(parameters, revision);
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
            { RhinoApp.WriteLine("Document changed during review; reopen and approve again."); return Result.Failure; }
            // Verify stone recipe/geometry again, not merely whatever happens to be selected now.
            if (!plugin.TryReadNativeStone(document, selected[0], out var currentStone, out error) || currentStone?.Id != stone.Id)
            { RhinoApp.WriteLine(error ?? "Stone context changed; no setting created."); return Result.Failure; }
            var request = new RhinoSettingRequest(RhinoSettingOperationKind.CreateSetting,
                document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), designId, Guid.NewGuid().ToString("D"),
                Guid.NewGuid().ToString("N"), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), parameters);
            var envelope = new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                RhinoIpcOperations.SettingOperationExecute, revision, DateTimeOffset.UtcNow.AddMinutes(1), new RhinoToolRequest(setting: request));
            var result = plugin.ExecuteNativeSetting(document, envelope, CancellationToken.None);
            RhinoApp.WriteLine(result.Succeeded ? $"JJ setting created: {result.SettingId}; parts: {result.Parts.Count}; document revision {plugin.WorkspaceRevision(document)}." :
                $"JJ setting failed: {result.FailureCode}; {string.Join("; ", result.Errors)}. Inspect document before retrying.");
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        { RhinoApp.WriteLine("Setting command context or parameters are invalid. Inspect document before retrying."); return Result.Failure; }
    }
}

internal abstract class NativeSettingParameterDialog : Dialog<bool>
{
    internal RhinoSettingParameters? Parameters { get; set; }
}

internal sealed class ProngParameterDialog : NativeSettingParameterDialog
{
    private readonly DropDown _count = new();
    private readonly CheckBox _sidePairs = new() { Text = "Six side pairs: three on +X and three on -X (local stone axes)", Checked = false };
    private readonly NumericStepper _diameter = Field(0.15, 4, 0.8);
    private readonly NumericStepper _base = Field(0.2, 6, 1.1);
    private readonly NumericStepper _height = Field(0.2, 12, 2.4);
    private readonly NumericStepper _seat = Field(0.05, 4, 0.6);
    private readonly NumericStepper _bearing = Field(0.05, 3, 0.3);
    private readonly NumericStepper _overlap = Field(0, 0.5, 0.05);
    private readonly NumericStepper _grip = Field(0, 2, 0.25);
    private readonly NumericStepper _tip = Field(0.05, 3, 0.45);
    private readonly CheckBox _gallery = new() { Text = "Gallery rail", Checked = true };
    private readonly CheckBox _basket = new() { Text = "Basket", Checked = false };
    internal ProngParameterDialog(GemstoneDefinition stone)
    {
        Title = "JJ — Prong setting for selected gemstone"; Resizable = true; MinimumSize = new Size(460, 500);
        foreach (var count in new[] { "3", "4", "6", "8" }) _count.Items.Add(count);
        _count.SelectedIndex = 2;
        var error = new Label { Text = "Defaults are proposals; review every dimension. No geometry preview." };
        var apply = new Button { Text = "Validate & Review" };
        apply.Click += (_, _) =>
        {
            try
            {
                if (_count.SelectedIndex < 0) { error.Text = "Choose a prong count."; return; }
                Parameters = NativeProngCommandCompiler.Compile(stone, new[] { 3, 4, 6, 8 }[_count.SelectedIndex], _diameter.Value,
                    _base.Value, _height.Value, _seat.Value, _bearing.Value, _overlap.Value, _grip.Value, _tip.Value,
                    _gallery.Checked == true, _basket.Checked == true, _sidePairs.Checked == true ? ProngLayout.SixSidePairs : ProngLayout.Uniform);
                Close(true);
            }
            catch (ArgumentException exception) { error.Text = exception.Message; }
        };
        var cancel = new Button { Text = "Cancel" }; cancel.Click += (_, _) => Close(false); AbortButton = cancel; DefaultButton = apply;
        var reset = new Button { Text = "Reset inputs" };
        reset.Click += (_, _) => { _count.SelectedIndex = 2; _diameter.Value = 0.8; _base.Value = 1.1; _height.Value = 2.4;
            _seat.Value = 0.6; _bearing.Value = 0.3; _overlap.Value = 0.05; _grip.Value = 0.25; _tip.Value = 0.45; _gallery.Checked = true; _basket.Checked = false; _sidePairs.Checked = false; };
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 6) };
        layout.AddRow(new Label { Text = $"Stone: {stone.Name}\n{stone.Dimensions.LengthMillimeters} × {stone.Dimensions.WidthMillimeters} mm; component {stone.Id}" });
        layout.AddRow(new Label { Text = "Prong count" }, _count);
        foreach (var field in new (string Name, NumericStepper Input)[] { ("Diameter (mm)", _diameter), ("Base diameter (mm)", _base),
            ("Height above girdle (mm)", _height), ("Seat depth (mm)", _seat), ("Bearing width (mm)", _bearing),
            ("Girdle overlap (mm)", _overlap), ("Grip (mm)", _grip), ("Tip length (mm)", _tip) })
            layout.AddRow(new Label { Text = field.Name }, field.Input);
        layout.AddRow(_sidePairs); layout.AddRow(_gallery, _basket); layout.AddRow(error); layout.AddRow(reset, cancel, apply);
        Content = new Scrollable { Content = layout };
    }
    private static NumericStepper Field(double min, double max, double value) => new() { MinValue = min, MaxValue = max, Value = value, DecimalPlaces = 3, Increment = 0.05 };
}
internal sealed class ProngReviewDialog : Dialog<bool>
{
    internal ProngReviewDialog(RhinoSettingParameters p, string revision)
    {
        Title = "JJ — Approve selected-stone setting";
        if (p.Bezel is not null)
        {
            var b = p.Bezel;
            var accept = new Button { Text = "Approve & Create Bezel" }; accept.Click += (_, _) => Close(true);
            var reject = new Button { Text = "Reject / Cancel" }; reject.Click += (_, _) => Close(false); AbortButton = reject;
            var bezelLayout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
            bezelLayout.AddRow(new Label { Text = $"Revision {revision}\nStone component: {p.Stone.GemstoneId}\nFull bezel, 360°, not rolled, no milgrain\nWall {b.WallThicknessMillimeters} mm; height {b.HeightMillimeters} mm; rim {b.RimThicknessMillimeters} mm\nSeat {p.SeatDepthMillimeters} mm; bearing {p.BearingWidthMillimeters} mm; overlap {p.GirdleOverlapMillimeters} mm\nNominal clearance {p.ClearanceMillimeters} mm; tolerance {p.ToleranceMillimeters} mm; base {p.BaseThicknessMillimeters} mm\nNew metal parts at verified origin-based stone. Does not modify the stone or connect a shank.\nNot certified manufacturing fit." });
            bezelLayout.AddRow(reject, accept); Content = bezelLayout; return;
        }
        var c = p.Prong!;
        var approve = new Button { Text = "Approve & Create Setting" }; approve.Click += (_, _) => Close(true);
        var cancel = new Button { Text = "Reject / Cancel" }; cancel.Click += (_, _) => Close(false); AbortButton = cancel;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = $"Revision: {revision}\nSelected stone component: {p.Stone.GemstoneId}\n{c.ProngCount} round, rounded-tip straight-base prongs, layout {c.Layout}\nDiameter/base: {c.ProngDiameterMillimeters}/{c.ProngBaseDiameterMillimeters} mm\nHeight: {c.ProngHeightMillimeters} mm; angle {c.ProngAngleDegrees}°; tip {c.ProngTipLengthMillimeters} mm\nSeat/bearing/overlap: {p.SeatDepthMillimeters}/{p.BearingWidthMillimeters}/{p.GirdleOverlapMillimeters} mm\nGrip {c.GirdleGripMillimeters} mm; rail {c.AddGalleryRail}; basket {c.AddBasket}\nCommon wall/height/base: {p.WallThicknessMillimeters}/{p.HeightMillimeters}/{p.BaseThicknessMillimeters} mm\nNominal clearance/tolerance: {p.ClearanceMillimeters}/{p.ToleranceMillimeters} mm\nCreates new metal components; does not modify the stone or connect a shank.\nNot a certified stone fit/manufacturing result. SixSidePairs uses 0/45/135/180/225/315 degrees on the actual outline; not equal arc spacing." });
        layout.AddRow(cancel, approve); Content = layout;
    }
}
