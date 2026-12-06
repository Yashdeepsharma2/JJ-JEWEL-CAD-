using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal sealed class BezelParameterDialog : NativeSettingParameterDialog
{
    internal BezelParameterDialog(GemstoneDefinition stone)
    {
        Title = "JJ — Full bezel for selected stone"; Resizable = true; MinimumSize = new Size(440, 380);
        var wall = Field(0.25, 3, 0.85); var height = Field(0.4, 8, 2.4); var rim = Field(0.1, 1.5, 0.4);
        var seat = Field(0.1, 4, 0.7); var clearance = Field(0, 0.5, 0.05); var bearing = Field(0.05, 3, 0.35); var overlap = Field(0, 0.5, 0.05);
        var error = new Label { Text = "Defaults need review. No geometry preview or manufacturing certification." };
        var apply = new Button { Text = "Validate & Review" };
        apply.Click += (_, _) =>
        {
            try
            {
                Parameters = NativeBezelCommandCompiler.Compile(stone, wall.Value, height.Value, rim.Value, seat.Value, clearance.Value, bearing.Value, overlap.Value);
                Close(true);
            }
            catch (ArgumentException exception) { error.Text = exception.Message; }
        };
        var cancel = new Button { Text = "Cancel" }; cancel.Click += (_, _) => Close(false); AbortButton = cancel; DefaultButton = apply;
        var reset = new Button { Text = "Reset inputs" }; reset.Click += (_, _) => { wall.Value = 0.85; height.Value = 2.4; rim.Value = 0.4; seat.Value = 0.7; clearance.Value = 0.05; bearing.Value = 0.35; overlap.Value = 0.05; };
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 7) };
        layout.AddRow(new Label { Text = $"Stone: {stone.Name}\nFull 360° bezel only. Tolerance 0.02 mm; base 1 mm; no rolled rim/milgrain." });
        foreach (var field in new (string Name, NumericStepper Input)[] { ("Wall (mm)", wall), ("Height (mm)", height), ("Rim (mm)", rim),
            ("Seat depth (mm)", seat), ("Clearance (mm)", clearance), ("Bearing width (mm)", bearing), ("Girdle overlap (mm)", overlap) })
            layout.AddRow(new Label { Text = field.Name }, field.Input);
        layout.AddRow(error); layout.AddRow(reset, cancel, apply); Content = layout;
    }
    private static NumericStepper Field(double min, double max, double value) => new() { MinValue = min, MaxValue = max, Value = value, DecimalPlaces = 3, Increment = 0.05 };
}
