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

internal static class NativeWristwearTool
{
    internal static Result Run(RhinoDoc document, bool kada)
    {
        var plugin = JJJewelCadPlugin.Instance;
        var revision = plugin?.WorkspaceRevision(document);
        if (plugin is null || revision is null || document.ModelUnitSystem != UnitSystem.Millimeters) return Result.Failure;
        try
        {
            var design = Guid.NewGuid().ToString("D"); var component = Guid.NewGuid().ToString("D");
            using var editor = new WristwearParameterDialog(kada);
            if (!editor.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            // Validate all numeric/domain constraints before presenting final approval. The provisional token is never executed.
            RhinoWristwearRequest Compile(string approval) => NativeWristwearCommandCompiler.Compile(kada,
                editor.Diameter, editor.WidthMm, editor.Thickness, editor.OvalRatio,
                document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), design, component, approval);
            _ = Compile(new string('0', 64));
            using var review = new Dialog<bool> { Title = "JJ — explicit wristwear approval" };
            var approve = new Button { Text = "Approve & create editable solids" };
            var cancel = new Button { Text = "Cancel" };
            approve.Click += (_, _) => review.Close(true); cancel.Click += (_, _) => review.Close(false); review.AbortButton = cancel;
            var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
            layout.AddRow(new Label { Text = $"{(kada ? "Solid kada" : "Closed bangle")} — rectangular cross-section, no hollow cavity/hinge/clasp/stones.\n" +
                FormattableString.Invariant($"Diameter {editor.Diameter:0.###} mm; width {editor.WidthMm:0.###} mm; thickness {editor.Thickness:0.###} mm; oval ratio {editor.OvalRatio:0.###}.\n") +
                "Origin in current millimetre document. Parameters only: no temporary geometry preview.\n" +
                $"Component {component}\nRevision {revision}\nNot manufacturing certification." });
            layout.AddRow(cancel, approve); review.Content = layout;
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
            { RhinoApp.WriteLine("Document changed during review. Reopen and approve fresh values."); return Result.Failure; }
            var request = Compile(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            var envelope = new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                RhinoIpcOperations.WristwearOperationExecute, revision, DateTimeOffset.UtcNow.AddMinutes(1), RhinoToolRequest.ForWristwear(request));
            var result = plugin.ExecuteNativeWristwear(document, envelope, CancellationToken.None);
            RhinoApp.WriteLine(result.Succeeded ? $"Wristwear service created {result.Parts.Count} editable Rhino parts. Inspect actual geometry before use." :
                $"Wristwear failed: {result.FailureCode}. Inspect document before retrying; partial failure is possible. " + string.Join("; ", result.Errors));
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        { RhinoApp.WriteLine("Invalid wristwear context/parameters; no success claimed. Inspect document before retrying."); return Result.Failure; }
    }
}

internal sealed class WristwearParameterDialog : Dialog<bool>
{
    private readonly NumericStepper _diameter = Field(30, 100);
    private readonly NumericStepper _width = Field(0.5, 40);
    private readonly NumericStepper _thickness = Field(0.5, 12);
    private readonly NumericStepper _ratio = Field(0.5, 1);
    internal double Diameter => _diameter.Value;
    internal double WidthMm => _width.Value;
    internal double Thickness => _thickness.Value;
    internal double OvalRatio => _ratio.Value;
    internal WristwearParameterDialog(bool kada)
    {
        Title = kada ? "JJ — Solid Kada" : "JJ — Closed Bangle";
        var message = new Label { Text = "Review all example values explicitly. Dimensions in mm. Rectangular solid section." };
        void Reset() { _diameter.Value = 65; _width.Value = kada ? 10 : 4; _thickness.Value = 2; _ratio.Value = 1; }
        Reset();
        var apply = new Button { Text = "Validate & review" }; var cancel = new Button { Text = "Cancel" }; var reset = new Button { Text = "Reset examples" };
        apply.Click += (_, _) => {
            try { _ = NativeWristwearCommandCompiler.Compile(kada, Diameter, WidthMm, Thickness, OvalRatio,
                "preview", "e6f7528c-702d-4dbe-b9dc-40f98e45c221", "e6f7528c-702d-4dbe-b9dc-40f98e45c222", new string('0', 64)); Close(true); }
            catch (ArgumentException ex) { message.Text = ex.Message; }
        };
        cancel.Click += (_, _) => Close(false); reset.Click += (_, _) => Reset(); AbortButton = cancel;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(message); layout.AddRow(new Label { Text = "Inner diameter" }, _diameter);
        layout.AddRow(new Label { Text = "Width" }, _width); layout.AddRow(new Label { Text = "Radial thickness" }, _thickness);
        layout.AddRow(new Label { Text = "Oval ratio" }, _ratio); layout.AddRow(reset, cancel, apply); Content = layout;
    }
    private static NumericStepper Field(double min, double max) => new() { MinValue = min, MaxValue = max, DecimalPlaces = 3, Increment = 0.1 };
}
