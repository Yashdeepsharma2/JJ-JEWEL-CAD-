using JJ.JewelCad.Contracts;
using JJ.JewelCad.Contracts.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;

namespace JJ.JewelCad.AI;

/// <summary>Explicit shank-only adapter to the SAME native typed registry. Does not create the stone/setting,
/// grant approval, call Rhino or claim completion of a composite ring plan.</summary>
public static class JewelleryShankCommandCompiler
{
    public static RhinoJewelleryRequest CompileShankOnly(JewelleryDesignSpecification specification,
        string documentId, string componentId, string approvalId, bool assumptionsApproved)
    {
        if (specification is null) throw new ArgumentNullException(nameof(specification));
        _ = JewellerySpecificationCompiler.Compile(specification, assumptionsApproved);
        var id = specification.ShankProfile switch {
            JewelleryProfileKind.Flat => NativeRingCommandId.CreateFlatShank,
            JewelleryProfileKind.Tapered => NativeRingCommandId.CreateTaperedProfileBand,
            _ => throw new DomainValidationException("This native shank adapter supports Flat and Tapered profiles only.")
        };
        var profile = NativeRingCommandRegistry.Get(id).Profile!.Value;
        return NativeRingCommandRegistry.Compile(id, documentId, specification.DesignId.ToString("D"), componentId, approvalId,
            new RhinoRingBandParameters(specification.InnerDiameterMm, specification.ShankWidthMm, specification.ShankThicknessMm,
                RhinoLengthUnit.Millimeters, profile, "ai-shank-v1", specification.Name, 1, specification.TaperRatio));
    }
}
