using JJ.JewelCad.Domain.AiDesign;
namespace JJ.JewelCad.Domain;

/// <summary>Preserves design identity, ring size, profile, stone size/position/orientation, counts, supports and seat/grip features.</summary>
public static class AssemblyOptimizationRecipe
{
    public static readonly IReadOnlyList<string> SupportedFields=Array.AsReadOnly(new[]{"shank.widthMm","shank.thicknessMm","shank.taperRatio","prong.diameterMm","prong.baseDiameterMm","prong.heightMm","prong.tipLengthMm"});
    public static JewelleryDesignSpecification Apply(JewelleryDesignSpecification s,IReadOnlyDictionary<string,double> changes)
    {
        if(s is null||changes is null||changes.Keys.Any(k=>!SupportedFields.Contains(k,StringComparer.Ordinal))||changes.Values.Any(v=>!Guard.IsFiniteValue(v)))throw new DomainValidationException("Unsupported assembly optimization field; fixed stones/size/features cannot change.");
        double V(string k,double b)=>changes.TryGetValue(k,out var v)?v:b;
        return new JewelleryDesignSpecification(s.SchemaVersion,s.DesignId,s.Category,s.Name,s.Metal,s.PurityFraction,s.InnerDiameterMm,s.ShankProfile,
            V("shank.widthMm",s.ShankWidthMm),V("shank.thicknessMm",s.ShankThicknessMm),V("shank.taperRatio",s.TaperRatio),
            s.StoneLengthMm,s.StoneWidthMm,s.StoneHeightMm,s.StoneRotationDegrees,s.StoneXmm,s.StoneYmm,s.StoneGirdleZmm,s.ProngCount,
            V("prong.diameterMm",s.ProngDiameterMm),V("prong.baseDiameterMm",s.ProngBaseDiameterMm),V("prong.heightMm",s.ProngHeightMm),V("prong.tipLengthMm",s.ProngTipLengthMm),
            s.GripMm,s.SeatDepthMm,s.BearingWidthMm,s.GirdleOverlapMm,s.Assumptions,s.Unknowns,s.Confidence);
    }
}
