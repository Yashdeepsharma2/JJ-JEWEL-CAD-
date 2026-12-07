using Eto.Forms;
using Eto.Drawing;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal static class VersionComparisonControls
{
    internal static void Show()
    {
        using var dialog=new Dialog{Title="JJ — compare two saved3DM archives (read-only)",MinimumSize=new Size(850,650)};
        var layout=new DynamicLayout{Padding=new Padding(10),DefaultSpacing=new Size(6,8)};var previous=new TextBox{ReadOnly=true};var current=new TextBox{ReadOnly=true};var result=new TextArea{ReadOnly=true,Wrap=true,Height=400};
        void Browse(TextBox field){using var choose=new OpenFileDialog{Title="Explicitly authorize reading one saved3DM"};choose.Filters.Add(new FileFilter("Rhino archive",".3dm"));if(choose.ShowDialog(dialog)==DialogResult.Ok){field.Text=choose.FileName;result.Text="File choice changed; compare afresh. No retained geometry/result.";}}
        var before=new Button{Text="Choose previous saved file"};before.Click+=(_,_)=>Browse(previous);var after=new Button{Text="Choose current saved file"};after.Click+=(_,_)=>Browse(current);
        var compare=new Button{Text="Approve reading both files / compare"};compare.Click+=(_,_)=>{
            result.Text="Reading approved saved archives…";
            try{result.Text=NativeVersionComparison.Compare(previous.Text??string.Empty,current.Text??string.Empty,CancellationToken.None);}
            catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or OperationCanceledException){result.Text="Comparison refused/incomplete: "+ex.Message+"\nNo complete-result or restore claim.";}
        };
        var close=new Button{Text="Close"};close.Click+=(_,_)=>dialog.Close();layout.AddRow(new Label{Text="Saved archives only; not unsaved active-document state.1000objects/file, same units,256MiB/file.\nExplicit selection authorizes local reads; no provider upload or filesystem scanning.\nNo snapshot capture, automatic restore or visual overlay. Exact geometry changes are NOT tolerance-equivalent shape verdicts.\nSynchronous native file parsing/comparison may block UI; cancellation unavailable inside native calls."});layout.AddRow(before,previous);layout.AddRow(after,current);layout.AddRow(compare);layout.AddRow(result);layout.AddRow(close);dialog.Content=layout;dialog.ShowModal(RhinoEtoApp.MainWindow);
    }
}
