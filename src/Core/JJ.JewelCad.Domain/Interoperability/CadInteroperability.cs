namespace JJ.JewelCad.Domain.Interoperability;

public enum CadExchangeFormat { ThreeDm, Stl, Step, Iges, ThreeMf, Obj, Ply, Fbx }
public enum CadExchangeScope { Selection, CompleteDocument }
public enum CadLengthUnit { Millimeters, Centimeters, Meters, Inches }
public sealed record CadFormatCapability(CadExchangeFormat Format,string Extensions,string Adapter,string Limitation)
{
    // Source presence is never runtime read/write evidence.
    public bool RuntimeReadVerified=>false;
    public bool RuntimeWriteVerified=>false;
}
public static class CadCapabilityRegistry
{
    public static IReadOnlyList<CadFormatCapability> All{get;}=Array.AsReadOnly(new[]{
        new CadFormatCapability(CadExchangeFormat.ThreeDm,".3dm","Rhino File3dm inspection / native export", "Native geometry archive; metadata and parametric/plugin editability require separate verification. Import into live document not enabled by this adapter."),
        new CadFormatCapability(CadExchangeFormat.Stl,".stl","Phase39 bounded binary STL writer/parser", "Unitless triangle geometry; JJ mm header convention. No layers, materials, identities or parameters. Use manufacturing panel."),
        new CadFormatCapability(CadExchangeFormat.Step,".step;.stp","Existing Rhino exporter, installed translator dependent", "Brep exchange; no JJ parametric-history guarantee. No parser/round-trip verified in this workspace."),
        new CadFormatCapability(CadExchangeFormat.Iges,".iges;.igs","Existing Rhino exporter, installed translator dependent", "Surface/curve exchange may require joining; no solid or metadata guarantee. Not round-trip verified."),
        new CadFormatCapability(CadExchangeFormat.ThreeMf,".3mf","None verified", "No verified adapter or external dependency/license audit; disabled."),
        new CadFormatCapability(CadExchangeFormat.Obj,".obj","No verified Phase40 adapter", "Mesh exchange; companion material files/units require explicit handling. Disabled here."),
        new CadFormatCapability(CadExchangeFormat.Ply,".ply","No verified Phase40 adapter", "Mesh/point exchange, no parametric model preservation. Disabled here."),
        new CadFormatCapability(CadExchangeFormat.Fbx,".fbx","None verified", "Scene exchange and translator licensing/runtime availability unverified; disabled.")});
    public static CadExchangeFormat Detect(string path)
    {
        var extension=System.IO.Path.GetExtension(path).ToLowerInvariant();
        return All.FirstOrDefault(c=>c.Extensions.Split(';').Contains(extension))?.Format??throw new DomainValidationException("Unsupported CAD file extension.");
    }
}
public sealed class CadImportRequest
{
    public CadImportRequest(string path,CadExchangeFormat format,CadLengthUnit expectedUnits,bool approved)
    {if(!approved)throw new DomainValidationException("Explicit file-access approval required.");if(!Enum.IsDefined(typeof(CadLengthUnit),expectedUnits)||CadCapabilityRegistry.Detect(path)!=format)throw new DomainValidationException("Format/unit mismatch.");Path=System.IO.Path.GetFullPath(path);Format=format;ExpectedUnits=expectedUnits;}
    public string Path{get;}public CadExchangeFormat Format{get;}public CadLengthUnit ExpectedUnits{get;}
}
public sealed class CadExportRequest
{
    public CadExportRequest(string path,CadExchangeFormat format,CadExchangeScope scope,CadLengthUnit units,IEnumerable<Guid> ids,bool approved)
    {
        if(!approved)throw new DomainValidationException("Explicit export approval required.");
        if(!Enum.IsDefined(typeof(CadExchangeScope),scope)||!Enum.IsDefined(typeof(CadLengthUnit),units)||CadCapabilityRegistry.Detect(path)!=format)throw new DomainValidationException("Invalid scope/units/extension.");
        var targets=ids?.Take(1001).ToArray()??throw new DomainValidationException("Explicit targets required.");
        if(targets.Length>1000||targets.Any(i=>i==Guid.Empty)||targets.Distinct().Count()!=targets.Length||(scope==CadExchangeScope.Selection&&targets.Length==0)||(scope==CadExchangeScope.CompleteDocument&&targets.Length!=0))throw new DomainValidationException("Invalid scope/targets; bounded selection required.");
        Path=System.IO.Path.GetFullPath(path);Format=format;Scope=scope;Units=units;ObjectIds=Array.AsReadOnly(targets);
    }
    public string Path{get;}public CadExchangeFormat Format{get;}public CadExchangeScope Scope{get;}public CadLengthUnit Units{get;}public IReadOnlyList<Guid> ObjectIds{get;}
}
public static class CadUnitConversion
{
    private static double Millimeters(CadLengthUnit unit)=>unit switch{CadLengthUnit.Millimeters=>1,CadLengthUnit.Centimeters=>10,CadLengthUnit.Meters=>1000,CadLengthUnit.Inches=>25.4,_=>throw new DomainValidationException("Unknown units.")};
    public static double Factor(CadLengthUnit source,CadLengthUnit target)=>Millimeters(source)/Millimeters(target);
    public static double ConvertLength(double value,CadLengthUnit source,CadLengthUnit target)
    {var result=value*Factor(source,target);if(double.IsNaN(result)||double.IsInfinity(result))throw new DomainValidationException("Nonfinite/overflowing conversion.");return result;}
}
