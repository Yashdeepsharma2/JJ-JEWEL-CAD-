using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Cad;

/// <summary>Pure native gemstone parameter compiler shared by compatible hosts. No approval authority or geometry writes.</summary>
public static class NativeGemstoneCommandCompiler
{
    public const string CommandId = "jj.gemstone.create.v1";
    public static IReadOnlyList<RhinoGemstoneShapeKind> Shapes { get; } = Array.AsReadOnly(
        Enum.GetValues(typeof(RhinoGemstoneShapeKind)).Cast<RhinoGemstoneShapeKind>().Where(s => s != RhinoGemstoneShapeKind.Custom).ToArray());
    public static IReadOnlyList<RhinoGemstoneCutKind> Cuts { get; } = Array.AsReadOnly(
        Enum.GetValues(typeof(RhinoGemstoneCutKind)).Cast<RhinoGemstoneCutKind>().ToArray());

    public static RhinoGemstoneDefinitionParameters Compile(RhinoGemstoneShapeKind shape, RhinoGemstoneCutKind cut,
        double lengthMm, double widthMm, double totalDepthPercentage)
    {
        if (!Shapes.Contains(shape) || !Cuts.Contains(cut)) throw new ArgumentException("Unsupported native shape or cut. Custom outlines require a separate validated editor.");
        if (!Finite(lengthMm) || !Finite(widthMm) || lengthMm < 0.5 || widthMm < 0.5 || lengthMm > 30 || widthMm > 30 || !Finite(totalDepthPercentage))
            throw new ArgumentException("Native stone length/width must be finite in [0.5, 30] mm; depth percentage must be finite.");
        if ((shape is RhinoGemstoneShapeKind.Round or RhinoGemstoneShapeKind.Princess or RhinoGemstoneShapeKind.Asscher) && Math.Abs(lengthMm - widthMm) > 0.000001)
            throw new ArgumentException("Round, Princess and Asscher outlines require equal length/width in this native tool.");
        // Enum ordinals differ across layers (Pear, Asscher, etc.). Resolve defined names, never cast shape ordinals.
        var domainShape = (GemstoneShape)Enum.Parse(typeof(GemstoneShape), shape.ToString());
        var domainCut = (GemstoneCut)Enum.Parse(typeof(GemstoneCut), cut.ToString());
        var defaults = GemstoneCutProfiles.For(domainCut).CreateDefaults();
        if (domainCut is GemstoneCut.Cabochon or GemstoneCut.RoseCut)
        {
            // These require cut-specific crown/base editing; keep their existing domain proportions intact here.
            if (Math.Abs(totalDepthPercentage - defaults.TotalDepthPercentage) > 0.000001)
                throw new ArgumentException("For rose/cabochon, use the displayed default depth; custom crown proportions are not supported here.");
        }
        var proportions = domainCut is GemstoneCut.Cabochon or GemstoneCut.RoseCut ? defaults :
            defaults with { PavilionDepthPercentage = totalDepthPercentage - defaults.CrownHeightPercentage - defaults.GirdleThicknessPercentage };
        var height = (lengthMm + widthMm) / 2d * proportions.TotalDepthPercentage / 100d;
        var definition = GemstoneDefinition.Create("JJ " + shape + " " + cut, GemstoneCategory.Other, domainShape, domainCut,
            GemstoneDimensions.FromMillimeters(lengthMm, widthMm, height), proportions);
        var validation = definition.Validate();
        if (!validation.IsValid) throw new DomainValidationException(string.Join(" ", validation.Errors.Select(e => e.Message)));
        var facets = proportions.Facets;
        var wire = new RhinoGemstoneDefinitionParameters(RhinoGemstoneCategoryKind.Other, shape, cut, definition.Name,
            lengthMm, widthMm, height, new RhinoGemstoneCutParameters(proportions.TablePercentage, proportions.CrownHeightPercentage,
                proportions.CrownAngleDegrees, proportions.PavilionDepthPercentage, proportions.PavilionAngleDegrees,
                proportions.GirdleThicknessPercentage, proportions.CuletPercentage, new RhinoGemstoneFacetArrangement(
                    facets.MainFacetCount, facets.StarFacetCount, facets.BezelFacetCount, facets.UpperGirdleFacetCount,
                    facets.LowerGirdleFacetCount, facets.CuletFacetCount)), null);
        var error = wire.Validate();
        if (error is not null) throw new ArgumentException(error);
        return wire;
    }
    public static RhinoGemstoneDefinitionParameters EditDimensions(RhinoGemstoneDefinitionParameters original, double lengthMm, double widthMm, double totalDepthPercentage)
    {
        if (original is null || original.Validate() is not null || original.ParameterVersion >= 1000) throw new ArgumentException("Invalid or exhausted gemstone parameters.");
        var c = original.CutParameters;
        var current = Compile(original.Shape, original.Cut, original.LengthMillimeters, original.WidthMillimeters,
            c.CrownHeightPercentage + c.PavilionDepthPercentage + c.GirdleThicknessPercentage);
        var expected = current.CutParameters; var a = c.Facets; var b = expected.Facets;
        if (c.TablePercentage != expected.TablePercentage || c.CrownHeightPercentage != expected.CrownHeightPercentage ||
            c.CrownAngleDegrees != expected.CrownAngleDegrees || c.PavilionAngleDegrees != expected.PavilionAngleDegrees ||
            c.GirdleThicknessPercentage != expected.GirdleThicknessPercentage || c.CuletPercentage != expected.CuletPercentage ||
            a.MainFacetCount != b.MainFacetCount || a.StarFacetCount != b.StarFacetCount || a.BezelFacetCount != b.BezelFacetCount ||
            a.UpperGirdleFacetCount != b.UpperGirdleFacetCount || a.LowerGirdleFacetCount != b.LowerGirdleFacetCount || a.CuletFacetCount != b.CuletFacetCount ||
            Math.Abs(current.HeightMillimeters - original.HeightMillimeters) > 0.000001)
            throw new ArgumentException("Custom cut recipes require a dedicated editor; defaults will not silently replace them.");
        var edited = Compile(original.Shape, original.Cut, lengthMm, widthMm, totalDepthPercentage);
        return new RhinoGemstoneDefinitionParameters(original.Category, original.Shape, original.Cut, original.DisplayName,
            edited.LengthMillimeters, edited.WidthMillimeters, edited.HeightMillimeters, edited.CutParameters, original.MaterialPresetId,
            parameterVersion: original.ParameterVersion + 1);
    }

    public static double DefaultDepthPercentage(RhinoGemstoneCutKind cut)
    {
        if (!Cuts.Contains(cut)) throw new ArgumentException("Unsupported cut.");
        return GemstoneCutProfiles.For((GemstoneCut)Enum.Parse(typeof(GemstoneCut), cut.ToString())).CreateDefaults().TotalDepthPercentage;
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
