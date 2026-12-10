using JJ.JewelCad.Application.Cad;
namespace JJ.JewelCad.AI;

public sealed record CadCommandObject(Guid Id,string Kind,string Name,string Layer,bool Editable);
public sealed record CadCommandContext(string DocumentId,string Revision,string Units,double AbsoluteTolerance,CadCommandObject[] Selection);
public sealed record IntelligentCommandReview(bool CanReview,string[] Errors,string[] Warnings);

/// <summary>Deterministic preflight on locally captured context; never infers intent or executes commands.</summary>
public static class IntelligentCadCommandReview
{
    public static void ValidateContext(CadCommandContext context)
    {
        static bool Text(string? s,int n)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=n&&!s.Any(char.IsControl);
        if(context is null||!Text(context.DocumentId,100)||!Text(context.Revision,256)||!Text(context.Units,40)||!double.IsFinite(context.AbsoluteTolerance)||context.AbsoluteTolerance<=0||context.Selection is null||context.Selection.Length>64||
            context.Selection.Any(o=>o is null||o.Id==Guid.Empty||!Text(o.Kind,100)||o.Name is null||o.Name.Length>200||o.Layer is null||o.Layer.Length>200||o.Name.Any(char.IsControl)||o.Layer.Any(char.IsControl))||context.Selection.Select(o=>o.Id).Distinct().Count()!=context.Selection.Length)
            throw new ArgumentException("Invalid or oversized local command context; recapture a bounded selection.");
    }
    public static CadCommandContext Snapshot(CadCommandContext context)
    {
        ValidateContext(context);
        return context with { Selection = context.Selection.ToArray() };
    }

    public static bool Matches(CadCommandContext captured, CadCommandContext current)
    {
        ValidateContext(captured);
        ValidateContext(current);
        return captured.DocumentId == current.DocumentId && captured.Revision == current.Revision &&
            captured.Units == current.Units && captured.AbsoluteTolerance == current.AbsoluteTolerance &&
            captured.Selection.OrderBy(o => o.Id).SequenceEqual(current.Selection.OrderBy(o => o.Id));
    }

    public static IntelligentCommandReview Review(NativeToolProposal proposal,CadCommandContext captured,CadCommandContext current,bool targetConfirmed,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();ValidateContext(captured);ValidateContext(current);
        var errors=new List<string>();
        if(captured.DocumentId!=current.DocumentId||captured.Revision!=current.Revision||captured.Units!=current.Units||captured.AbsoluteTolerance!=current.AbsoluteTolerance)
            errors.Add("Document revision/units/tolerance changed; request a fresh proposal.");
        if(!captured.Selection.OrderBy(o=>o.Id).SequenceEqual(current.Selection.OrderBy(o=>o.Id)))errors.Add("Selection/object context changed; recapture targets explicitly.");
        if(captured.Units!="Millimeters")errors.Add("This native typed route requires explicit millimetres; document settings are never changed.");
        var parsed=NativeToolProposal.Parse(NativeToolProposal.Serialize(proposal));
        if(parsed.Unknowns.Length>0)errors.Add("Resolve missing inputs before local execution review.");
        var needsTarget=parsed.Tool is NativeProposalTool.ParameterEdit or NativeProposalTool.Pattern or NativeProposalTool.EngraveText or NativeProposalTool.EmbossText or NativeProposalTool.Material;
        if(needsTarget&&captured.Selection.Length==0)errors.Add("Operation requires explicitly identified local targets.");
        if(captured.Selection.Length>0&&!targetConfirmed)errors.Add("Confirm target IDs or explicitly confirm create-only intent; selection alone is not intent.");
        if(needsTarget&&captured.Selection.Any(o=>!o.Editable))errors.Add("Hidden/locked/reference target cannot be modified.");
        if(parsed.Tool==NativeProposalTool.ParameterEdit&&captured.Selection.Length!=1)errors.Add("One explicit scalar-edit target required.");
        token.ThrowIfCancellationRequested();
        return new(errors.Count==0,errors.ToArray(),new[]{"Local context only; no context is uploaded by this service.","Native adapter must still validate type, geometry, permissions, dimensions, preview and final approval. This preflight grants no execution permission.","No general surface/clearance, structural certification, dependency regeneration or geometric constraint-solver claim."});
    }
}
