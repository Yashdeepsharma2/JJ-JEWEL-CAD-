using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Contracts.Cad;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Commands;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Native manual entry point. AI cannot call this UI to mint approval; it needs its own reviewed-plan adapter.</summary>
internal static class NativeRingTool
{
    internal static Result Run(RhinoDoc document, NativeRingCommandId commandId)
    {
        try
        {
            var definition = NativeRingCommandRegistry.Get(commandId);
            var plugin = JJJewelCadPlugin.Instance;
            var revision = plugin?.WorkspaceRevision(document);
            if (plugin is null || revision is null) { RhinoApp.WriteLine("JJ command services are unavailable."); return Result.Failure; }
            var designId = Guid.NewGuid().ToString("D");
            var componentId = Guid.NewGuid().ToString("D");
            RhinoRingBandParameters? original = null;
            if (definition.RequiresSelection)
            {
                var selected = document.Objects.GetSelectedObjects(false, false).Take(2).ToArray();
                if (selected.Length != 1) { RhinoApp.WriteLine("Select exactly one managed JJ ring band before editing."); return Result.Failure; }
                var attributes = selected[0].Attributes;
                if (attributes.GetUserString("JJ.JewelCad.Managed") != "1" || attributes.GetUserString("JJ.JewelCad.Category") != "RingBand" ||
                    !Guid.TryParse(attributes.GetUserString("JJ.JewelCad.DesignId"), out var design) ||
                    !Guid.TryParse(attributes.GetUserString("JJ.JewelCad.ComponentId"), out var component))
                { RhinoApp.WriteLine("Selection is not a supported managed ring band; nothing changed."); return Result.Failure; }
                if (!plugin.TryReadNativeRing(document, selected[0], out original, out var editError) || original is null || original.ParameterVersion >= 1000)
                { RhinoApp.WriteLine(editError ?? "Stored parameters are invalid or version exhausted; nothing changed."); return Result.Failure; }
                designId = design.ToString("D"); componentId = component.ToString("D");
            }
            if (original is not null)
            {
                var scale = original.Unit switch { RhinoLengthUnit.Centimeters => 10d, RhinoLengthUnit.Meters => 1000d,
                    RhinoLengthUnit.Inches => 25.4d, RhinoLengthUnit.Feet => 304.8d, _ => 1d };
                if (original.ProfileKind is not (RhinoJewelleryProfileKind.Flat or RhinoJewelleryProfileKind.Rounded or RhinoJewelleryProfileKind.Tapered) ||
                    original.InnerDiameter * scale < 10 || original.InnerDiameter * scale > 45 ||
                    original.BandWidth * scale < 0.5 || original.BandWidth * scale > 20 ||
                    original.RadialThickness * scale < 0.3 || original.RadialThickness * scale > 12 || original.TaperRatio > 0.89)
                { RhinoApp.WriteLine("Existing profile/dimensions are outside this editor's supported range. No values were clamped or changed."); return Result.Failure; }
            }
            using var editor = new RingParameterDialog(definition, original);
            if (!editor.ShowModal(RhinoEtoApp.MainWindow) || editor.Parameters is null) return Result.Cancel;
            var parameters = editor.Parameters;
            // A separate, non-default approval prevents Apply from being mistaken for a mere preview.
            using var review = new RingReviewDialog(definition.Name, parameters, componentId, revision);
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
            { RhinoApp.WriteLine("Document changed during review. Reopen the command and approve fresh parameters."); return Result.Failure; }
            var approval = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var request = NativeRingCommandRegistry.Compile(commandId, document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),
                designId, componentId, approval, parameters);
            var envelope = new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"),
                RhinoIpcOperations.JewelleryOperationExecute, revision, DateTimeOffset.UtcNow.AddMinutes(1), RhinoToolRequest.ForJewellery(request));
            // Host API runs synchronously on Rhino UI thread; cancellation is supported before execution through Cancel dialogs.
            var result = plugin.ExecuteNativeRing(document, envelope, CancellationToken.None);
            RhinoApp.WriteLine(result.Succeeded ? $"JJ ring operation succeeded. Component {result.ComponentId}; revision {result.DocumentRevision}." :
                $"JJ operation failed: {result.ErrorCode}: {result.Message}. Geometry changed: {result.GeometryChanged}. Inspect Rhino before retrying.");
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or JsonException)
        {
            RhinoApp.WriteLine("JJ ring command could not complete. Inputs or stored context are invalid; inspect Rhino before retrying.");
            return Result.Failure;
        }
    }
}

