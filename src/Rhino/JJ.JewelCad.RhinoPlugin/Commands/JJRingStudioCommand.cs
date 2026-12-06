using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Commands;

/// <summary>Phase45 entry point reuses existing approved native tools; no duplicate executor.</summary>
public sealed class JJRingStudioCommand:Command
{
    public override string EnglishName=>"JJRINGSTUDIO";
    protected override Result RunCommand(RhinoDoc doc,RunMode mode)
    {
        using var dialog=new Dialog<int>{Title="JJ — Ring Design Studio (bounded existing workflows)",MinimumSize=new Size(620,360)};
        var layout=new DynamicLayout{Padding=new Padding(12),DefaultSpacing=new Size(8,8)};
        layout.AddRow(new Label{Text="Existing engines only. This launcher is NOT the complete Phase45 studio.\nNo geometry is created by opening or cancelling this dialog.\nNative tools provide their own dimensions, detached preview and final approval.\nConnected assembly currently supports the existing narrow oval/prong recipe,\nnot advanced galleries, halos, pavé shoulders or arbitrary assemblies."});
        void Add(string text,int choice){var button=new Button{Text=text};button.Click+=(_,_)=>dialog.Close(choice);layout.AddRow(button);}
        Add("New connected ring — explicit existing specification",1);Add("Edit selected connected ring — existing scoped workflow",2);
        Add("New flat shank — existing dimensions / approval",3);Add("New rounded shank — existing dimensions / approval",4);
        Add("Edit selected managed shank dimensions",5);Add("Cancel",0);dialog.Content=layout;
        var choice=dialog.ShowModal(RhinoEtoApp.MainWindow);
        if(choice==0)return Result.Cancel;
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)return Result.Failure;
        return choice switch{
            1=>NativeRingAssemblyTool.Run(doc,false),2=>NativeRingAssemblyTool.Run(doc,true),
            3=>NativeRingTool.Run(doc,JJ.JewelCad.Contracts.Cad.NativeRingCommandId.CreateFlatShank),
            4=>NativeRingTool.Run(doc,JJ.JewelCad.Contracts.Cad.NativeRingCommandId.CreateRoundedShank),
            5=>NativeRingTool.Run(doc,JJ.JewelCad.Contracts.Cad.NativeRingCommandId.EditRingDimensions),_=>Result.Cancel};
    }
}
