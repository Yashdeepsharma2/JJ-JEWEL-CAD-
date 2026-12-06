using System.Globalization;
using System.Security.Cryptography;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using Rhino;
using Rhino.Commands;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class NativeGemstoneTool
{
    internal static Result Run(RhinoDoc document)
    {
        try
        {
            var plugin = JJJewelCadPlugin.Instance;
            var revision = plugin?.WorkspaceRevision(document);
            if (plugin is null || revision is null) { RhinoApp.WriteLine("JJ services unavailable."); return Result.Failure; }
            using var form = new GemstoneParameterDialog();
            if (!form.ShowModal(RhinoEtoApp.MainWindow) || form.Parameters is null) return Result.Cancel;
            var parameters = form.Parameters;
            using var review = new GemstoneReviewDialog(parameters, revision);
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
            { RhinoApp.WriteLine("Rhino document changed. Reopen the command and review again."); return Result.Failure; }
            var request = new RhinoGemstoneRequest(RhinoGemstoneOperationKind.CreateGemstone,
                document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), Guid.NewGuid().ToString("D"),
                Guid.NewGuid().ToString("D"), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), parameters);
            var envelope = new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                RhinoIpcOperations.GemstoneOperationExecute, revision, DateTimeOffset.UtcNow.AddMinutes(1), RhinoToolRequest.ForGemstone(request));
            var result = plugin.ExecuteNativeGemstone(document, envelope, CancellationToken.None);
            RhinoApp.WriteLine(result.Succeeded ? $"JJ gemstone created. Component {request.ComponentId}; revision {result.DocumentRevision}." :
                $"JJ gemstone failed: {result.ErrorCode}: {result.Message}; geometry changed: {result.GeometryChanged}. Inspect before retrying.");
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            RhinoApp.WriteLine("Gemstone inputs or context are invalid. Inspect Rhino before retrying.");
            return Result.Failure;
        }
    }
}

