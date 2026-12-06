using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Cad;

/// <summary>One setting transport mapper shared by companion and native host. Does not approve or execute.</summary>
public static class SettingContractMapper
{
    public static RhinoSettingParameters ToContract(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        var stone = definition.Stone;

        var outlineX = new double[stone.Outline.Count];
        var outlineY = new double[stone.Outline.Count];
        for (var index = 0; index < stone.Outline.Count; index++)
        {
            outlineX[index] = stone.Outline[index].X;
            outlineY[index] = stone.Outline[index].Y;
        }

        var stoneSnapshot = new RhinoSettingStoneSnapshot(
            stone.GemstoneId,
            stone.DisplayName,
            stone.LengthMillimeters,
            stone.WidthMillimeters,
            stone.HeightMillimeters,
            stone.GirdleHeightMillimeters,
            stone.PavilionDepthMillimeters,
            outlineX,
            outlineY,
            stone.StoneSignature);

        RhinoProngSettingParameters? prong = null;
        RhinoBezelSettingParameters? bezel = null;
        RhinoChannelSettingParameters? channel = null;
        RhinoPaveSettingParameters? pave = null;
        RhinoAdvancedSettingParameters? advanced = null;
        var category = RhinoSettingCategory.Prong;

        switch (definition.Configuration)
        {
            case ProngSettingConfiguration value:
                category = RhinoSettingCategory.Prong;
                prong = new RhinoProngSettingParameters(
                    (RhinoSettingProngStyle)value.Style, value.ProngCount,
                    value.Prong.DiameterMillimeters, value.Prong.BaseDiameterMillimeters,
                    value.Prong.HeightAboveGirdleMillimeters, value.Prong.AngleDegrees, value.Prong.TipLengthMillimeters,
                    (RhinoSettingProngTip)value.TipShape, value.GirdleGripMillimeters, value.AddGalleryRail, value.AddBasket, (RhinoProngLayout)value.Layout);
                break;
            case BezelSettingConfiguration value:
                category = RhinoSettingCategory.Bezel;
                bezel = new RhinoBezelSettingParameters(
                    (RhinoSettingBezelStyle)value.Style, value.WallThicknessMillimeters, value.HeightMillimeters,
                    value.RimThicknessMillimeters, value.SeatDepthMillimeters, value.ClearanceMillimeters,
                    value.ArcDegrees, value.RolledRim, value.DecorativeMilgrain);
                break;
            case ChannelSettingConfiguration value:
                category = RhinoSettingCategory.Channel;
                channel = new RhinoChannelSettingParameters(
                    (RhinoSettingChannelStyle)value.Style, value.WallThicknessMillimeters, value.WallHeightMillimeters,
                    value.FloorThicknessMillimeters, value.GrooveDepthMillimeters, value.StoneSpacingMillimeters,
                    value.CurvatureDegrees, value.ClosedEnds, value.DecorativeRim, value.StoneCount);
                break;
            case PaveSettingConfiguration value:
                category = RhinoSettingCategory.Pave;
                pave = new RhinoPaveSettingParameters(
                    (RhinoSettingPaveStyle)value.Style, value.Rows, value.StonesPerRow, value.StoneSpacingMillimeters,
                    value.RowSpacingMillimeters, value.BeadDiameterMillimeters, value.PatternRotationDegrees,
                    value.SurfaceCurvatureRadiusMillimeters, value.UseBeads, value.DrillDepthMillimeters);
                break;
            case AdvancedSettingConfiguration value:
                category = RhinoSettingCategory.Advanced;
                advanced = new RhinoAdvancedSettingParameters(
                    (RhinoSettingAdvancedStyle)value.Style, value.WallThicknessMillimeters, value.HeightMillimeters,
                    value.SettingDepthMillimeters, value.ClearanceMillimeters, value.BandWidthMillimeters,
                    value.BandThicknessMillimeters, value.BarAngleDegrees, value.ClusterStoneCount,
                    value.OpenGallery, value.ReportStructuralLimits);
                break;
            default:
                throw new DomainValidationException("The setting configuration type is not transportable.", nameof(definition));
        }

        return new RhinoSettingParameters(
            category,
            stoneSnapshot,
            definition.Seat.SeatDepthMillimeters,
            definition.Seat.BearingWidthMillimeters,
            definition.Seat.GirdleOverlapMillimeters,
            (RhinoSettingSeatMode)definition.Seat.Mode,
            definition.Dimensions.WallThickness,
            definition.Dimensions.Height,
            definition.Dimensions.Clearance,
            definition.Dimensions.Tolerance,
            definition.Dimensions.BaseThickness,
            prong, bezel, channel, pave, advanced);
    }
}
