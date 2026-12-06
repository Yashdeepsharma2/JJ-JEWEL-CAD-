using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal static class NativeBraceletTool
{
    internal static Result Run(RhinoDoc document)
    {
        var plugin = JJJewelCadPlugin.Instance; var revision = plugin?.WorkspaceRevision(document);
        if (plugin is null || revision is null || document.ModelUnitSystem != UnitSystem.Millimeters) return Result.Failure;
        try
        {
            using var editor = new Dialog<bool> { Title = "JJ — link bracelet (mm)" };
            var fields = new List<NumericStepper>();
            var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
            var error = new Label { Text = "Example values require explicit review. Finished length minus fit allowance = wrist circumference; not a fit certification." };
            layout.AddRow(error);
            foreach (var input in new[] { ("Finished length", 60d, 600d, 180d), ("Fit allowance", 0d, 40d, 12d),
                ("Overall width", 0.5, 60d, 5d), ("Link length", 0.5, 40d, 5d), ("Link width", 0.3, 30d, 3d),
                ("Link thickness", 0.2, 15d, 1.2), ("Link pitch", 0.5, 60d, 4.2) })
            {
                var field = new NumericStepper { MinValue = input.Item2, MaxValue = input.Item3, Value = input.Item4, DecimalPlaces = 3, Increment = 0.1 };
                fields.Add(field); layout.AddRow(new Label { Text = input.Item1 + " (mm)" }, field);
            }
            RhinoWristwearParameters? parameters = null;
            var next = new Button { Text = "Validate & review" }; var cancel = new Button { Text = "Cancel" };
            next.Click += (_, _) => {
                try { parameters = NativeBraceletCommandCompiler.Compile(new NativeBraceletDimensions(fields[0].Value, fields[1].Value,
                    fields[2].Value, fields[3].Value, fields[4].Value, fields[5].Value, fields[6].Value)); editor.Close(true); }
                catch (ArgumentException ex) { error.Text = ex.Message; }
            };
            var examples = fields.Select(f => f.Value).ToArray();
            var reset = new Button { Text = "Reset examples" }; reset.Click += (_, _) => { for (var i = 0; i < fields.Count; i++) fields[i].Value = examples[i]; };
            cancel.Click += (_, _) => editor.Close(false); editor.AbortButton = cancel; layout.AddRow(reset, cancel, next); editor.Content = layout;
            if (!editor.ShowModal(RhinoEtoApp.MainWindow) || parameters is null) return Result.Cancel;
            using var review = new Dialog<bool> { Title = "JJ — approve link bracelet" };
            var approve = new Button { Text = "Approve & create bracelet" }; var reject = new Button { Text = "Cancel" };
            approve.Click += (_, _) => review.Close(true); reject.Click += (_, _) => review.Close(false); review.AbortButton = reject;
            var details = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
            details.AddRow(new Label { Text = $"Revision {revision}. Create-only, no clasp/hinge/stones, one row.\nCommon inner diameter is derived from (finished length - allowance)/pi. Actual placement uses the existing bracelet generator.\nFinal geometry preview follows; no mechanical/manufacturing certification." });
            details.AddRow(new TextArea { Text = JsonSerializer.Serialize(parameters, new JsonSerializerOptions { WriteIndented = true }), ReadOnly = true, Height = 260 });
            details.AddRow(reject, approve); review.Content = details;
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision) return Result.Failure;
            var request = new RhinoWristwearRequest(RhinoWristwearOperationKind.CreateWristwear,
                document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), parameters);
            var envelope = new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                RhinoIpcOperations.WristwearOperationExecute, revision, DateTimeOffset.UtcNow.AddMinutes(1), RhinoToolRequest.ForWristwear(request));
            var result = plugin.ExecuteNativeWristwear(document, envelope, CancellationToken.None);
            RhinoApp.WriteLine(result.Succeeded ? $"Bracelet service created {result.Parts.Count} editable parts; inspect real placements before use." :
                "Bracelet failed: " + result.FailureCode + ". Inspect host before retrying. " + string.Join("; ", result.Errors));
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        { RhinoApp.WriteLine("Bracelet refused: " + ex.Message); return Result.Failure; }
    }
}
