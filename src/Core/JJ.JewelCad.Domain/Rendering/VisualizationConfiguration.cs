using JJ.JewelCad.Domain.Materials;
namespace JJ.JewelCad.Domain.Rendering;

/// <summary>Data-only visualization intent. No paths, engine scripts or implicit mutation authority.</summary>
public sealed class VisualizationConfiguration
{
    public VisualizationConfiguration(string? appearanceId,int? appearanceVersion,string? rigId,string? cameraId)
    {
        if(appearanceId is null&&rigId is null&&cameraId is null)throw new DomainValidationException("At least one explicit visualization operation required.");
        if((appearanceId is null)!=(!appearanceVersion.HasValue))throw new DomainValidationException("Appearance identity requires its exact version.");
        if(appearanceId is not null&&!MaterialAppearanceCatalogue.CreateDefault().EveryVersion().Any(a=>a.Id==appearanceId&&a.Version==appearanceVersion))throw new DomainValidationException("Unknown exact material appearance/version.");
        if(rigId is not null&&StudioPresets.RigById(rigId) is null)throw new DomainValidationException("Unknown studio rig.");
        if(cameraId is not null&&CameraCompositions.ById(cameraId) is null)throw new DomainValidationException("Unknown camera composition.");
        AppearanceId=appearanceId;AppearanceVersion=appearanceVersion;RigId=rigId;CameraId=cameraId;
    }
    public string? AppearanceId{get;} public int? AppearanceVersion{get;} public string? RigId{get;} public string? CameraId{get;}
    public const string Limitations="Legacy Rhino material/display mapping only; not verified PBR, dispersion, caustics, BRDF, HDR installation, depth of field or final-engine rendering. Viewport capture is not final rendering. Artistic appearances do not establish physical alloy or finished weight.";
}
