using Eto.Forms;
using JJ.JewelCad.AI;
using JJ.JewelCad.Infrastructure.Configuration;
using Rhino;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal sealed class AnimationWorkshopControls : IDisposable
{
    private readonly Func<AiProviderEndpointOptions?> _provider;private readonly Func<string> _prompt;
    private readonly CheckBox _consent=new(){Text="Send ONLY my current text brief for a bounded camera-only plan; include explicit FPS and duration for animation suggestions. No geometry, object IDs or document data sent."};
    private readonly TextArea _status=new(){ReadOnly=true,Height=90,Wrap=true};
    private (uint Document,string Revision,Guid[] Selected,AnimationStudioSuggestion Proposal)? _proposal;
    private CancellationTokenSource? _request;private bool _disposed;
    internal AnimationWorkshopControls(DynamicLayout layout,Func<AiProviderEndpointOptions?> provider,Func<string> prompt)
    {
        _provider=provider;_prompt=prompt;
        var ask=new Button{Text="Suggest supported animation from text (AI, no document changes)"};ask.Click+=async(_,_)=>await Suggest();
        var adopt=new Button{Text="Load suggestion in Animation Studio controls — NOT apply"};adopt.Click+=(_,_)=>Adopt();
        var cancel=new Button{Text="Cancel/reject animation suggestion"};cancel.Click+=(_,_)=>{_request?.Cancel();_proposal=null;_consent.Checked=false;_status.Text="Suggestion rejected; document unchanged.";};
        _consent.CheckedChanged+=(_,_)=>{if(_consent.Checked!=true)_request?.Cancel();};
        layout.AddRow(new Label{Text="AI Animation — data-only suggestions, separate local approvals"});layout.AddRow(_consent);layout.AddRow(ask,cancel);layout.AddRow(_status);layout.AddRow(adopt);
    }
    private async Task Suggest()
    {
        if(_request is not null)return;_proposal=null;
        if(_consent.Checked!=true){_status.Text="Explicit text-only provider consent required.";return;}
        using var cts=new CancellationTokenSource();_request=cts;
        try
        {
            var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("No active document.");var provider=_provider()??throw new ArgumentException("Choose configured provider/model.");var prompt=_prompt();
            var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No revision service.");var selected=doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(id=>id).ToArray();
            if(selected.Length is <1 or >200)throw new ArgumentException("Select 1–200 jewellery objects locally before requesting suggestions.");
            var result=await JJJewelCadPlugin.Instance!.NativeAi.ProposeAnimationAsync(provider.Id,provider.Model,provider.Endpoint,prompt,true,cts.Token);cts.Token.ThrowIfCancellationRequested();if(_disposed)return;
            var current=_provider();if(current is null||current.Id!=provider.Id||current.Model!=provider.Model||current.Endpoint!=provider.Endpoint||_prompt()!=prompt||RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||!doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(id=>id).SequenceEqual(selected))throw new ArgumentException("Provider, brief, document or selection changed; suggestion discarded.");
            _proposal=(doc.RuntimeSerialNumber,revision,selected,result);
            _status.Text="UNVERIFIED AI SUGGESTION: camera sequence="+result.Kind+"; FPS="+result.FramesPerSecond+"; seconds="+result.DurationSeconds+". No project/geometry change, final-render or video. Review timing and selected targets in Animation Studio.";
        }
        catch(Exception ex){if(!_disposed){_proposal=null;_status.Text=ex is OperationCanceledException?"Animation suggestion cancelled.":"Suggestion refused/unavailable: "+ex.Message;}}
        finally{_request=null;if(!_disposed)_consent.Checked=false;}
    }
    private void Adopt()
    {
        if(_request is not null||_proposal is not { } p)return;
        var doc=RhinoDoc.ActiveDoc;if(doc is null||doc.RuntimeSerialNumber!=p.Document||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=p.Revision||!doc.Objects.GetSelectedObjects(false,false).Select(o=>o.Id).OrderBy(id=>id).SequenceEqual(p.Selected))
        {_proposal=null;_status.Text="Stale suggestion rejected. No change.";return;}
        JewelleryAnimationPanel.PresentSuggestion(doc,p.Revision,p.Selected,p.Proposal);_proposal=null;_status.Text="Configuration sent to Animation Studio controls only; explicit local review required for each actual operation.";
    }
    public void Dispose(){_disposed=true;_request?.Cancel();_proposal=null;}
}
