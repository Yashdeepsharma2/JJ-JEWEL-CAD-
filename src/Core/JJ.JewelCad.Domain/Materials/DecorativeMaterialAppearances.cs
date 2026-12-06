namespace JJ.JewelCad.Domain.Materials;

/// <summary>Art-directed dielectric appearances, not measured ceramic composition, BRDF or pearl-layer optics.</summary>
public static class DecorativeMaterialAppearances
{
    public const string WhiteCeramicId="jj.appearance.ceramic.white";
    public const string BlackCeramicId="jj.appearance.ceramic.black";
    public static IEnumerable<MaterialAppearance> All
    {
        get
        {
            yield return Ceramic(WhiteCeramicId,"White glazed ceramic","#F0EFEB",0.12,0.55);
            yield return Ceramic(BlackCeramicId,"Black satin ceramic","#17191B",0.38,0.35);
        }
    }
    private static MaterialAppearance Ceramic(string id,string name,string colour,double roughness,double reflectivity)=>MaterialAppearance.Create(
        id,name,MaterialCategory.Ceramic,ShaderParameters.Create(AppearanceColour.FromHex(colour),reflectivity,roughness,0,1.5,metallic:0),
        description:"Illustrative ceramic dielectric surface; no texture or glaze-layer simulation.",notes:"Artist-selected colour, roughness and reflectivity. Not measured material properties; no physical manufacturing/composition inference.",isBuiltIn:true);
}
