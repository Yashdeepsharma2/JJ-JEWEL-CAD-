using System.Globalization;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Constraints;
using Rhino;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class CircleConstraintControls
{
    internal static void Show(RhinoDoc doc)
    {
        using var dialog=new Dialog{Title="JJ — measured circle constraint evaluation",MinimumSize=new Size(720,470)};
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};var kind=new DropDown();foreach(var name in Enum.GetNames(typeof(CircleConstraintKind)))kind.Items.Add(name);kind.SelectedIndex=0;
        var target=new TextBox{Text="0"};var details=new TextArea{ReadOnly=true,Height=290,Wrap=true};var evaluate=new Button{Text="Evaluate actual selected circle pair"};var close=new Button{Text="Close"};
        kind.SelectedIndexChanged+=(_,_)=>details.Text="Rule changed; reevaluate. No active maintained constraint.";target.TextChanged+=(_,_)=>details.Text="Target changed; reevaluate. No geometry changed.";
        evaluate.Click+=(_,_)=>{
            try
            {
                if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new ArgumentException("Active mm document required; no automatic unit change.");
                var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision.");var objects=doc.Objects.GetSelectedObjects(false,false).Take(3).ToArray();if(objects.Length!=2)throw new ArgumentException("Select exactly two actual circle CURVES, not gemstone bounding boxes or arbitrary Breps.");
                MeasuredCircle Read(int i)
                {
                    if(objects[i].Geometry is not Curve curve||!curve.IsValid||!curve.TryGetCircle(out var circle,doc.ModelAbsoluteTolerance))throw new ArgumentException("Selected object is not a valid circle curve recognized within document absolute tolerance.");
                    return new(objects[i].Id,circle.Center.X,circle.Center.Y,circle.Center.Z,circle.Radius,circle.Plane.Normal.X,circle.Plane.Normal.Y,circle.Plane.Normal.Z);
                }
                if(!double.TryParse(target.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var number))throw new ArgumentException("Explicit invariant target required; zero for concentric/equal-radius, mm for center distance.");
                var a=Read(0);var b=Read(1);var rule=new CircleConstraint(Guid.NewGuid(),(CircleConstraintKind)kind.SelectedIndex,Length.From(number,LengthUnit.Millimeters),Length.From(doc.ModelAbsoluteTolerance,LengthUnit.Millimeters),doc.ModelAngleToleranceRadians);
                var result=CircleConstraintEvaluation.Evaluate(a,b,new[]{rule}).Single();
                if(JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision)throw new ArgumentException("Document changed during evaluation; discard results.");
                details.Text="Objects: "+a.ObjectId+" / "+b.ObjectId+"\nRule: "+rule.Kind+"\nResult: "+result.Status+"\nLinear residual mm: "+result.LinearResidualMm.ToString("G17",CultureInfo.InvariantCulture)+"\nUnoriented axis angle radians: "+result.AxisAngleRadians.ToString("G17",CultureInfo.InvariantCulture)+"\nLinear tolerance mm: "+rule.LinearTolerance.Millimeters.ToString("G17",CultureInfo.InvariantCulture)+"\nAngular tolerance radians: "+rule.AngularToleranceRadians.ToString("G17",CultureInfo.InvariantCulture)+"\n"+result.Method+"\nSnapshot revision "+revision+"; historical measurement only after document changes. Reevaluate manually. Source not runtime verified.";
            }
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException){details.Text="Constraint evaluation refused/incomplete: "+ex.Message+"\nNo solved-state or geometry update claim.";}
        };
        close.Click+=(_,_)=>dialog.Close();layout.AddRow(new Label{Text="Read-only analytic evaluator for TWO actual circle curves only. No general NURBS constraint solver.\nDoes not create persistent constraints, impose design intent, move geometry or regenerate assemblies.\nConcentric = coincident centers and parallel (unoriented) circle axes; equal radius alone does not imply alignment."});layout.AddRow(kind,target);layout.AddRow(evaluate);layout.AddRow(details);layout.AddRow(close);dialog.Content=layout;dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
}
