namespace JJ.JewelCad.Domain.RingStudio;

/// <summary>User-supplied discrete standard table. No invented international equivalence or extrapolation.</summary>
public sealed class RingSizeStandard
{
    private readonly IReadOnlyDictionary<string,double> _diameters;
    public RingSizeStandard(string id,string source,IReadOnlyDictionary<string,double> diametersMillimeters)
    {
        if((id is null || string.IsNullOrWhiteSpace(id))||id.Length>100||id.Any(char.IsControl)||(source is null || string.IsNullOrWhiteSpace(source))||source.Length>500||source.Any(char.IsControl))
            throw new DomainValidationException("Standard identity and provenance required.");
        if(diametersMillimeters is null||diametersMillimeters.Count==0||diametersMillimeters.Count>500||
            diametersMillimeters.Any(p=>(p.Key is null || string.IsNullOrWhiteSpace(p.Key))||p.Key.Length>40||p.Key.Any(char.IsControl)||double.IsNaN(p.Value)||double.IsInfinity(p.Value)||p.Value<10||p.Value>45))
            throw new DomainValidationException("Standard needs bounded size labels with diameters in [10,45] mm.");
        Id=id;Source=source;_diameters=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(diametersMillimeters.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal));
    }
    public string Id{get;}public string Source{get;}
    public IReadOnlyList<string> SizeLabels => Array.AsReadOnly(_diameters.Keys.OrderBy(label => label, StringComparer.Ordinal).ToArray());
    public Length Diameter(string sizeLabel)=>sizeLabel is not null&&_diameters.TryGetValue(sizeLabel,out var d)?Length.From(d,LengthUnit.Millimeters):throw new DomainValidationException("Size label absent from selected standard. Supply an explicit manual diameter instead.");
    public Length Circumference(string sizeLabel)=>RingSize.InnerCircumference(Diameter(sizeLabel));
}
