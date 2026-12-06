using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Commands;
public sealed class JJBraceletStudioCommand:Command
{
    public override string EnglishName=>"JJBRACELETSTUDIO";
    protected override Result RunCommand(RhinoDoc doc,RunMode mode)
    {
        using var dialog=new Dialog<int>{Title="JJ — Bracelet, Bangle & Kada (existing workflows)",MinimumSize=new Size(580,280)};
        var layout=new DynamicLayout{Padding=new Padding(12),DefaultSpacing=new Size(8,8)};
        layout.AddRow(new Label{Text="Bounded existing generators, not the complete Phase48 studio.\nReview every dimension; defaults are proposals, not measured wrist fit.\nNo permanent geometry on opening/cancelling this launcher.\nEach native tool retains detached geometry review and explicit approval.\nHinge function, clasp strength and physical flexibility are NOT certified."});
        void Add(string text,int choice){var b=new Button{Text=text};b.Click+=(_,_)=>dialog.Close(choice);layout.AddRow(b);}
        Add("Bangle — existing profile/dimensions",1);Add("Solid kada — existing profile/dimensions",2);Add("Link bracelet — existing reviewed dimensions",3);Add("Cancel",0);dialog.Content=layout;
        var choice=dialog.ShowModal(RhinoEtoApp.MainWindow);if(choice==0)return Result.Cancel;
        if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber)return Result.Failure;
        return choice switch{1=>NativeWristwearTool.Run(doc,false),2=>NativeWristwearTool.Run(doc,true),3=>NativeBraceletTool.Run(doc),_=>Result.Cancel};
    }
}
