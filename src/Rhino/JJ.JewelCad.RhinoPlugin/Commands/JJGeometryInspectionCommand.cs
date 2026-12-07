using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Commands;

/// <summary>Reuse the actual-document deterministic inspector. No repair or geometry mutation.</summary>
public sealed class JJGeometryInspectionCommand:Command
{
    public override string EnglishName=>"JJGEOMETRYINSPECTION";
    protected override Result RunCommand(RhinoDoc doc,RunMode mode)
    {
        try
        {
            var ids=doc.Objects.GetSelectedObjects(false,false).Take(65).Select(o=>o.Id).ToArray();
            var report=JewelleryGeometryInspector.Inspect(doc,ids);
            using var dialog=new Dialog<bool>{Title="JJ — bounded geometry inspection (not comprehensive)",MinimumSize=new Size(760,550)};
            var layout=new DynamicLayout{Padding=new Padding(12),DefaultSpacing=new Size(8,8)};
            layout.AddRow(new Label{Text=report.Summary+"\nRead-only inspection. No repairs, structural strength or manufacturing certification.\nFor finding navigation and consented AI explanations use LEFT AI Workshop → Jewellery Design Inspector."});
            layout.AddRow(new TextArea{ReadOnly=true,Wrap=true,Height=430,Text=string.Join("\n\n",report.Findings.Select(f=>f.Code+" / "+f.Evidence+" / "+f.Severity+"\nObjects: "+string.Join(", ",f.ObjectIds)+"\n"+f.Message+"\nMethod: "+f.Method))});
            var close=new Button{Text="Close"};close.Click+=(_,_)=>dialog.Close(true);dialog.AbortButton=close;layout.AddRow(close);dialog.Content=layout;dialog.ShowModal(RhinoEtoApp.MainWindow);return Result.Success;
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or OperationCanceledException)
        {RhinoApp.WriteLine("Inspection incomplete; no clean-result claim: "+ex.Message);return Result.Failure;}
    }
}
