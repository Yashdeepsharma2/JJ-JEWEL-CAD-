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

internal static class NativeOrnamentTool
{
    internal static Result ChooseVariant(RhinoDoc document)
    {
        using var dialog = new Dialog<bool> { Title = "JJ — jewellery variant" };
        var kinds = Enum.GetValues<NativeOrnamentKind>(); var picker = new DropDown(); foreach (var kind in kinds) picker.Items.Add(kind.ToString()); picker.SelectedIndex = -1;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = "Bounded styles use the original generators. Choose style, review dimensions, then approve actual geometry. No implicit stones, backs, clasp or mechanism certification." });
        layout.AddRow(picker); var apply = new Button { Text = "Review dimensions" }; var cancel = new Button { Text = "Cancel" };
        apply.Click += (_, _) => { if (picker.SelectedIndex >= 0) dialog.Close(true); }; cancel.Click += (_, _) => dialog.Close(false); dialog.AbortButton = cancel;
        layout.AddRow(cancel, apply); dialog.Content = layout;
        return dialog.ShowModal(RhinoEtoApp.MainWindow) ? Run(document, kinds[picker.SelectedIndex]) : Result.Cancel;
    }
    internal static Result Run(RhinoDoc document, NativeOrnamentKind kind)
    {
        var plugin = JJJewelCadPlugin.Instance; var revision = plugin?.WorkspaceRevision(document);
        if (plugin is null || revision is null || document.ModelUnitSystem != UnitSystem.Millimeters) return Result.Failure;
        try
        {
            using var editor = new OrnamentParameterDialog(kind);
            if (!editor.ShowModal(RhinoEtoApp.MainWindow) || editor.Parameters is null) return Result.Cancel;
            var parameters = editor.Parameters;
            var component = Guid.NewGuid().ToString("D");
            var domain = RhinoOrnamentGeometryEngine.ToComponent(parameters, component);
            var errors = domain.Configuration.Validate().Where(i => i.Severity == JJ.JewelCad.Domain.GeometryValidationSeverity.Error).ToArray();
            if (errors.Length != 0) { RhinoApp.WriteLine(string.Join("; ", errors.Select(e => e.Message))); return Result.Failure; }
            using var review = new Dialog<bool> { Title = "JJ — approve native " + kind };
            var approve = new Button { Text = "Approve & create ornament" }; var cancel = new Button { Text = "Cancel" };
            approve.Click += (_, _) => review.Close(true); cancel.Click += (_, _) => review.Close(false); review.AbortButton = cancel;
            var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
            layout.AddRow(new Label { Text = $"Revision {revision}\nCreate-only at origin in mm; no existing geometry replaced.\nSingle earring, not a pair/back fitting. Pendant without stones. Chain without clasp.\nAll supplied/derived parameters below. A final prepared-geometry preview follows this parameter review. Not certified fit/strength/manufacturing." });
            layout.AddRow(new TextArea { Text = JsonSerializer.Serialize(parameters, new JsonSerializerOptions { WriteIndented = true }), ReadOnly = true, Height = 300, Wrap = true });
            layout.AddRow(cancel, approve); review.Content = layout;
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
            { RhinoApp.WriteLine("Document changed during review. No ornament executed."); return Result.Failure; }
            var request = new RhinoOrnamentRequest(RhinoOrnamentOperationKind.CreateOrnament,
                document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), Guid.NewGuid().ToString("D"), component,
                Guid.NewGuid().ToString("D"), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), parameters);
            var envelope = new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                RhinoIpcOperations.OrnamentOperationExecute, revision, DateTimeOffset.UtcNow.AddMinutes(1), RhinoToolRequest.ForOrnament(request));
            var result = plugin.ExecuteNativeOrnament(document, envelope, CancellationToken.None);
            RhinoApp.WriteLine(result.Succeeded ? $"Ornament service created {result.Parts.Count} editable parts. Inspect actual geometry and warnings before use." :
                "Ornament failed: " + result.FailureCode + "; " + string.Join("; ", result.Errors) + ". Inspect host before retrying.");
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        { RhinoApp.WriteLine("Ornament refused: " + ex.Message + ". Inspect Rhino before retrying."); return Result.Failure; }
    }
}
internal sealed class OrnamentParameterDialog : Dialog<bool>
{
    private readonly Dictionary<string, NumericStepper> _fields = new(StringComparer.Ordinal);
    internal RhinoOrnamentParameters? Parameters { get; private set; }
    internal OrnamentParameterDialog(NativeOrnamentKind kind)
    {
        Title = "JJ — " + kind + " parameters (mm)"; Resizable = true;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        var error = new Label { Text = "Example values are NOT customer measurements. Review each explicitly. Existing geometry engine; final geometry preview follows." };
        layout.AddRow(error);
        void Add(string name, double min, double max, double value)
        {
            var field = new NumericStepper { MinValue = min, MaxValue = max, Value = value, DecimalPlaces = 3, Increment = 0.1 };
            _fields.Add(name, field); layout.AddRow(new Label { Text = name + " (mm)" }, field);
        }
        if (NativeOrnamentCommandCompiler.IsNecklace(kind))
        {
            Add("Chain length", 30, 2000, 400); Add("Link length", 0.5, 40, 5); Add("Link width", 0.3, 30, 3);
            Add("Link thickness", 0.2, 15, 0.8); Add("Link pitch", 0.5, 60, 4);
            layout.AddRow(new Label { Text = "No clasp. Common envelope is derived from chain/link values; max 500 links without truncation." });
        }
        else
        {
            Add("Width", 0.5, 100, 10); Add("Height", 0.5, 100, kind == NativeOrnamentKind.Stud ? 10 : 18);
            Add("Thickness", 0.2, 20, 1.5); Add("Wall", 0.15, 10, 0.8); Add("Edge radius", 0, 10, 0.3);
            if (NativeOrnamentCommandCompiler.IsPendant(kind)) { Add("Bail inner diameter", 0.5, 20, 4); Add("Bail wire", 0.2, 6, 0.8); }
            else { Add("Post length", 0.5, 30, 10); Add("Hoop diameter (hoop only)", 1, 120, 12); }
        }
        double Value(string name) => _fields.TryGetValue(name, out var field) ? field.Value : 0;
        var apply = new Button { Text = "Validate & review" }; var cancel = new Button { Text = "Cancel" };
        apply.Click += (_, _) => {
            try
            {
                Parameters = NativeOrnamentCommandCompiler.Compile(kind, new NativeOrnamentDimensions(Value("Width"), Value("Height"),
                    Value("Thickness"), Value("Wall"), Value("Edge radius"), Value("Post length"), Value("Hoop diameter (hoop only)"),
                    Value("Bail inner diameter"), Value("Bail wire"), Value("Chain length"), Value("Link length"), Value("Link width"),
                    Value("Link thickness"), Value("Link pitch")));
                Close(true);
            }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        };
        var examples = _fields.ToDictionary(p => p.Key, p => p.Value.Value);
        var reset = new Button { Text = "Reset examples" }; reset.Click += (_, _) => { foreach (var field in _fields) field.Value.Value = examples[field.Key]; };
        cancel.Click += (_, _) => Close(false); AbortButton = cancel;
        layout.AddRow(reset, cancel, apply); Content = new Scrollable { Content = layout };
    }
}
