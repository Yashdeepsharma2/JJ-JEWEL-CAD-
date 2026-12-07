namespace JJ.JewelCad.Domain;

public interface IParametricComponent : IJewelleryComponent
{
    public IReadOnlyDictionary<string, ParametricParameterValue> ParameterValues { get; }
    public string ParameterFingerprint { get; }
}
