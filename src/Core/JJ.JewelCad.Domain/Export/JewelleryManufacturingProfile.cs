namespace JJ.JewelCad.Domain.Export;

/// <summary>Explicit millimetre/STL preparation contract composed from the existing versioned process profile, not a manufacturing standard.</summary>
public sealed class JewelleryManufacturingProfile
{
    public JewelleryManufacturingProfile(string id,string name,int version,ManufacturingCategory process,string processSpecification,
        double? minimumWallMm,double? minimumFeatureMm,double? minimumClearanceMm,MeshPreparationSettings meshSettings)
    {
        if((processSpecification is null || string.IsNullOrWhiteSpace(processSpecification))||processSpecification.Length>1000)throw new DomainValidationException("Identify the user/process specification for these limits; no universal manufacturing numbers are supplied.");
        if(meshSettings is null)throw new DomainValidationException("Explicit mesh settings required.");
        Profile=ManufacturingProfile.Create(id,name,process,minimumWallMm.HasValue||minimumFeatureMm.HasValue||minimumClearanceMm.HasValue?ProfileProvenance.UserEntered:ProfileProvenance.Unspecified,sourceNote:processSpecification,
            minimumWallThicknessMm:minimumWallMm,minimumFeatureSizeMm:minimumFeatureMm,minimumClearanceMm:minimumClearanceMm,
            meshSettings:meshSettings,preferredFormatId:"stl",notes:"Millimetres. Limits user-supplied and unverified. File validity never certifies printability, casting, setting strength or wear.",version:version);
    }
    public ManufacturingProfile Profile{get;}
    public int SchemaVersion=>1;
    public string Units=>"mm";
    public string ExportFormat=>"binary-stl";
}
/// <summary>Triangle coordinates for bounded binary STL interchange in explicit mm; independent of Rhino and its exporters.</summary>
public sealed class ManufacturingTriangle
{
    private readonly double[] _coordinates;
    public ManufacturingTriangle(IEnumerable<double> coordinates)
    {
        var c=coordinates?.Take(10).ToArray()??throw new DomainValidationException("Nine triangle coordinates required.");
        if(c.Length!=9||c.Any(v=>!Guard.IsFiniteValue(v)||Math.Abs(v)>1_000_000))throw new DomainValidationException("Finite triangle coordinates within supported ±1M mm bounds required.");
        // Validate FLOAT32 representation, not just the higher-precision source: STL quantization may collapse small features.
        c=c.Select(v=>(double)(float)v).ToArray();
        var ux=c[3]-c[0];var uy=c[4]-c[1];var uz=c[5]-c[2];var vx=c[6]-c[0];var vy=c[7]-c[1];var vz=c[8]-c[2];
        var nx=uy*vz-uz*vy;var ny=uz*vx-ux*vz;var nz=ux*vy-uy*vx;var length=Math.Sqrt(nx*nx+ny*ny+nz*nz);
        if(!Guard.IsFiniteValue(length)||length<=0)throw new DomainValidationException("Degenerate/float-collapsed STL triangle; no silent repair or vertex movement.");
        _coordinates=c;NormalX=nx/length;NormalY=ny/length;NormalZ=nz/length;
    }
    public IReadOnlyList<double> Coordinates=>Array.AsReadOnly(_coordinates);
    public double NormalX{get;}public double NormalY{get;}public double NormalZ{get;}
}
