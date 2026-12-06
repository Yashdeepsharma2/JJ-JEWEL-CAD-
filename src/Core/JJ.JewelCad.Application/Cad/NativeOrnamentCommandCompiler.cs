using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Cad;

public enum NativeOrnamentKind { Stud, Drop, GeometricPendant, CableNecklace, Hoop, Dangle, Huggie, EarCuff, FloralPendant, BoxNecklace, RopeNecklace, CurbNecklace, SnakeNecklace }
public sealed record NativeOrnamentDimensions(double WidthMm, double HeightMm, double ThicknessMm,
    double WallMm, double EdgeRadiusMm, double PostLengthMm, double HoopDiameterMm,
    double BailInnerMm, double BailWireMm, double ChainLengthMm, double LinkLengthMm,
    double LinkWidthMm, double LinkThicknessMm, double LinkPitchMm);

/// <summary>Allowlisted create recipes into existing typed ornament service. No arbitrary styles, implicit stones or text paths.</summary>
public static class NativeOrnamentCommandCompiler
{
    public static bool IsNecklace(NativeOrnamentKind kind) => kind is NativeOrnamentKind.CableNecklace or NativeOrnamentKind.BoxNecklace or NativeOrnamentKind.RopeNecklace or NativeOrnamentKind.CurbNecklace or NativeOrnamentKind.SnakeNecklace;
    public static bool IsPendant(NativeOrnamentKind kind) => kind is NativeOrnamentKind.GeometricPendant or NativeOrnamentKind.FloralPendant;
    public static RhinoOrnamentParameters Compile(NativeOrnamentKind kind, NativeOrnamentDimensions d)
    {
        if (d is null) throw new ArgumentNullException(nameof(d));
        if (!Enum.IsDefined(typeof(NativeOrnamentKind), kind)) throw new DomainValidationException("Unsupported native ornament family.");
        RhinoOrnamentParameters result;
        if (IsNecklace(kind))
        {
            if (Math.Floor(d.ChainLengthMm / d.LinkPitchMm) > 500)
                throw new DomainValidationException("Native chain is limited to 500 links; length/pitch will not be silently truncated.");
            var necklace = new RhinoNecklaceParameters(kind switch { NativeOrnamentKind.BoxNecklace => RhinoNecklaceStyle.Box,
                NativeOrnamentKind.RopeNecklace => RhinoNecklaceStyle.Rope, NativeOrnamentKind.CurbNecklace => RhinoNecklaceStyle.Curb,
                NativeOrnamentKind.SnakeNecklace => RhinoNecklaceStyle.Snake, _ => RhinoNecklaceStyle.Cable }, d.ChainLengthMm, d.LinkLengthMm,
                d.LinkWidthMm, d.LinkThicknessMm, d.LinkPitchMm, 1, false, RhinoClaspStyle.JumpRing, 0, 0);
            result = new RhinoOrnamentParameters(RhinoOrnamentCategory.Necklace, "JJ " + kind + " — no clasp", RhinoOrnamentComponentRole.Body,
                RhinoOrnamentSide.Centre, Math.Min(300, d.ChainLengthMm), d.LinkWidthMm, d.LinkThicknessMm,
                Math.Max(0.15, d.LinkThicknessMm / 2), 0, necklace: necklace);
        }
        else if (IsPendant(kind))
        {
            var pendant = new RhinoPendantParameters(kind == NativeOrnamentKind.FloralPendant ? RhinoPendantStyle.Floral : RhinoPendantStyle.Geometric, 0, 0, false, 0,
                d.BailInnerMm, d.BailWireMm, false, false, null);
            result = new RhinoOrnamentParameters(RhinoOrnamentCategory.Pendant, "JJ " + kind + " — no stones",
                RhinoOrnamentComponentRole.Body, RhinoOrnamentSide.Centre, d.WidthMm, d.HeightMm, d.ThicknessMm,
                d.WallMm, d.EdgeRadiusMm, pendant: pendant);
        }
        else
        {
            if (kind == NativeOrnamentKind.Stud && d.WidthMm != d.HeightMm)
                throw new DomainValidationException("Stud uses a circular body; width and height must agree rather than silently taking the smaller one.");
            var earring = new RhinoEarringParameters(kind switch { NativeOrnamentKind.Stud => RhinoEarringStyle.Stud, NativeOrnamentKind.Hoop => RhinoEarringStyle.Hoop, NativeOrnamentKind.Huggie => RhinoEarringStyle.Huggie, NativeOrnamentKind.EarCuff => RhinoEarringStyle.EarCuff, NativeOrnamentKind.Dangle => RhinoEarringStyle.Dangle, _ => RhinoEarringStyle.Drop },
                RhinoEarringBackStyle.None, RhinoOrnamentSide.Centre, 0, 0, d.PostLengthMm, d.HoopDiameterMm,
                kind is NativeOrnamentKind.Drop or NativeOrnamentKind.Dangle, false);
            result = new RhinoOrnamentParameters(RhinoOrnamentCategory.Earring, "JJ single " + kind + " — no back/stones",
                RhinoOrnamentComponentRole.Body, RhinoOrnamentSide.Centre, d.WidthMm, d.HeightMm, d.ThicknessMm,
                d.WallMm, d.EdgeRadiusMm, earring: earring);
        }
        var error = result.Validate(); if (error is not null) throw new DomainValidationException(error);
        return result;
    }
}
