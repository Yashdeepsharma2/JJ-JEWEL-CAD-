using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Cad;

public static class NativeBezelCommandCompiler
{
    public const string CommandId = "jj.setting.bezel.create.v1";
    public static RhinoSettingParameters Compile(GemstoneDefinition stone, double wallMm, double heightMm,
        double rimMm, double seatMm, double clearanceMm, double bearingMm, double overlapMm)
    {
        if (stone is null) throw new ArgumentNullException(nameof(stone));
        if (!Guid.TryParse(stone.Id, out _)) throw new ArgumentException("A stable managed stone component is required.");
        var validation = stone.Validate();
        if (!validation.IsValid) throw new DomainValidationException(string.Join(" ", validation.Errors.Select(e => e.Message)));
        var config = new BezelSettingConfiguration(BezelStyle.Full, wallMm, heightMm, rimMm, seatMm, clearanceMm, 360, false, false);
        var seat = new StoneSeatParameters(StoneSeatMode.FullBezel, seatMm, bearingMm, overlapMm, false);
        var dimensions = new SettingDimensions(wallMm, heightMm, clearanceMm, 0.02, 1);
        var definition = SettingDefinition.Create("JJ selected-stone full bezel", SettingStoneReference.FromGemstone(stone), config, seat, dimensions);
        var payload = SettingContractMapper.ToContract(definition);
        var error = payload.Validate();
        if (error is not null) throw new ArgumentException(error);
        return payload;
    }
}