internal sealed class GemstoneParameterDialog : Dialog<bool>
{
    private readonly DropDown _shape = new();
    private readonly DropDown _cut = new();
    private readonly NumericStepper _length = new() { MinValue = 0.5, MaxValue = 30, DecimalPlaces = 3, Increment = 0.1, Value = 6 };
    private readonly NumericStepper _width = new() { MinValue = 0.5, MaxValue = 30, DecimalPlaces = 3, Increment = 0.1, Value = 6 };
    private readonly NumericStepper _depth = new() { MinValue = 1, MaxValue = 150, DecimalPlaces = 3, Increment = 0.1 };
    private readonly Label _error = new() { Text = "Default proportions require your review. No manufacturing/certification claim." };
    internal RhinoGemstoneDefinitionParameters? Parameters { get; private set; }
    internal GemstoneParameterDialog(RhinoGemstoneDefinitionParameters? original = null)
    {
        Title = "JJ — Create Gemstone"; Resizable = true; MinimumSize = new Size(440, 360);
        foreach (var shape in NativeGemstoneCommandCompiler.Shapes) _shape.Items.Add(shape.ToString());
        foreach (var cut in NativeGemstoneCommandCompiler.Cuts) _cut.Items.Add(cut.ToString());
        _shape.SelectedIndex = 0; _cut.SelectedIndex = 0;
        void ResetDepth()
        {
            if (_cut.SelectedIndex >= 0) _depth.Value = NativeGemstoneCommandCompiler.DefaultDepthPercentage(NativeGemstoneCommandCompiler.Cuts[_cut.SelectedIndex]);
        }
        ResetDepth(); _cut.SelectedIndexChanged += (_, _) => ResetDepth();
        var reset = new Button { Text = "Reset inputs" };
        reset.Click += (_, _) => { _shape.SelectedIndex = 0; _cut.SelectedIndex = 0; _length.Value = 6; _width.Value = 6; ResetDepth(); };
        if (original is not null)
        {
            _ = NativeGemstoneCommandCompiler.EditDimensions(original, original.LengthMillimeters, original.WidthMillimeters,
                original.CutParameters.CrownHeightPercentage + original.CutParameters.PavilionDepthPercentage + original.CutParameters.GirdleThicknessPercentage);
            void ResetOriginal()
            {
                _shape.SelectedIndex = NativeGemstoneCommandCompiler.Shapes.ToList().IndexOf(original.Shape);
                _cut.SelectedIndex = NativeGemstoneCommandCompiler.Cuts.ToList().IndexOf(original.Cut);
                _length.Value = original.LengthMillimeters; _width.Value = original.WidthMillimeters;
                _depth.Value = original.CutParameters.CrownHeightPercentage + original.CutParameters.PavilionDepthPercentage + original.CutParameters.GirdleThicknessPercentage;
            }
            ResetOriginal(); _shape.Enabled = false; _cut.Enabled = false;
            reset.Click += (_, _) => ResetOriginal();
            Title = "JJ — Edit Gemstone Dimensions";
        }
        var apply = new Button { Text = "Validate & Review" };
        apply.Click += (_, _) =>
        {
            try
            {
                if (_shape.SelectedIndex < 0 || _cut.SelectedIndex < 0) { _error.Text = "Select a shape and cut."; return; }
                Parameters = original is null ? NativeGemstoneCommandCompiler.Compile(NativeGemstoneCommandCompiler.Shapes[_shape.SelectedIndex],
                    NativeGemstoneCommandCompiler.Cuts[_cut.SelectedIndex], _length.Value, _width.Value, _depth.Value) :
                    NativeGemstoneCommandCompiler.EditDimensions(original, _length.Value, _width.Value, _depth.Value);
                Close(true);
            }
            catch (ArgumentException exception) { _error.Text = exception.Message; }
        };
        var cancel = new Button { Text = "Cancel" }; cancel.Click += (_, _) => Close(false);
        DefaultButton = apply; AbortButton = cancel;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = "Shape (custom outline editor not yet supported)" }, _shape);
        layout.AddRow(new Label { Text = "Cut family" }, _cut);
        layout.AddRow(new Label { Text = "Length (mm)" }, _length); layout.AddRow(new Label { Text = "Width (mm)" }, _width);
        layout.AddRow(new Label { Text = "Total depth (% of mean L/W)" }, _depth);
        layout.AddRow(new Label { Text = "Height is derived from cut proportions, not ignored.\nTable/crown/girdle/angles/facets use cut-family defaults.\nCreation starts at origin. Dimension edits preserve native placement; linked settings require assembly-aware edits." });
        layout.AddRow(_error); layout.AddRow(reset, cancel, apply); Content = layout;
    }
}
internal sealed class GemstoneReviewDialog : Dialog<bool>
{
    internal GemstoneReviewDialog(RhinoGemstoneDefinitionParameters p, string revision, bool editing = false)
    {
        Title = "JJ — Approve gemstone geometry";
        var approve = new Button { Text = "Approve & Create" }; approve.Click += (_, _) => Close(true);
        var reject = new Button { Text = "Reject / Cancel" }; reject.Click += (_, _) => Close(false); AbortButton = reject;
        var c = p.CutParameters; var f = c.Facets;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = $"Revision: {revision}\nShape: {p.Shape}; cut: {p.Cut}\nDimensions: {p.LengthMillimeters} × {p.WidthMillimeters} × {p.HeightMillimeters} mm\nTable {c.TablePercentage}%; crown {c.CrownHeightPercentage}% / {c.CrownAngleDegrees}°\nPavilion {c.PavilionDepthPercentage}% / {c.PavilionAngleDegrees}°\nGirdle {c.GirdleThicknessPercentage}%; culet {c.CuletPercentage}%\nFacet counts (main/star/bezel/upper/lower/culet): {f.MainFacetCount}/{f.StarFacetCount}/{f.BezelFacetCount}/{f.UpperGirdleFacetCount}/{f.LowerGirdleFacetCount}/{f.CuletFacetCount}\nRecorded category: {p.Category}; no grade or certification asserted.\n{(editing ? "Dimension edit preserves native placement." : "New CAD geometry starts at engine origin.")}\nNot a measured physical gemstone or certified manufacturing fit." });
        layout.AddRow(reject, approve); Content = layout;
    }
}
