using Eto.Forms;
using JJ.JewelCad.Domain;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal sealed class SmartComponentParameterDialog : Dialog<bool>
{
    internal SmartComponentConfiguration? Configuration { get; private set; }
    internal SmartComponentParameterDialog(SmartJewelleryComponent definition, SmartComponentConfiguration? prior = null)
    {
        Title = "JJ Smart — " + definition.Name;
        var layout = NativePatternConnectorTools.Layout(); var fields = new Dictionary<string, NumericStepper>(StringComparer.Ordinal);
        var note = new Label { Text = definition.Description + "\nReview example/default values explicitly. Lengths are mm; Number is dimensionless.\nStatic definitions support pose/replacement only, not invented shape parameters." };
        layout.AddRow(note);
        if (!definition.SupportsNumericEditing) { layout.AddRow(new Label { Text = "Unsupported nonnumeric/derived schema — insertion unavailable in this numeric editor." }); var close = new Button { Text = "Cancel" }; close.Click += (_,_) => Close(false); AbortButton = close; layout.AddRow(close); Content = layout; return; }
        foreach (var parameter in definition.ParameterSchema)
        {
            var value = prior is not null && prior.Values.TryGetValue(parameter.Name, out var old) ? old : parameter.DefaultValue.Number;
            var minimum = parameter.Minimum?.Number ?? -1000; var maximum = parameter.Maximum?.Number ?? 1000;
            if (value < minimum || value > maximum) throw new ArgumentException("Stored parameter outside editor bounds; no clamping.");
            var field = NativePatternConnectorTools.Field(minimum, maximum, value);
            fields.Add(parameter.Name, field); layout.AddRow(new Label { Text = parameter.Name + " (" + (parameter.Kind == ParametricParameterKind.Length ? "mm" : "number") + ")" }, field);
        }
        var x = NativePatternConnectorTools.Field(-1000,1000,prior?.Xmm ?? 0); var y = NativePatternConnectorTools.Field(-1000,1000,prior?.Ymm ?? 0);
        var z = NativePatternConnectorTools.Field(-1000,1000,prior?.Zmm ?? 0); var rotation = NativePatternConnectorTools.Field(-360,360,prior?.RotationDegrees ?? 0);
        layout.AddRow(new Label { Text = "Absolute world X/Y/Z mm" },x,y,z); layout.AddRow(new Label { Text = "World Z rotation (degrees)" },rotation);
        var reset = new Button { Text = "Reset to definition defaults" }; reset.Click += (_,_) => { foreach(var p in definition.ParameterSchema) fields[p.Name].Value=p.DefaultValue.Number; x.Value=y.Value=z.Value=rotation.Value=0; };
        var apply = new Button { Text = "Validate & preview actual geometry" }; var cancel = new Button { Text = "Cancel" };
        apply.Click += (_,_) => {
            try {
                Configuration = new SmartComponentConfiguration(1,prior?.InstanceId ?? Guid.NewGuid(),definition.ComponentId,definition.Version,
                    fields.ToDictionary(p=>p.Key,p=>p.Value.Value,StringComparer.Ordinal),x.Value,y.Value,z.Value,rotation.Value,prior?.Dependencies ?? Array.Empty<Guid>());
                Configuration.Validate(SmartComponentHost.Catalogue); Close(true);
            } catch(Exception ex) when(ex is ArgumentException or InvalidOperationException) { note.Text=ex.Message; }
        };
        cancel.Click += (_,_) => Close(false); AbortButton=cancel; layout.AddRow(reset,cancel,apply); Content=new Scrollable { Content=layout };
    }
}
