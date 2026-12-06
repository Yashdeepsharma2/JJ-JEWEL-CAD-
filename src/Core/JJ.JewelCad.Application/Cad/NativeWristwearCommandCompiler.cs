using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Cad;

/// <summary>Bounded create-only native adapter. No mechanisms, implicit stones or invented link dimensions.</summary>
public static class NativeWristwearCommandCompiler
{
    public static RhinoWristwearRequest Compile(bool kada, double innerDiameterMm, double widthMm,
        double thicknessMm, double ovalRatio, string documentId, string designId, string componentId, string approvalId)
    {
        if (!Guid.TryParse(designId, out var design) || design == Guid.Empty ||
            !Guid.TryParse(componentId, out var component) || component == Guid.Empty)
            throw new DomainValidationException("Native wristwear requires nonempty GUID design and component IDs.");
        var dimensions = new BandDimensions(innerDiameterMm, widthMm, thicknessMm, ovalRatio, 1);
        // A simple rectangular section is explicit, not a hollow-shell or mechanical claim.
        IWristwearConfiguration configuration = kada
            ? new KadaConfiguration(KadaStyle.Solid, dimensions, BandProfile.Rectangular, 1.6, true)
            : new BangleConfiguration(ovalRatio == 1 ? BangleStyle.Round : BangleStyle.Oval,
                dimensions, BandProfile.Rectangular, 64, null, true);
        var errors = configuration.Validate();
        if (errors.Any(e => e.Severity == GeometryValidationSeverity.Error))
            throw new DomainValidationException(errors.First(e => e.Severity == GeometryValidationSeverity.Error).Message);
        var parameters = new RhinoWristwearParameters {
            Kind = kada ? RhinoBandKind.Kada : RhinoBandKind.Bangle,
            Category = kada ? RhinoWristwearCategory.Kada : RhinoWristwearCategory.Bangle,
            Style = kada ? "Solid" : ovalRatio == 1 ? "Round" : "Oval", Profile = "Rectangular",
            InnerDiameterMillimeters = innerDiameterMm, WidthMillimeters = widthMm,
            ThicknessMillimeters = thicknessMm, OvalRatio = ovalRatio, TaperRatio = 1, Closed = true
        };
        var request = new RhinoWristwearRequest(RhinoWristwearOperationKind.CreateWristwear,
            documentId, designId, componentId, approvalId, parameters);
        var error = request.Validate();
        if (error is not null) throw new DomainValidationException(error);
        return request;
    }
}
