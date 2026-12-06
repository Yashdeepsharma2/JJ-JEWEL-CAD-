using System.Globalization;
using System.Text.Json;
using Eto.Forms;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Serialization;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal sealed record ScopedDesignCapture(JewelleryEditingContext Context,string Recipe,NativeToolProposal? Motif,SmartComponentConfiguration? Smart,string ProviderContext);

/// <summary>Single-component boundary. Unsupported general assemblies remain on their separate reviewed ring path.</summary>
internal static class ScopedDesignEditingHost
{
    internal static ScopedDesignCapture Capture(RhinoDoc doc,bool entireDesign)
    {
        if(doc.ModelUnitSystem!=UnitSystem.Millimeters)throw new ArgumentException("Editing requires an explicit millimetre document.");
        var selected=doc.Objects.GetSelectedObjects(false,false).Take(2).ToArray();
        if(selected.Length!=1)throw new ArgumentException("Select exactly one managed editable component; ambiguous/multiple selection refused.");
        var target=selected[0];if(target.IsLocked||target.IsHidden||target.IsReference)throw new ArgumentException("Target is not editable.");
        var objects=doc.Objects.Take(4098).ToArray();if(objects.Length>4097)throw new ArgumentException("Scoped context exceeds4096 unrelated objects; no partial inventory is trusted.");
        var component=target.Attributes.GetUserString("JJ.JewelCad.ComponentId");var design=target.Attributes.GetUserString("JJ.JewelCad.DesignId");
        if(string.IsNullOrWhiteSpace(component)||string.IsNullOrWhiteSpace(design)||objects.Count(o=>o.Attributes.GetUserString("JJ.JewelCad.ComponentId")==component)!=1)throw new ArgumentException("Missing/ambiguous stable component identity.");
        if(objects.Count(o=>o.Attributes.GetUserString("JJ.JewelCad.DesignId")==design)!=1)throw new ArgumentException(entireDesign?"Whole-design scalar editing is unavailable for multi-component assemblies; use existing ring scoped review.":"Assembly member requires dependency-aware scoped ring/assembly review; no disconnected scalar overwrite.");
        if(target.Attributes.GetUserString(SmartComponentHost.Key)is not null&&target.Attributes.GetUserString("JJ.JewelCad.Smart.OriginalMotif.v1")is not null)throw new ArgumentException("Conflicting generator metadata; deliberate recovery required.");
        NativeToolProposal? motif=null;SmartComponentConfiguration? smart=null;string recipe,category;Dictionary<string,double> values;var dependencies=new List<Guid>();object schema;
        if(target.Attributes.GetUserString(SmartComponentHost.Key) is { } json)
        {
            smart=SmartComponentJson.Parse(json,SmartComponentHost.Catalogue);var definition=smart.Validate(SmartComponentHost.Catalogue);recipe=json;
            category="Smart/"+definition.ComponentId+"@"+definition.Version;
            values=smart.Values.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
            dependencies.AddRange(smart.Dependencies);
            foreach(var obj in objects.Where(o=>o.Id!=target.Id&&o.Attributes.GetUserString(SmartComponentHost.Key)is not null))
            {var other=SmartComponentHost.Read(obj);if(other.Dependencies.Contains(smart.InstanceId))dependencies.Add(other.InstanceId);}
            schema=definition.ParameterSchema.Select(p=>new{name=p.Name,unit=p.Kind==ParametricParameterKind.Length?"mm":"number",minimum=p.Minimum?.Number,maximum=p.Maximum?.Number}).ToArray();
        }
        else
        {
            recipe=target.Attributes.GetUserString("JJ.JewelCad.Smart.OriginalMotif.v1")??throw new ArgumentException("No supported managed recipe. Arbitrary Rhino geometry is not reverse-engineered or overwritten.");
            motif=NativeToolProposal.Parse(recipe);if(motif.Tool!=NativeProposalTool.OriginalMotif)throw new ArgumentException("Unsupported generator.");
            var p=motif.Read<RadialMotifParameters>();p.Validate();category="OriginalMotif";
            values=new(StringComparer.Ordinal){{"radiusMm",p.RadiusMm},{"bandWidthMm",p.BandWidthMm},{"thicknessMm",p.ThicknessMm},{"waveAmplitudeMm",p.WaveAmplitudeMm}};
            schema=new[]{new{name="radiusMm",unit="mm",minimum=3d,maximum=40d},new{name="bandWidthMm",unit="mm",minimum=0.5,maximum=8d},new{name="thicknessMm",unit="mm",minimum=0.4,maximum=6d},new{name="waveAmplitudeMm",unit="mm",minimum=0d,maximum=p.RadiusMm*0.25}};
        }
        var revision=JJJewelCadPlugin.Instance?.WorkspaceRevision(doc)??throw new ArgumentException("No active revision.");
        var context=new JewelleryEditingContext(doc.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture),revision,target.Id,component,category,values,objects.Where(o=>o.Id!=target.Id).Select(o=>o.Id),dependencies.Distinct());
        if(context.Dependencies.Count>0)throw new ArgumentException("Connected/dependent instances require an assembly edit planner; no scalar relationship repair is available.");
        var providerContext=JsonSerializer.Serialize(new {category,parameters=values,editableSchema=schema,scope="One selected managed component only. ParameterEdit response ONLY. No IDs, document data, geometry or unrelated components supplied. Use explicit values in supplied units; ambiguous requests require unknowns."});
        return new(context,recipe,motif,smart,providerContext);
    }
    private static NativeToolProposal MotifProposal(ScopedDesignCapture captured,JewelleryDesignModificationPlan plan)
    {
        var before=captured.Motif!.Read<RadialMotifParameters>();var v=plan.ProposedValues;
        return captured.Motif.WithOriginalMotif(before with{RadiusMm=v["radiusMm"],BandWidthMm=v["bandWidthMm"],ThicknessMm=v["thicknessMm"],WaveAmplitudeMm=v["waveAmplitudeMm"]});
    }
    internal static NativePreparedGeometry PrepareOptimizationGeometry(RhinoDoc doc,ScopedDesignCapture capture,string parameter,double value)
    {
        var values=capture.Context.Values.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        if(!values.ContainsKey(parameter))throw new ArgumentException("Unknown optimization parameter.");values[parameter]=value;
        if(capture.Smart is { } smart)return SmartComponentHost.Prepare(doc,smart with{Values=values});
        var p=capture.Motif!.Read<RadialMotifParameters>();
        var proposed=p with{RadiusMm=values["radiusMm"],BandWidthMm=values["bandWidthMm"],ThicknessMm=values["thicknessMm"],WaveAmplitudeMm=values["waveAmplitudeMm"]};
        var brep=RhinoTextGeometryEngine.ToSolidBrep(doc,OriginalDesignCompiler.Compile(proposed).Geometry)??throw new ArgumentException("Optimization recipe could not prepare a Rhino solid.");
        var draft=new NativePreparedGeometry();draft.Parts.Add(brep);return draft;
    }
    internal static void ValidateGeometryRecipe(ScopedDesignCapture capture,JewelleryDesignModificationPlan plan)
    {
        if(capture.Smart is { } smart)(smart with{Values=plan.ProposedValues.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)}).Validate(SmartComponentHost.Catalogue);
        else _=OriginalDesignCompiler.Compile(MotifProposal(capture,plan).Read<RadialMotifParameters>());
    }
    internal static Result Review(RhinoDoc doc,ScopedDesignCapture capture,JewelleryDesignModificationPlan plan)
    {
        var current=Capture(doc,false);plan.ValidateContext(current.Context,true); // context/unknown checks only; actual approval follows below
        if(current.Recipe!=capture.Recipe)throw new ArgumentException("Managed recipe changed; refresh context.");
        ValidateGeometryRecipe(capture,plan);
        using var review=new Dialog<bool>{Title="JJ — scoped modification plan"};var layout=NativePatternConnectorTools.Layout();
        var before=plan.Context.Values[plan.Edit.ParameterName];var after=plan.ProposedValues[plan.Edit.ParameterName];
        layout.AddRow(new TextArea{ReadOnly=true,Height=260,Wrap=true,Text="Plan schema1 / "+plan.PlanId+"\nTarget Rhino object: "+plan.Context.ObjectId+"\nComponent: "+plan.Context.ComponentId+"\nRevision: "+plan.Context.Revision+"\nOperation: "+plan.Operation+"\n"+plan.Edit.ParameterName+": "+before.ToString(CultureInfo.InvariantCulture)+" -> "+after.ToString(CultureInfo.InvariantCulture)+"\nAffected: exactly1 component. Unaffected objects: "+plan.Context.Unaffected.Count+"\n"+string.Join("\n",plan.Assumptions)+"\n"+plan.RecoveryWarning+"\nFinal actual Rhino geometry preview/approval follows. No exact reference-image match claimed."});
        var checkedNotes=new CheckBox{Text="I reviewed target, scope, dimensions and all assumptions"};var apply=new Button{Text="Review actual scoped geometry",Enabled=false};checkedNotes.CheckedChanged+=(_,_)=>apply.Enabled=checkedNotes.Checked==true;
        var cancel=new Button{Text="Reject plan"};cancel.Click+=(_,_)=>review.Close(false);review.AbortButton=cancel;apply.Click+=(_,_)=>review.Close(true);layout.AddRow(checkedNotes);layout.AddRow(cancel,apply);review.Content=layout;
        if(!review.ShowModal(RhinoEtoApp.MainWindow))return Result.Cancel;
        current=Capture(doc,false);plan.ValidateContext(current.Context,true);if(current.Recipe!=capture.Recipe)throw new ArgumentException("Baseline recipe changed during review.");
        var receipt=JsonSerializer.Serialize(new{schemaVersion=1,planId=plan.PlanId,objectId=plan.Context.ObjectId,componentId=plan.Context.ComponentId,revision=plan.Context.Revision,operation=plan.Operation,parameter=plan.Edit.ParameterName,before,after,assumptions=plan.Assumptions,unaffectedCount=plan.Context.Unaffected.Count,utc=DateTimeOffset.UtcNow,recovery="Checked host undo/replace source; not runtime verified"});
        if(capture.Smart is { } smart)return SmartComponentHost.Execute(doc,smart with{Values=plan.ProposedValues.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)},plan.Context.Revision,plan.Context.ObjectId,receipt);
        return OriginalMotifHost.Review(doc,MotifProposal(capture,plan),plan.Context.Revision,new[]{plan.Context.ObjectId},receipt);
    }
}