internal sealed class RingParameterDialog : Dialog<bool>
{
    private readonly NumericStepper _diameter = Field(10, 45);
    private readonly NumericStepper _width = Field(0.5, 20);
    private readonly NumericStepper _thickness = Field(0.3, 12);
    private readonly NumericStepper _taper = Field(0, 0.89);
    private readonly Label _error = new() { Text = "All dimensions millimetres. Preview is parameters only, not temporary geometry." };
    internal RhinoRingBandParameters? Parameters { get; private set; }
    internal RingParameterDialog(NativeRingCommandDefinition command, RhinoRingBandParameters? original)
    {
        Title = "JJ — " + command.Name; Resizable = true; MinimumSize = new Size(400, 300);
        var profile = original?.ProfileKind ?? command.Profile!.Value;
        var scale = original?.Unit switch { RhinoLengthUnit.Centimeters => 10d, RhinoLengthUnit.Meters => 1000d,
            RhinoLengthUnit.Inches => 25.4d, RhinoLengthUnit.Feet => 304.8d, _ => 1d };
        void Reset()
        {
            _diameter.Value = (original?.InnerDiameter ?? 18) * scale;
            _width.Value = (original?.BandWidth ?? 2.5) * scale;
            _thickness.Value = (original?.RadialThickness ?? 1.8) * scale;
            _taper.Value = original?.TaperRatio ?? (profile == RhinoJewelleryProfileKind.Tapered ? 0.2 : 0);
        }
        Reset(); _taper.Enabled = profile == RhinoJewelleryProfileKind.Tapered;
        var apply = new Button { Text = "Validate & Review" };
        apply.Click += (_, _) =>
        {
            try
            {
                var parameters = new RhinoRingBandParameters(_diameter.Value, _width.Value, _thickness.Value, RhinoLengthUnit.Millimeters,
                    profile, original?.ProfileId ?? "jj-native-" + profile, original?.DisplayName ?? command.Name,
                    (original?.ParameterVersion ?? 0) + 1, _taper.Value, original?.CustomVertices);
                var error = parameters.Validate();
                if (error is not null) { _error.Text = error; return; }
                var domain = new RingBandParameters(Length.From(parameters.InnerDiameter, LengthUnit.Millimeters),
                    Length.From(parameters.BandWidth, LengthUnit.Millimeters), Length.From(parameters.RadialThickness, LengthUnit.Millimeters),
                    new JewelleryProfileDefinition(parameters.ProfileId, (JewelleryProfileKind)profile, parameters.TaperRatio,
                        parameters.CustomVertices.Select(v => new ProfileVertex(v.RadialFraction, v.AxialFraction))));
                var validation = domain.Validate(ModellingPrecision.DefaultFor(LengthUnit.Millimeters));
                if (!validation.IsValid) { _error.Text = string.Join("\n", validation.Errors.Select(e => e.Message)); return; }
                Parameters = parameters; Close(true);
            }
            catch (ArgumentException) { _error.Text = "Unsupported profile or dimension combination. No geometry changed."; }
        };
        var cancel = new Button { Text = "Cancel" }; cancel.Click += (_, _) => Close(false);
        var reset = new Button { Text = "Reset inputs" }; reset.Click += (_, _) => Reset();
        DefaultButton = apply; AbortButton = cancel;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = "Profile: " + profile + ". Defaults below require your review." });
        layout.AddRow(new Label { Text = "Inner diameter (mm)" }, _diameter);
        layout.AddRow(new Label { Text = "Width (mm)" }, _width);
        layout.AddRow(new Label { Text = "Radial thickness (mm)" }, _thickness);
        layout.AddRow(new Label { Text = "Profile taper ratio (not circumferential shank taper)" }, _taper);
        layout.AddRow(_error); layout.AddRow(reset, cancel, apply); Content = layout;
    }
    private static NumericStepper Field(double min, double max) => new() { MinValue = min, MaxValue = max, DecimalPlaces = 3, Increment = 0.1 };
}

internal sealed class RingReviewDialog : Dialog<bool>
{
    internal RingReviewDialog(string name, RhinoRingBandParameters parameters, string component, string revision)
    {
        Title = "JJ — explicit geometry approval";
        var approve = new Button { Text = "Approve geometry change" }; approve.Click += (_, _) => Close(true);
        var cancel = new Button { Text = "Reject / Cancel" }; cancel.Click += (_, _) => Close(false);
        AbortButton = cancel; // No default affirmative button.
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = $"{name}\nComponent: {component}\nReviewed revision: {revision}\nProfile: {parameters.ProfileKind}\nInner diameter: {parameters.InnerDiameter} mm\nWidth: {parameters.BandWidth} mm\nRadial thickness: {parameters.RadialThickness} mm\nProfile taper: {parameters.TaperRatio}\nCreates or replaces actual Rhino geometry. Not manufacturing certification." });
        layout.AddRow(cancel, approve); Content = layout;
    }
}
