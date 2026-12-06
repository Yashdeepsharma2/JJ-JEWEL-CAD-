using Eto.Forms;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Interoperability;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

[System.Runtime.InteropServices.Guid("A61581A8-325B-4F0D-81CE-E78136E47261")]
public sealed class CadFileWorkspacePanel : LiveWorkspacePanel
{
    private readonly TextBox _input=new(),_output=new();private readonly DropDown _units=new(),_scope=new();
    private readonly CheckBox _consent=new(){Text="Approve local file read/export. I understand stated format losses and verification limits."};
    private readonly TextArea _results=new(){ReadOnly=true,Height=260,Wrap=true};
    public CadFileWorkspacePanel(uint documentSerialNumber)
    {
        var layout=NativePatternConnectorTools.Layout();layout.AddRow(DocumentStatus);
        layout.AddRow(new Label{Text="CAD File Workspace — genuine Rhino native adapter. No document replacement or automatic scaling."});
        var matrix=new TextArea{ReadOnly=true,Height=190,Wrap=true,Text=string.Join("\n\n",CadCapabilityRegistry.All.Select(c=>c.Format+": "+c.Adapter+". Runtime read/write NOT VERIFIED. "+c.Limitation))};layout.AddRow(matrix);
        foreach(var name in Enum.GetNames(typeof(CadLengthUnit)))_units.Items.Add(name);_units.SelectedIndex=0;
        _scope.Items.Add("Selected actual objects");_scope.Items.Add("Complete document (unsupported content causes refusal)");_scope.SelectedIndex=0;
        layout.AddRow(new Label{Text="Expected input / output units: must match; no implicit conversion"});layout.AddRow(_units);
        layout.AddRow(new Label{Text="3DM file for READ-ONLY inspection, not live import"});layout.AddRow(_input);
        Add(layout,"Browse input 3DM",()=>{using var d=new OpenFileDialog();d.Filters.Add(new FileFilter("Rhino native archive",".3dm"));if(d.ShowDialog(this)==DialogResult.Ok)_input.Text=d.FileName;});
        layout.AddRow(_consent);Add(layout,"Parse & inspect native archive without changing document",()=>{var path=_input.Text;var result=NativeCadFileExchange.Inspect(new CadImportRequest(path,CadCapabilityRegistry.Detect(path),(CadLengthUnit)_units.SelectedIndex,_consent.Checked==true),CancellationToken.None);_results.Text=$"Objects: {result.ObjectCount}; units: {result.Units}; SHA256: {result.Hash}\n{result.Diagnostic}";_consent.Checked=false;});
        layout.AddRow(_scope);layout.AddRow(new Label{Text="NEW 3DM export path"});layout.AddRow(_output);
        Add(layout,"Browse output 3DM",()=>{using var d=new SaveFileDialog();d.Filters.Add(new FileFilter("Rhino native archive",".3dm"));if(d.ShowDialog(this)==DialogResult.Ok)_output.Text=d.FileName;});
        Add(layout,"Export NEW native archive & compare reopened geometry",()=>{var doc=RhinoDoc.ActiveDoc??throw new DomainValidationException("No active Rhino document.");var scope=(CadExchangeScope)_scope.SelectedIndex;var ids=scope==CadExchangeScope.Selection?doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id):Enumerable.Empty<Guid>();var request=new CadExportRequest(_output.Text,CadExchangeFormat.ThreeDm,scope,(CadLengthUnit)_units.SelectedIndex,ids,_consent.Checked==true);_results.Text=NativeCadFileExchange.Export(doc,request,CancellationToken.None);_consent.Checked=false;});
        Add(layout,"Open manufacturing STL mesh/export controls",()=>Panels.OpenPanel(typeof(JewelleryManufacturingPanel).GUID));
        layout.AddRow(new Label{Text="STEP/IGES/OBJ/PLY/3MF/FBX live import disabled in this bounded workspace: no installed translator/runtime verification. No mesh-to-Brep or model-difference results fabricated. Cancellation is available at adapter boundaries, not during synchronous Rhino calls. Full import workflow remains pending."});layout.AddRow(_results);
        Content=new Scrollable{Content=layout};
    }
    private void Add(DynamicLayout layout,string text,Action action){var button=new Button{Text=text};button.Click+=(_,_)=>{try{action();}catch(Exception ex){_results.Text="CAD operation refused/failed: "+ex.Message;}};layout.AddRow(button);}
    protected override void RefreshDocument(RhinoDoc? document){}
}
