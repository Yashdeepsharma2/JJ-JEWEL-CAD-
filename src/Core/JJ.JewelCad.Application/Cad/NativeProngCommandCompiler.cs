using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Cad;

public static class NativeProngCommandCompiler
{
    public const string CommandId = "jj.setting.prong.create.v1";
    public static RhinoSettingParameters Compile(GemstoneDefinition stone, int count, double diameterMm,
        double baseDiameterMm, double heightMm, double seatDepthMm, double bearingMm, double overlapMm,
        double gripMm, double tipLengthMm, bool gallery, bool basket, ProngLayout layout = ProngLayout.Uniform)
    {
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        if (!Guid.TryParse(stone.Id, out _)) throw new ArgumentException("The selected stone must have a stable managed component identity.");
        var stoneValidation = stone.Validate();
        if (!stoneValidation.IsValid) throw new DomainValidationException(string.Join(" ", stoneValidation.Errors.Select(e => e.Message)));
        if (count is not (3 or 4 or 6 or 8)) throw new ArgumentException("Native prong tool supports 3, 4, 6 or 8 prongs.");
        var config = new ProngSettingConfiguration(ProngStyle.Round, count,
            new ProngDimensions(diameterMm, baseDiameterMm, heightMm, 0, tipLengthMm),
            ProngTipShape.Rounded, ProngBaseShape.Straight, gripMm, gallery, basket, layout);
        var seat = new StoneSeatParameters(StoneSeatMode.GirdleBearings, seatDepthMm, bearingMm, overlapMm, true);
        var definition = SettingDefinition.Create("JJ selected-stone prong setting", SettingStoneReference.FromGemstone(stone), config, seat);
        var payload = SettingContractMapper.ToContract(definition);
        var error = payload.Validate();
        if (error is not null) throw new ArgumentException(error);
        return payload;
    }
}
