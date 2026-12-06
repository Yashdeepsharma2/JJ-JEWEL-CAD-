using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.AI;
using JJ.JewelCad.Infrastructure.Configuration;
using Rhino.UI;
using Rhino;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Memory-only bounded reference management. No originals, filenames or temp uploads persisted.</summary>
internal sealed class VisionWorkshopControls : IDisposable
{
    private readonly List<(JewelleryVisionReference Reference,Bitmap Preview)> _images=new();
    private readonly ListBox _list=new(){Height=70};private readonly ImageView _preview=new(){Height=120};
    private readonly DropDown _view=new();private readonly CheckBox _consent=new(){Text="Send these reference images and prompt to selected provider for approximate analysis. No document geometry sent."};
    private readonly TextArea _measurements=new(){Height=60,Wrap=true};
    private readonly TextArea _analysis=new(){ReadOnly=true,Height=140,Wrap=true};
    private readonly Label _status=new(){Text="PNG/JPEG only;3 views max,2MB each/4MB total,4096px/side and8MP. No exact scale inferred. WebP unavailable. Drop local PNG/JPEG files on the preview."};
    private readonly Func<AiProviderEndpointOptions?> _provider;private readonly Func<string> _prompt;
    private readonly Action<NativeToolProposal,uint,string> _adopt;
    private uint _document;private string? _revision;private readonly Action _invalidate;
    private CancellationTokenSource? _request;private JewelleryVisionAnalysis? _candidate;private bool _disposed;
    internal VisionWorkshopControls(DynamicLayout layout,Func<AiProviderEndpointOptions?> provider,Func<string> prompt,Action<NativeToolProposal,uint,string> adopt,Action invalidate)
    {
        _provider=provider;_prompt=prompt;_adopt=adopt;_invalidate=invalidate;
        foreach(var v in Enum.GetNames<JewelleryReferenceView>())_view.Items.Add(v);_view.SelectedIndex=0;
        var add=new Button{Text="Add jewellery image / reference view…"};add.Click+=(_,_)=>Add();
        var remove=new Button{Text="Remove selected image"};remove.Click+=(_,_)=>Remove();
        var analyze=new Button{Text="Analyze references (vision provider only)"};analyze.Click+=async(_,_)=>await Analyze();
        var configure=new Button{Text="Configure documented vision capability…"};configure.Click+=async(_,_)=>await Configure();
        var review=new Button{Text="Correct dimensions / review reconstruction candidate…"};review.Click+=(_,_)=>Correct();
        var cancel=new Button{Text="Cancel image analysis"};cancel.Click+=(_,_)=>_request?.Cancel();
        _measurements.TextChanged+=(_,_)=>Changed();
        _list.SelectedIndexChanged+=(_,_)=>_preview.Image=_list.SelectedIndex>=0&&_list.SelectedIndex<_images.Count?_images[_list.SelectedIndex].Preview:null;
        _preview.AllowDrop=true;
        _preview.DragEnter+=(_,e)=>{e.Effects=e.Data.ContainsUris&&e.Data.Uris.Length is >0 and <=3&&e.Data.Uris.All(u=>u.IsFile&&!u.IsUnc)?DragEffects.Copy:DragEffects.None;};
        _preview.DragDrop+=(_,e)=>{
            e.Effects=DragEffects.None;
            if(!e.Data.ContainsUris)return;
            var uris=e.Data.Uris;
            if(uris.Length is <1 or >3||uris.Any(u=>!u.IsFile||u.IsUnc)||_images.Count+uris.Length>3){_status.Text="Only1–3 local image files may be dropped within the3-view limit; remote URLs/network paths refused.";return;}
            foreach(var uri in uris)AddPath(uri.LocalPath);
        };
        layout.AddRow(new Label{Text="Reference images — approximate reconstruction, never certified dimensions"});layout.AddRow(_view,add);layout.AddRow(_list);layout.AddRow(remove);layout.AddRow(_preview);layout.AddRow(new Label{Text="Manually measured dimensions / scale reference (specify mm and which view; not independently verified)"});layout.AddRow(_measurements);layout.AddRow(_consent);layout.AddRow(configure);layout.AddRow(analyze,cancel);layout.AddRow(_status);layout.AddRow(_analysis);layout.AddRow(review);
    }
    private void Changed(){_request?.Cancel();_candidate=null;_consent.Checked=false;_analysis.Text=string.Empty;_invalidate();}
    private void Add()
    {
        if(_images.Count>=3){_status.Text="Remove a view before adding another (maximum3).";return;}
        using var picker=new OpenFileDialog();picker.Filters.Add(new FileFilter("Reference PNG/JPEG",".png",".jpg",".jpeg"));
        if(picker.ShowDialog(RhinoEtoApp.MainWindow)!=DialogResult.Ok)return;
        AddPath(picker.FileName);
    }
    private void AddPath(string path)
    {
        if(_images.Count>=3){_status.Text="Maximum3 reference views.";return;}
        Bitmap? decoded=null;
        try
        {
            if(Path.GetFullPath(path).StartsWith(@"\\",StringComparison.Ordinal))throw new ArgumentException("Network image paths are not accepted.");
            using var file=File.OpenRead(path);if(file.Length>2*1024*1024)throw new ArgumentException("Image exceeds2MB.");
            var bytes=new byte[checked((int)file.Length)];file.ReadExactly(bytes);
            var size=JewelleryImageHeader.Inspect(bytes,Path.GetExtension(path));
            using var input=new MemoryStream(bytes,false);decoded=new Bitmap(input);
            if(decoded.Width!=size.Width||decoded.Height!=size.Height)throw new ArgumentException("Decoder/header dimension mismatch.");
            // Copy pixels to a fresh bitmap so filename/EXIF/GPS metadata is not carried into requests.
            var clean=new Bitmap(decoded.Width,decoded.Height,PixelFormat.Format32bppRgba);
            try{using var graphics=new Graphics(clean);graphics.DrawImage(decoded,0,0);}
            catch{clean.Dispose();throw;}
            decoded.Dispose();decoded=clean;
            using var output=new MemoryStream();decoded.Save(output,ImageFormat.Png);
            var reference=new JewelleryVisionReference("view-"+Guid.NewGuid().ToString("N"),(JewelleryReferenceView)_view.SelectedIndex,output.ToArray());
            JewelleryVisionJson.ValidateReferences(_images.Select(x=>x.Reference).Append(reference).ToArray());
            Changed();_images.Add((reference,decoded));decoded=null;_list.Items.Add(reference.Id+" "+reference.View+" "+reference.Width+"x"+reference.Height);_list.SelectedIndex=_images.Count-1;
            _status.Text="Reference stored only in memory. View labels describe user input, not verified camera orientation.";
        }
        catch(Exception ex)when(ex is ArgumentException or IOException or InvalidOperationException or OverflowException or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException){_status.Text="Image refused: "+ex.Message;}
        finally{decoded?.Dispose();}
    }
    private void Remove()
    {var index=_list.SelectedIndex;if(index<0||index>=_images.Count)return;Changed();_preview.Image=null;var old=_images[index];_images.RemoveAt(index);_list.Items.RemoveAt(index);old.Preview.Dispose();}
    private async Task Configure()
    {
        var p=_provider();if(p is null){_status.Text="Configure/select a text provider first. Vision is OFF by default.";return;}
        using var dialog=new Dialog<bool>{Title="JJ — operator-reviewed vision capability"};var url=new TextBox{Text=p.VisionDocumentationUrl};var verified=new CheckBox{Text="I checked provider documentation for this EXACT endpoint/model: OpenAI-compatible inline image_url input is supported. This is not a live connection test."};
        var apply=new Button{Text="Save capability",Enabled=false};verified.CheckedChanged+=(_,_)=>apply.Enabled=verified.Checked==true;apply.Click+=(_,_)=>dialog.Close(true);var cancel=new Button{Text="Cancel"};cancel.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=cancel;
        var layout=new DynamicLayout();layout.AddRow(new Label{Text=p.Model+" at "+p.Endpoint});layout.AddRow(url);layout.AddRow(verified);layout.AddRow(cancel,apply);dialog.Content=layout;
        if(!dialog.ShowModal(RhinoEtoApp.MainWindow))return;
        try{await JJJewelCadPlugin.Instance!.NativeAi.ConfigureVisionAsync(p.Id,p.Model,p.Endpoint,url.Text??string.Empty,true,CancellationToken.None);_status.Text="Operator declaration saved, NOT independently verified or live tested. Re-select/reload provider configuration before analysis.";}
        catch(Exception ex)when(ex is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException or PlatformNotSupportedException){_status.Text="Capability save refused: "+ex.Message;}
    }
    private async Task Analyze()
    {
        if(_request is not null)return;
        if(_consent.Checked!=true){_status.Text="Explicit image+prompt consent required.";return;}
        var p=_provider();if(p is null){_status.Text="Select configured provider/model.";return;}
        using var request=new CancellationTokenSource();_request=request;_candidate=null;_invalidate();
        try
        {
            var doc=RhinoDoc.ActiveDoc??throw new ArgumentException("Open a millimetre Rhino document first.");
            if(doc.ModelUnitSystem!=UnitSystem.Millimeters||doc.Objects.GetSelectedObjects(false,false).Any())throw new ArgumentException("Image reconstruction is create-only: use a millimetre document and clear selection.");
            _document=doc.RuntimeSerialNumber;_revision=JJJewelCadPlugin.Instance!.WorkspaceRevision(doc)??throw new ArgumentException("Missing document revision.");
            var images=_images.Select(x=>x.Reference).ToArray();JewelleryVisionJson.ValidateReferences(images);
            var result=await JJJewelCadPlugin.Instance!.NativeAi.AnalyzeImagesAsync(p.Id,p.Model,p.Endpoint,_prompt()+"\nUSER-SUPPLIED MEASUREMENTS / SCALE (not visually verified):\n"+_measurements.Text,images,true,request.Token);
            request.Token.ThrowIfCancellationRequested();if(_disposed)return;
            _candidate=result;_analysis.Text="VISIBLE\n"+string.Join("\n",result.VisibleFeatures)+"\nESTIMATED\n"+string.Join("\n",result.EstimatedFeatures)+"\nHIDDEN/UNKNOWN\n"+string.Join("\n",result.HiddenOrUnknown)+"\nQUESTIONS\n"+string.Join("\n",result.Questions)+"\nUNSUPPORTED\n"+string.Join("\n",result.UnsupportedFeatures);
            _status.Text="Analysis only. No CAD created. Correct every critical dimension before adopting candidate; final actual-geometry approval still required.";
        }
        catch(OperationCanceledException){if(!_disposed)_status.Text="Vision request cancelled/timed out; no geometry created.";}
        catch(Exception){if(!_disposed)_status.Text="Vision provider/capability/image/response failure. No automatic retry and no geometry created.";}
        finally{_request=null;if(!_disposed)_consent.Checked=false;}
    }
    private void Correct()
    {
        var candidate=_candidate;if(candidate is null){_status.Text="Analyze references first.";return;}
        using var dialog=new Dialog<bool>{Title="JJ — dimension correction, NOT geometry approval"};
        var json=new TextArea{Text=NativeToolProposal.Serialize(candidate.Proposal),Height=330,Width=550,Wrap=true};
        var confirmed=new CheckBox{Text="I reviewed/corrected EVERY critical dimension using supplied measurements. The photo is not an exact scale. Final native geometry review is still required."};
        var note=new Label{Text="Correct typed parameters and resolve unknowns. Unsupported capabilities cannot be erased to bypass validation; requests needing them must be redesigned."};
        NativeToolProposal? approved=null;var apply=new Button{Text="Adopt corrected proposal (no CAD mutation)",Enabled=false};confirmed.CheckedChanged+=(_,_)=>apply.Enabled=confirmed.Checked==true;
        apply.Click+=(_,_)=>{try{if(candidate.UnsupportedFeatures.Length>0||candidate.Questions.Length>0||candidate.HiddenOrUnknown.Length>0)throw new ArgumentException("Unresolved analysis questions/hidden construction/unsupported features block reconstruction in this bounded workflow. Supply additional measurements/views and reanalyze.");var parsed=NativeToolProposal.Parse(json.Text??string.Empty);if(parsed.Tool!=candidate.Proposal.Tool||parsed.Unknowns.Length>0)throw new ArgumentException("Same supported tool and resolved dimensions required.");var assumptions=parsed.Assumptions.Concat(new[]{"Approximate image-guided reconstruction; dimensional review is user-confirmed, not independent measurement verification."}).Distinct().ToArray();if(assumptions.Length>40)throw new ArgumentException("Too many assumptions; none will be silently discarded.");approved=NativeToolProposal.Parse(NativeToolProposal.Serialize(parsed with{Assumptions=assumptions}));dialog.Close(true);}catch(Exception ex)when(ex is ArgumentException or System.Text.Json.JsonException){note.Text="Correction refused: "+ex.Message;}};
        var cancel=new Button{Text="Cancel"};cancel.Click+=(_,_)=>dialog.Close(false);dialog.AbortButton=cancel;var layout=new DynamicLayout();layout.AddRow(note);layout.AddRow(json);layout.AddRow(confirmed);layout.AddRow(cancel,apply);dialog.Content=layout;
        if(dialog.ShowModal(RhinoEtoApp.MainWindow)&&approved is not null)
        {
            var doc=RhinoDoc.ActiveDoc;
            if(doc is null||doc.RuntimeSerialNumber!=_document||_revision is null||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=_revision||doc.Objects.GetSelectedObjects(false,false).Any())
            {_status.Text="Document/revision/selection changed; reanalyze and re-review. Nothing adopted.";return;}
            _adopt(approved,_document,_revision);
        }
    }
    internal IReadOnlyList<JewelleryVisionReference> SnapshotReferences()=>_images.Select(i=>i.Reference).ToArray();
    public void Dispose(){_disposed=true;_request?.Cancel();_preview.Image=null;foreach(var image in _images)image.Preview.Dispose();_images.Clear();}
}
