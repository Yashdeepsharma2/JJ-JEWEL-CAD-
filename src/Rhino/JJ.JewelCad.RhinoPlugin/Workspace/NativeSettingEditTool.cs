using System.Globalization;
using System.Security.Cryptography;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Direct family-preserving persisted setting edit, using the same capture/prepare/executor as optimization.</summary>
internal static class NativeSettingEditTool
{
    internal static void Run(RhinoDoc doc)
    {
        var capture=SettingOptimizationHost.Capture(doc);
        using var dialog=new Dialog<bool>{Title="JJ — explicit persisted setting edit"};var layout=NativePatternConnectorTools.Layout();var input=new TextArea{Height=140};var error=new Label{Text=""};
        layout.AddRow(new Label{Text="One field=value per line, at most six; no sample lists. Prong: diameterMm,baseDiameterMm,heightMm,angleDegrees,tipLengthMm. Bezel: wallMm,heightMm,rimMm,clearanceMm. Channel: wallMm,heightMm,floorMm,spacingMm. Pavé: spacingMm,rowSpacingMm,beadMm,rotationDegrees. Counts/style/stone/seat/features fixed. No engineering certification."});
        layout.AddRow(new TextArea{ReadOnly=true,Height=140,Text=SettingPersistence.Serialize(capture.Definition)});layout.AddRow(input);layout.AddRow(error);
        SettingDefinition? candidate=null;var build=new Button{Text="Validate changes & build actual preview"};var cancel=new Button{Text="Cancel"};
        build.Click+=(_,_)=>{try{candidate=SettingParameterEdit.Apply(capture.Definition,input.Text);dialog.Close(true);}catch(ArgumentException ex){error.Text=ex.Message;}};cancel.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=cancel;layout.AddRow(cancel,build);dialog.Content=layout;
        if(!dialog.ShowModal(RhinoEtoApp.MainWindow)||candidate is null)return;
        Check();using(var draft=SettingOptimizationHost.Prepare(doc,candidate))
            if(!NativeHostPreviewApproval.Review(doc,draft.Parts,"Direct setting edit",draft.Recipe+"\nStone snapshot/count/style/seat/features fixed; new part object IDs may replace old part IDs. Setting/design/component IDs retained. No independent prong manipulation or global fit guarantee."))return;
        Check();var fresh=SettingOptimizationHost.Capture(doc);
        if(SettingPersistence.Serialize(fresh.Definition)!=SettingPersistence.Serialize(capture.Definition))throw new DomainValidationException("Persisted setting baseline changed; recapture.");
        var request=new RhinoSettingRequest(RhinoSettingOperationKind.RegenerateSetting,doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),capture.DesignId,capture.ComponentId,capture.SettingId,Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),SettingContractMapper.ToContract(candidate));
        var envelope=new IpcEnvelope<RhinoToolRequest>(Guid.NewGuid().ToString("D"),Guid.NewGuid().ToString("D"),RhinoIpcOperations.SettingOperationExecute,capture.Revision,DateTimeOffset.UtcNow.AddMinutes(1),new RhinoToolRequest(setting:request));
        var result=JJJewelCadPlugin.Instance!.ExecuteNativeSetting(doc,envelope,CancellationToken.None);
        RhinoApp.WriteLine(result.Succeeded?"Setting executor reports regeneration; inspect actual parts and stone links, then test Undo/Redo.":"Setting edit not confirmed: "+result.FailureCode+"; "+string.Join("; ",result.Errors)+". Inspect document before retry.");
        void Check(){if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=capture.Document||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=capture.Revision)throw new DomainValidationException("Stale setting edit; recapture.");}
    }
}
