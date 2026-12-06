using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
namespace JJ.JewelCad.Application.Cad;

public sealed record NativeBraceletDimensions(double LengthMm, double FitAllowanceMm, double WidthMm,
    double LinkLengthMm, double LinkWidthMm, double LinkThicknessMm, double LinkPitchMm);
public static class NativeBraceletCommandCompiler
{
    public static RhinoWristwearParameters Compile(NativeBraceletDimensions d)
    {
        if (d is null) throw new ArgumentNullException(nameof(d));
        var sizing = new BraceletSizing(d.LengthMm, d.FitAllowanceMm, d.WidthMm);
        if (sizing.WristCircumferenceMillimeters <= 0) throw new DomainValidationException("Allowance cannot consume the entire finished bracelet length.");
        var config = new BraceletConfiguration(BraceletStyle.Link, sizing, d.LinkLengthMm, d.LinkWidthMm, d.LinkThicknessMm, d.LinkPitchMm);
        var errors = config.Validate().Where(i => i.Severity == GeometryValidationSeverity.Error).ToArray();
        if (errors.Length != 0) throw new DomainValidationException(errors[0].Message);
        if (sizing.RequiredLinkCount(d.LinkPitchMm) > 500) throw new DomainValidationException("Native bracelet is limited to 500 explicit links; no truncation.");
        var parameters = new RhinoWristwearParameters {
            Kind = RhinoBandKind.Bracelet, Category = RhinoWristwearCategory.Bracelet, Style = "Link", Profile = "Rectangular",
            BraceletLengthMillimeters = d.LengthMm, FitAllowanceMillimeters = d.FitAllowanceMm,
            WidthMillimeters = d.WidthMm, InnerDiameterMillimeters = sizing.WristCircumferenceMillimeters / Math.PI,
            ThicknessMillimeters = d.LinkThicknessMm, LinkLengthMillimeters = d.LinkLengthMm,
            LinkWidthMillimeters = d.LinkWidthMm, LinkThicknessMillimeters = d.LinkThicknessMm,
            LinkPitchMillimeters = d.LinkPitchMm, Rows = 1, Closed = true, HasClasp = false, HasHinge = false, StoneCount = 0
        };
        var error = parameters.Validate(); if (error is not null) throw new DomainValidationException(error);
        return parameters;
    }
}
