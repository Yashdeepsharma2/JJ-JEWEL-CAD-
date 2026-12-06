using System.Text.Json;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Commands;
using Rhino.Geometry;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal static class NativePatternConnectorTools
{
    internal static Result Pattern(RhinoDoc document, NativePatternParameters? proposed = null)
    {
        var revision = JJJewelCadPlugin.Instance?.WorkspaceRevision(document);
        var selection = document.Objects.GetSelectedObjects(false, false).Take(2).ToArray();
        if (revision is null || document.ModelUnitSystem != UnitSystem.Millimeters || selection.Length != 1 ||
            selection[0].IsLocked || selection[0].IsHidden || selection[0].IsReference || selection[0].Geometry is not Brep source || !source.IsSolid) return Result.Failure;
        try
        {
            using var dialog = new Dialog<bool> { Title = "JJ — bounded pattern" };
            var kind = new DropDown(); kind.Items.Add("Linear +X (original retained)"); kind.Items.Add("Circular in XY (explicit world centre)"); kind.SelectedIndex = 0;
            var copies = Field(1, 200, 5); copies.DecimalPlaces = 0; copies.Increment = 1;
            var distance = Field(0.01, 500, 5); var x = Field(-1000, 1000, 0); var y = Field(-1000, 1000, 0); var z = Field(-1000, 1000, 0); var angle = Field(-360, 360, 0);
            if (proposed is not null)
            {
                proposed.Validate(); if (proposed.PitchOrRadiusMm < 0.01) throw new ArgumentException("Proposed pitch/radius is below native editor precision; no clamping."); kind.SelectedIndex = (int)proposed.Kind; copies.Value = proposed.Copies;
                distance.Value = proposed.PitchOrRadiusMm; x.Value = proposed.CentreXmm; y.Value = proposed.CentreYmm; z.Value = proposed.CentreZmm; angle.Value = proposed.StartAngleDegrees;
            }
            var layout = Layout(); layout.AddRow(new Label { Text = "Creates NEW independent solids; source ID/geometry preserved. Pattern copies get fresh JJ identities, not duplicated assembly/component IDs.\nCircular pivot = source bounding-box centre; review its derived coordinates below. No collision/fit certification." });
            layout.AddRow(kind); layout.AddRow(new Label { Text = "New copies" }, copies); layout.AddRow(new Label { Text = "Linear pitch / circle radius (mm)" }, distance);
            layout.AddRow(new Label { Text = "Circle centre X/Y/Z (mm)" }, x, y, z); layout.AddRow(new Label { Text = "Circle start angle (degrees)" }, angle);
            var apply = new Button { Text = "Build real preview" }; var cancel = new Button { Text = "Cancel" };
            apply.Click += (_, _) => dialog.Close(true); cancel.Click += (_, _) => dialog.Close(false); dialog.AbortButton = cancel;
            layout.AddRow(cancel, apply); dialog.Content = layout;
            if (!dialog.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            var parameters = new NativePatternParameters((NativePatternKind)kind.SelectedIndex, (int)copies.Value, distance.Value, x.Value, y.Value, z.Value, angle.Value);
            parameters.Validate();
            var component = Guid.NewGuid().ToString("D");
            var placements = parameters.Kind == NativePatternKind.Linear ? OrnamentRepetition.Linear(component, parameters.Copies + 1, parameters.PitchOrRadiusMm).Skip(1).ToArray() :
                OrnamentRepetition.Circular(component, parameters.Copies, parameters.PitchOrRadiusMm, parameters.StartAngleDegrees * Math.PI / 180).ToArray();
            var pivot = source.GetBoundingBox(true).Center;
            using var draft = new NativePreparedGeometry { AppearanceTemplate = selection[0].Attributes.Duplicate(), Recipe = JsonSerializer.Serialize(new { parameters, SourceId = selection[0].Id, Pivot = new[] { pivot.X, pivot.Y, pivot.Z } }) };
            foreach (var placement in placements)
            {
                var copy = source.DuplicateBrep(); draft.Parts.Add(copy);
                if (parameters.Kind == NativePatternKind.Circular &&
                    (!copy.Transform(Transform.Translation(-pivot.X, -pivot.Y, -pivot.Z)) ||
                     !copy.Transform(Transform.Rotation(placement.RotationRadians, Vector3d.ZAxis, Point3d.Origin)))) throw new ArgumentException("Pattern rotation failed.");
                var translation = parameters.Kind == NativePatternKind.Linear ? Transform.Translation(placement.XMillimeters, placement.YMillimeters, placement.ZMillimeters) :
                    Transform.Translation(parameters.CentreXmm + placement.XMillimeters, parameters.CentreYmm + placement.YMillimeters, parameters.CentreZmm);
                if (!copy.Transform(translation) || !NativeFinishingReview.Valid(copy) || GeometryBase.GeometryEquals(copy, source))
                    throw new ArgumentException("Invalid pattern or a copy coincides with the retained source. Adjust count/centre/radius/phase.");
            }
            return NativeFinishingReview.ReviewAndCommit(document, draft, "Pattern", revision, $"{draft.Parts.Count} NEW independent copies. Source pivot {pivot}. Original retained; overlaps are not checked.") ? Result.Success : Result.Cancel;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        { RhinoApp.WriteLine("Pattern refused: " + ex.Message); return Result.Failure; }
    }
    internal static Result Connector(RhinoDoc document, ConnectorConfiguration? proposed = null)
    {
        var revision = JJJewelCadPlugin.Instance?.WorkspaceRevision(document);
        if (revision is null || document.ModelUnitSystem != UnitSystem.Millimeters) return Result.Failure;
        try
        {
            using var dialog = new Dialog<bool> { Title = "JJ — connector / finding" };
            var styles = Enum.GetValues(typeof(ClaspStyle)).Cast<ClaspStyle>().Where(s => s != ClaspStyle.Custom).ToArray();
            var style = new DropDown(); foreach (var item in styles) style.Items.Add(item.ToString()); style.SelectedIndex = -1;
            var wire = Field(0.2, 6, 0.9); var outer = Field(0.5, 40, 6); var gap = Field(0, 19.9, 1);
            var spring = new CheckBox { Text = "Represent spring-loaded mechanism (geometry only; no force analysis)", Checked = false };
            if (proposed is not null)
            {
                if (proposed.EngravingText is not null || proposed.Validate().Any(i => i.Severity == GeometryValidationSeverity.Error)) throw new ArgumentException("Invalid connector proposal or unsupported automatic connector engraving.");
                style.SelectedIndex = Array.IndexOf(styles, proposed.Style); wire.Value = proposed.WireDiameterMillimeters;
                outer.Value = proposed.OuterDiameterMillimeters; gap.Value = proposed.GapMillimeters; spring.Checked = proposed.SpringLoaded;
            }
            var layout = Layout(); var error = new Label { Text = "Choose an explicit style. Examples require review. No mechanical/load/fatigue certification." };
            layout.AddRow(error); layout.AddRow(style); layout.AddRow(new Label { Text = "Wire diameter (mm)" }, wire); layout.AddRow(new Label { Text = "Outer diameter (mm)" }, outer); layout.AddRow(new Label { Text = "Opening (mm)" }, gap); layout.AddRow(spring);
            ConnectorConfiguration? configuration = null;
            var apply = new Button { Text = "Validate & build preview" }; var cancel = new Button { Text = "Cancel" };
            apply.Click += (_, _) => {
                try
                {
                    if (style.SelectedIndex < 0) throw new ArgumentException("Select style.");
                    configuration = new ConnectorConfiguration(styles[style.SelectedIndex], wire.Value, outer.Value, gap.Value, spring.Checked == true, null);
                    var errors = configuration.Validate().Where(i => i.Severity == GeometryValidationSeverity.Error).ToArray();
                    if (errors.Length != 0) throw new ArgumentException(errors[0].Message); dialog.Close(true);
                }
                catch (ArgumentException ex) { error.Text = ex.Message; }
            };
            cancel.Click += (_, _) => dialog.Close(false); dialog.AbortButton = cancel; layout.AddRow(cancel, apply); dialog.Content = layout;
            if (!dialog.ShowModal(RhinoEtoApp.MainWindow) || configuration is null) return Result.Cancel;
            var mesh = OrnamentClaspBuilder.Build(configuration, out var diagnostics);
            if (diagnostics.Any(i => i.Severity == GeometryValidationSeverity.Error)) throw new ArgumentException("Connector engine rejected configuration; its fallback mesh is NOT executable output.");
            using var draft = new NativePreparedGeometry { Recipe = JsonSerializer.Serialize(configuration) };
            var brep = RhinoTextGeometryEngine.ToSolidBrep(document, mesh);
            if (brep is null) throw new ArgumentException("Cannot convert connector to Rhino solid."); draft.Parts.Add(brep);
            if (!NativeFinishingReview.Valid(brep)) throw new ArgumentException("Connector is not a valid solid.");
            return NativeFinishingReview.ReviewAndCommit(document, draft, "Connector", revision,
                string.Join("\n", diagnostics.Select(i => i.Message)) + "\nStandalone connector at origin, not automatically joined to another component.") ? Result.Success : Result.Cancel;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        { RhinoApp.WriteLine("Connector refused: " + ex.Message); return Result.Failure; }
    }
    internal static NumericStepper Field(double min, double max, double value) => new() { MinValue = min, MaxValue = max, Value = value, DecimalPlaces = 3, Increment = 0.1 };
    internal static DynamicLayout Layout() => new() { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
}
