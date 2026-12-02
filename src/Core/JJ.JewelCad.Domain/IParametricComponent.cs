namespace JJ.JewelCad.Domain;

public interface IParametricComponent : IJewelleryComponent
{
    IReadOnlyDictionary<string, ParametricParameterValue> ParameterValues { get; }
    string ParameterFingerprint { get; }
}
