using System.Text.Json;
using Eto.Forms;
using Eto.Drawing;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.DesignExploration;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Commands;

public sealed class JJDesignExplorationCommand:Command
{
    public override string EnglishName=>"JJDESIGNEXPLORATION";
    protected override Result RunCommand(RhinoDoc doc,RunMode mode)=>Explore(doc);
    internal static Result Explore(RhinoDoc doc)
    {
        const string key="JJ.JewelCad.Smart.OriginalMotif.v1";
        try
        {
            var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc);
            var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
            if(revision is null||doc.ModelUnitSystem!=UnitSystem.Millimeters||selected.Length!=1)throw new ArgumentException("Select one origin-based managed motif in a millimetre document.");
            var source=selected[0];if(source.IsHidden||source.IsLocked||source.IsReference||source.Geometry is not Brep)throw new ArgumentException("Source is protected or unsupported.");
            var recipe=NativeToolProposal.Parse(source.Attributes.GetUserString(key)??throw new ArgumentException("Only managed OriginalMotif source is supported."));
            if(recipe.Tool!=NativeProposalTool.OriginalMotif||recipe.Unknowns.Length!=0)throw new ArgumentException("Unsupported/unresolved source recipe.");
            var original=recipe.Read<RadialMotifParameters>();
            using var baseline=RhinoTextGeometryEngine.ToSolidBrep(doc,OriginalDesignCompiler.Compile(original).Geometry)??throw new ArgumentException("Source baseline build failed.");
            if(!GeometryBase.GeometryEquals(baseline,source.Geometry))throw new ArgumentException("Source moved or manually changed; cannot infer original geometry.");
            var dna=MotifDesignExploration.Analyze(source.Id,revision,original);
            using var dialog=new Dialog<int>{Title="JJ — Design exploration / motif only",MinimumSize=new Size(650,450)};
            var layout=new DynamicLayout{Padding=new Padding(12),DefaultSpacing=new Size(8,8)};
            layout.AddRow(new TextArea{ReadOnly=true,Height=110,Text=JsonSerializer.Serialize(dna)});
            layout.AddRow(new Label{Text="Deterministic recipe exploration, NOT AI style recognition. Style is user-correctable metadata.\nProtected XY silhouette: only thickness changes. Enter 3 distinct thicknesses (mm),\nnone equal to the source. No automatic style dimensions or cultural assumptions.\nNew geometry remains at source/world origin and may overlap it. No side-by-side placement.\nOriginal is NEVER a replacement target; final preview/approval follows."});
            var styles=new DropDown();foreach(var style in Enum.GetNames<DesignStyleDescriptor>())styles.Items.Add(style);styles.SelectedIndex=0;layout.AddRow(styles);
            var fields=Enumerable.Range(0,3).Select(_=>new NumericStepper{MinValue=0.4,MaxValue=6,DecimalPlaces=3,Increment=0.1,Value=original.ThicknessMm}).ToArray();foreach(var f in fields)layout.AddRow(f);
            var error=new Label{Text=string.Empty};layout.AddRow(error);IReadOnlyList<MotifVariationProposal>? variants=null;
            for(var i=0;i<3;i++){var index=i;var choose=new Button{Text="Validate all / preview variation "+(i+1)};choose.Click+=(_,_)=>{try{variants=MotifDesignExploration.Propose(dna.CorrectStyle((DesignStyleDescriptor)styles.SelectedIndex),MotifEditField.Thickness,fields.Select(f=>f.Value).ToArray(),true);dialog.Close(index+1);}catch(ArgumentException ex){error.Text=ex.Message;}};layout.AddRow(choose);}
            var cancel=new Button{Text="Cancel"};cancel.Click+=(_,_)=>dialog.Close(0);dialog.AbortButton=cancel;layout.AddRow(cancel);dialog.Content=layout;
            var choice=dialog.ShowModal(RhinoEtoApp.MainWindow);if(choice==0||variants is null)return Result.Cancel;
            if(RhinoDoc.ActiveDoc?.RuntimeSerialNumber!=doc.RuntimeSerialNumber||JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)!=revision||doc.Objects.FindId(source.Id) is not {} live||live.IsLocked||live.IsHidden||live.IsReference||!GeometryBase.GeometryEquals(live.Geometry,baseline))throw new ArgumentException("Source/document changed; recapture.");
            var variant=variants[choice-1];var proposal=recipe.WithOriginalMotif(variant.Proposed);
            foreach (var existing in doc.Objects)
            {
                var receipt=existing.Attributes.GetUserString("JJ.JewelCad.Smart.DesignExploration.v1");
                if(receipt is null)continue;
                if(receipt.Length>16000)throw new ArgumentException("Existing exploration receipt exceeds bounds; inspect/repair metadata before retrying.");
                var prior=JsonSerializer.Deserialize<MotifVariationProposal>(receipt)??throw new ArgumentException("Unreadable variation provenance.");
                if(prior.SourceObjectId==source.Id&&prior.Proposed==variant.Proposed)
                    throw new ArgumentException("This source already has the same variation recipe. Select/edit that variation instead of generating a duplicate.");
            }

            using var draft=new NativePreparedGeometry{Recipe=NativeToolProposal.Serialize(proposal)};
            draft.Parts.Add(RhinoTextGeometryEngine.ToSolidBrep(doc,OriginalDesignCompiler.Compile(variant.Proposed).Geometry)??throw new ArgumentException("Variant could not become a solid."));
            draft.SmartMetadata[key]=draft.Recipe;
            draft.SmartMetadata["JJ.JewelCad.Smart.DesignDNA.v1"]=JsonSerializer.Serialize(dna.CorrectStyle(variant.Style));
            draft.SmartMetadata["JJ.JewelCad.Smart.DesignExploration.v1"]=JsonSerializer.Serialize(variant);
            return NativeFinishingReview.ReviewAndCommit(doc,draft,"Independent motif variation",revision,
                variant.Difference+"\nCreate NEW managed geometry at world origin. Original preserved; overlaps are possible. Not manufacturing certification.")?Result.Success:Result.Failure;
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or JsonException){RhinoApp.WriteLine("Exploration refused: "+ex.Message);return Result.Failure;}
    }
}
