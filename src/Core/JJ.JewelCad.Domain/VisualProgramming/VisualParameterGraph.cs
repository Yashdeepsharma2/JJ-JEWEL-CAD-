using System.Collections.ObjectModel;
namespace JJ.JewelCad.Domain.VisualProgramming;

public enum ParameterNodeOperation { Number,Length,Add,Subtract,Multiply,Divide,RadiusFromDiameter,DiameterFromRadius }
public sealed record ParameterGraphNode(Guid Id,string Name,ParameterNodeOperation Operation,double InputValue,LengthUnit Unit,Guid[] Inputs);
public sealed record ParameterNodeSignature(ParameterNodeOperation Operation,ParametricParameterKind Output,ParametricParameterKind[] Inputs);

/// <summary>Typed port compiler into existing ParametricDesignModel. No second evaluator or document executor.</summary>
public sealed class VisualParameterGraph
{
    private readonly ParameterGraphNode[] _nodes;
    private readonly ParametricDesignModel _model;
    public static IReadOnlyList<ParameterNodeSignature> Catalogue()=>Array.AsReadOnly(Enum.GetValues(typeof(ParameterNodeOperation)).Cast<ParameterNodeOperation>().Select(Signature).ToArray());
    public static ParameterNodeSignature Signature(ParameterNodeOperation operation)=>operation switch
    {
        ParameterNodeOperation.Number=>new(operation,ParametricParameterKind.Number,Array.Empty<ParametricParameterKind>()),
        ParameterNodeOperation.Length=>new(operation,ParametricParameterKind.Length,Array.Empty<ParametricParameterKind>()),
        ParameterNodeOperation.Add or ParameterNodeOperation.Subtract or ParameterNodeOperation.Multiply or ParameterNodeOperation.Divide=>new(operation,ParametricParameterKind.Number,new[]{ParametricParameterKind.Number,ParametricParameterKind.Number}),
        ParameterNodeOperation.RadiusFromDiameter or ParameterNodeOperation.DiameterFromRadius=>new(operation,ParametricParameterKind.Length,new[]{ParametricParameterKind.Length}),
        _=>throw new DomainValidationException("Unregistered parameter node.")
    };
    public static bool CanConnect(ParameterNodeOperation source,ParameterNodeOperation target,int inputPort)
    {
        var from=Signature(source);var to=Signature(target);
        return inputPort>=0&&inputPort<to.Inputs.Length&&to.Inputs[inputPort]==from.Output;
    }
    public VisualParameterGraph(Guid graphId,IEnumerable<ParameterGraphNode> nodes)
    {
        if(graphId==Guid.Empty)throw new DomainValidationException("Graph identity required.");
        var values=nodes?.Take(129).ToArray()??throw new ArgumentNullException(nameof(nodes));
        if(values.Length<1||values.Length>128||values.Any(n=>n is null||n.Id==Guid.Empty||(n.Name is null || string.IsNullOrWhiteSpace(n.Name))||n.Name.Length>100||n.Name.Any(char.IsControl)||n.Inputs is null||n.Inputs.Length>2||double.IsNaN(n.InputValue)||double.IsInfinity(n.InputValue)||!Enum.IsDefined(typeof(LengthUnit),n.Unit))||values.Select(n=>n.Id).Distinct().Count()!=values.Length)
            throw new DomainValidationException("Graph requires1–128unique bounded parameter nodes.");
        _nodes=values.Select(n=>n with{Inputs=(Guid[])n.Inputs.Clone()}).ToArray();
        var definitions=new List<ParametricParameterDefinition>();
        foreach(var n in _nodes)
        {
            var signature=Signature(n.Operation);
            if(n.Inputs.Length!=signature.Inputs.Length)throw new DomainValidationException("Missing/excess input port on node "+n.Name);
            for(var p=0;p<n.Inputs.Length;p++)
            {
                var source=_nodes.SingleOrDefault(other=>other.Id==n.Inputs[p])??throw new DomainValidationException("Missing source on node "+n.Name);
                if(!CanConnect(source.Operation,n.Operation,p))throw new DomainValidationException("Incompatible typed port on node "+n.Name);
            }
            // Existing model disallows duplicate dependency names; same-source multiport nodes remain unsupported.
            if(n.Inputs.Distinct().Count()!=n.Inputs.Length)throw new DomainValidationException("Repeated source on multiple ports unsupported; add a distinct input node.");
            var formula=n.Operation switch
            {
                ParameterNodeOperation.Add=>ParameterFormulaKind.Add,ParameterNodeOperation.Subtract=>ParameterFormulaKind.Subtract,
                ParameterNodeOperation.Multiply=>ParameterFormulaKind.Multiply,ParameterNodeOperation.Divide=>ParameterFormulaKind.Divide,
                ParameterNodeOperation.RadiusFromDiameter=>ParameterFormulaKind.RadiusFromDiameter,ParameterNodeOperation.DiameterFromRadius=>ParameterFormulaKind.DiameterFromRadius,
                _=>ParameterFormulaKind.None
            };
            var value=signature.Output==ParametricParameterKind.Length?ParametricParameterValue.FromLength(Length.From(formula==ParameterFormulaKind.None?n.InputValue:0,n.Unit)):ParametricParameterValue.FromNumber(formula==ParameterFormulaKind.None?n.InputValue:0);
            definitions.Add(new(n.Id.ToString("N"),signature.Output,value,dependencies:n.Inputs.Select(id=>id.ToString("N")).ToArray(),formula:formula));
        }
        _model=new ParametricDesignModel(graphId.ToString("N"),graphId.ToString("N"),1,definitions);
    }
    public IReadOnlyDictionary<Guid,ParametricParameterValue> Values=>new ReadOnlyDictionary<Guid,ParametricParameterValue>(_nodes.ToDictionary(n=>n.Id,n=>_model.GetValue(n.Id.ToString("N"))));
    public ParameterUpdateResult UpdateInput(Guid nodeId,double value,LengthUnit unit)
    {
        var n=_nodes.SingleOrDefault(n=>n.Id==nodeId)??throw new DomainValidationException("Unknown input node.");
        if(n.Operation is not ParameterNodeOperation.Number and not ParameterNodeOperation.Length)throw new DomainValidationException("Derived nodes cannot be edited directly.");
        if(!Enum.IsDefined(typeof(LengthUnit),unit))throw new DomainValidationException("Explicit supported unit required.");
        return _model.TrySetValue(nodeId.ToString("N"),n.Operation==ParameterNodeOperation.Length?ParametricParameterValue.FromLength(Length.From(value,unit)):ParametricParameterValue.FromNumber(value));
    }
}
