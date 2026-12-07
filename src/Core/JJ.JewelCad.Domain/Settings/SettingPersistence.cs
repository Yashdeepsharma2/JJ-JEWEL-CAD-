using System.Globalization;
using System.Text;

namespace JJ.JewelCad.Domain;

/// <summary>
/// Deterministic, culture-invariant text encoding for settings. Implemented by hand because the domain targets
/// netstandard2.0 without a JSON dependency; the format is line-oriented, fully escaped and round-trip tested.
/// Format: "jjjcad-setting/1" followed by key=value lines. Every numeric uses invariant "R" formatting.
/// </summary>
public static class SettingPersistence
{
    public const string Header = "jjjcad-setting/1";
    public const string LayoutHeader = "jjjcad-setting/2";

    public static string Serialize(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        var builder = new StringBuilder(1024);
        builder.Append(definition.Configuration is ProngSettingConfiguration p && p.Layout != ProngLayout.Uniform ? LayoutHeader : Header).Append('\n');
        Append(builder, "id", definition.Id);
        Append(builder, "name", definition.Name);
        Append(builder, "category", definition.Category.ToString());
        Append(builder, "revision", definition.Revision.ToString(CultureInfo.InvariantCulture));
        Append(builder, "generated", definition.GeneratedRevision.ToString(CultureInfo.InvariantCulture));
        Append(builder, "parent", definition.ParentComponentId ?? string.Empty);
        Append(builder, "role", definition.ComponentRole.ToString());
        Append(builder, "template", definition.IsTemplate ? "1" : "0");
        Append(builder, "templateId", definition.TemplateId ?? string.Empty);

        // Stone snapshot
        Append(builder, "stone.id", definition.Stone.GemstoneId);
        Append(builder, "stone.name", definition.Stone.DisplayName);
        Append(builder, "stone.shape", definition.Stone.Shape.ToString());
        Append(builder, "stone.cut", definition.Stone.Cut.ToString());
        Append(builder, "stone.length", Number(definition.Stone.LengthMillimeters));
        Append(builder, "stone.width", Number(definition.Stone.WidthMillimeters));
        Append(builder, "stone.height", Number(definition.Stone.HeightMillimeters));
        Append(builder, "stone.girdle", Number(definition.Stone.GirdleHeightMillimeters));
        Append(builder, "stone.pavilion", Number(definition.Stone.PavilionDepthMillimeters));
        Append(builder, "stone.signature", definition.Stone.StoneSignature);
        var outline = new StringBuilder(definition.Stone.Outline.Count * 16);
        foreach (var point in definition.Stone.Outline)
            outline.Append(Number(point.X)).Append(',').Append(Number(point.Y)).Append(';');
        Append(builder, "stone.outline", outline.ToString());

        // Seat + dimensions
        Append(builder, "seat.mode", definition.Seat.Mode.ToString());
        Append(builder, "seat.depth", Number(definition.Seat.SeatDepthMillimeters));
        Append(builder, "seat.bearing", Number(definition.Seat.BearingWidthMillimeters));
        Append(builder, "seat.overlap", Number(definition.Seat.GirdleOverlapMillimeters));
        Append(builder, "seat.relief", definition.Seat.AddReliefCutout ? "1" : "0");
        Append(builder, "dim.wall", Number(definition.Dimensions.WallThickness));
        Append(builder, "dim.height", Number(definition.Dimensions.Height));
        Append(builder, "dim.clearance", Number(definition.Dimensions.Clearance));
        Append(builder, "dim.tolerance", Number(definition.Dimensions.Tolerance));
        Append(builder, "dim.base", Number(definition.Dimensions.BaseThickness));

        switch (definition.Configuration)
        {
            case ProngSettingConfiguration prong:
                Append(builder, "config.kind", "prong");
                Append(builder, "config.style", prong.Style.ToString());
                if (prong.Layout != ProngLayout.Uniform) Append(builder, "config.layout", prong.Layout.ToString());
                Append(builder, "config.count", prong.ProngCount.ToString(CultureInfo.InvariantCulture));
                Append(builder, "config.prong.diameter", Number(prong.Prong.DiameterMillimeters));
                Append(builder, "config.prong.base", Number(prong.Prong.BaseDiameterMillimeters));
                Append(builder, "config.prong.height", Number(prong.Prong.HeightAboveGirdleMillimeters));
                Append(builder, "config.prong.angle", Number(prong.Prong.AngleDegrees));
                Append(builder, "config.prong.tipLength", Number(prong.Prong.TipLengthMillimeters));
                Append(builder, "config.tip", prong.TipShape.ToString());
                Append(builder, "config.base", prong.BaseShape.ToString());
                Append(builder, "config.grip", Number(prong.GirdleGripMillimeters));
                Append(builder, "config.rail", prong.AddGalleryRail ? "1" : "0");
                Append(builder, "config.basket", prong.AddBasket ? "1" : "0");
                break;
            case BezelSettingConfiguration bezel:
                Append(builder, "config.kind", "bezel");
                Append(builder, "config.style", bezel.Style.ToString());
                Append(builder, "config.wall", Number(bezel.WallThicknessMillimeters));
                Append(builder, "config.height", Number(bezel.HeightMillimeters));
                Append(builder, "config.rim", Number(bezel.RimThicknessMillimeters));
                Append(builder, "config.seatDepth", Number(bezel.SeatDepthMillimeters));
                Append(builder, "config.clearance", Number(bezel.ClearanceMillimeters));
                Append(builder, "config.arc", Number(bezel.ArcDegrees));
                Append(builder, "config.rolled", bezel.RolledRim ? "1" : "0");
                Append(builder, "config.milgrain", bezel.DecorativeMilgrain ? "1" : "0");
                break;
            case ChannelSettingConfiguration channel:
                Append(builder, "config.kind", "channel");
                Append(builder, "config.stoneCount", channel.StoneCount.ToString(CultureInfo.InvariantCulture));
                Append(builder, "config.style", channel.Style.ToString());
                Append(builder, "config.wall", Number(channel.WallThicknessMillimeters));
                Append(builder, "config.wallHeight", Number(channel.WallHeightMillimeters));
                Append(builder, "config.floor", Number(channel.FloorThicknessMillimeters));
                Append(builder, "config.groove", Number(channel.GrooveDepthMillimeters));
                Append(builder, "config.spacing", Number(channel.StoneSpacingMillimeters));
                Append(builder, "config.curvature", Number(channel.CurvatureDegrees));
                Append(builder, "config.closedEnds", channel.ClosedEnds ? "1" : "0");
                Append(builder, "config.rim", channel.DecorativeRim ? "1" : "0");
                break;
            case PaveSettingConfiguration pave:
                Append(builder, "config.kind", "pave");
                Append(builder, "config.style", pave.Style.ToString());
                Append(builder, "config.rows", pave.Rows.ToString(CultureInfo.InvariantCulture));
                Append(builder, "config.perRow", pave.StonesPerRow.ToString(CultureInfo.InvariantCulture));
                Append(builder, "config.spacing", Number(pave.StoneSpacingMillimeters));
                Append(builder, "config.rowSpacing", Number(pave.RowSpacingMillimeters));
                Append(builder, "config.bead", Number(pave.BeadDiameterMillimeters));
                Append(builder, "config.rotation", Number(pave.PatternRotationDegrees));
                Append(builder, "config.curvature", Number(pave.SurfaceCurvatureRadiusMillimeters));
                Append(builder, "config.useBeads", pave.UseBeads ? "1" : "0");
                Append(builder, "config.drill", Number(pave.DrillDepthMillimeters));
                break;
            case AdvancedSettingConfiguration advanced:
                Append(builder, "config.kind", "advanced");
                Append(builder, "config.style", advanced.Style.ToString());
                Append(builder, "config.wall", Number(advanced.WallThicknessMillimeters));
                Append(builder, "config.height", Number(advanced.HeightMillimeters));
                Append(builder, "config.depth", Number(advanced.SettingDepthMillimeters));
                Append(builder, "config.clearance", Number(advanced.ClearanceMillimeters));
                Append(builder, "config.bandWidth", Number(advanced.BandWidthMillimeters));
                Append(builder, "config.bandThickness", Number(advanced.BandThicknessMillimeters));
                Append(builder, "config.barAngle", Number(advanced.BarAngleDegrees));
                Append(builder, "config.clusterCount", advanced.ClusterStoneCount.ToString(CultureInfo.InvariantCulture));
                Append(builder, "config.openGallery", advanced.OpenGallery ? "1" : "0");
                Append(builder, "config.structural", advanced.ReportStructuralLimits ? "1" : "0");
                break;
            default:
                throw new DomainValidationException("The setting configuration type is not persistable.", nameof(definition));
        }

        return builder.ToString();
    }

    /// <summary>Parses a payload produced by <see cref="Serialize"/>. Returns null (never throws) for malformed input.</summary>
    public static SettingDefinition? Deserialize(string payload)
    {
        if ((payload is null || string.IsNullOrWhiteSpace(payload))) return null;
        var lines = payload.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 2 || (lines[0].Trim() != Header && lines[0].Trim() != LayoutHeader)) return null;

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 1; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.Length == 0) continue;
            var separator = line.IndexOf('=');
            if (separator <= 0) return null;
            values[line.Substring(0, separator)] = Unescape(line.Substring(separator + 1));
        }

        if (lines[0].Trim() == LayoutHeader && !values.ContainsKey("config.layout")) return null;
        if (lines[0].Trim() == Header && values.ContainsKey("config.layout")) return null;
        try
        {
            var outline = ParseOutline(Require(values, "stone.outline"));
            var stone = new SettingStoneReference(
                Require(values, "stone.id"),
                Require(values, "stone.name"),
                ParseEnum<GemstoneShape>(values, "stone.shape"),
                ParseEnum<GemstoneCut>(values, "stone.cut"),
                ParseDouble(values, "stone.length"),
                ParseDouble(values, "stone.width"),
                ParseDouble(values, "stone.height"),
                ParseDouble(values, "stone.girdle"),
                ParseDouble(values, "stone.pavilion"),
                outline,
                Require(values, "stone.signature"));

            var seat = new StoneSeatParameters(
                ParseEnum<StoneSeatMode>(values, "seat.mode"),
                ParseDouble(values, "seat.depth"),
                ParseDouble(values, "seat.bearing"),
                ParseDouble(values, "seat.overlap"),
                Require(values, "seat.relief") == "1");

            var dimensions = new SettingDimensions(
                ParseDouble(values, "dim.wall"),
                ParseDouble(values, "dim.height"),
                ParseDouble(values, "dim.clearance"),
                ParseDouble(values, "dim.tolerance"),
                ParseDouble(values, "dim.base"));

            var category = ParseEnum<SettingCategory>(values, "category");
            ISettingConfiguration configuration = Require(values, "config.kind") switch
            {
                "prong" => new ProngSettingConfiguration(
                    ParseEnum<ProngStyle>(values, "config.style"),
                    (int)ParseDouble(values, "config.count"),
                    new ProngDimensions(
                        ParseDouble(values, "config.prong.diameter"),
                        ParseDouble(values, "config.prong.base"),
                        ParseDouble(values, "config.prong.height"),
                        ParseDouble(values, "config.prong.angle"),
                        ParseDouble(values, "config.prong.tipLength")),
                    ParseEnum<ProngTipShape>(values, "config.tip"),
                    ParseEnum<ProngBaseShape>(values, "config.base"),
                    ParseDouble(values, "config.grip"),
                    Require(values, "config.rail") == "1",
                    Require(values, "config.basket") == "1",
                    values.ContainsKey("config.layout") ? ParseEnum<ProngLayout>(values, "config.layout") : ProngLayout.Uniform),
                "bezel" => new BezelSettingConfiguration(
                    ParseEnum<BezelStyle>(values, "config.style"),
                    ParseDouble(values, "config.wall"),
                    ParseDouble(values, "config.height"),
                    ParseDouble(values, "config.rim"),
                    ParseDouble(values, "config.seatDepth"),
                    ParseDouble(values, "config.clearance"),
                    ParseDouble(values, "config.arc"),
                    Require(values, "config.rolled") == "1",
                    Require(values, "config.milgrain") == "1"),
                "channel" => new ChannelSettingConfiguration(
                    ParseEnum<ChannelStyle>(values, "config.style"),
                    ParseDouble(values, "config.wall"),
                    ParseDouble(values, "config.wallHeight"),
                    ParseDouble(values, "config.floor"),
                    ParseDouble(values, "config.groove"),
                    ParseDouble(values, "config.spacing"),
                    ParseDouble(values, "config.curvature"),
                    Require(values, "config.closedEnds") == "1",
                    Require(values, "config.rim") == "1",
                    values.ContainsKey("config.stoneCount") ? ParseInt(values, "config.stoneCount") : 0),
                "pave" => new PaveSettingConfiguration(
                    ParseEnum<PaveStyle>(values, "config.style"),
                    (int)ParseDouble(values, "config.rows"),
                    (int)ParseDouble(values, "config.perRow"),
                    ParseDouble(values, "config.spacing"),
                    ParseDouble(values, "config.rowSpacing"),
                    ParseDouble(values, "config.bead"),
                    ParseDouble(values, "config.rotation"),
                    ParseDouble(values, "config.curvature"),
                    Require(values, "config.useBeads") == "1",
                    ParseDouble(values, "config.drill")),
                "advanced" => new AdvancedSettingConfiguration(
                    ParseEnum<AdvancedSettingStyle>(values, "config.style"),
                    ParseDouble(values, "config.wall"),
                    ParseDouble(values, "config.height"),
                    ParseDouble(values, "config.depth"),
                    ParseDouble(values, "config.clearance"),
                    ParseDouble(values, "config.bandWidth"),
                    ParseDouble(values, "config.bandThickness"),
                    ParseDouble(values, "config.barAngle"),
                    (int)ParseDouble(values, "config.clusterCount"),
                    Require(values, "config.openGallery") == "1",
                    Require(values, "config.structural") == "1"),
                _ => throw new DomainValidationException("Unknown configuration kind.", "config.kind")
            };

            if (configuration.Category != category)
                throw new DomainValidationException("The serialized configuration does not match its category.", "category");

            var name = Require(values, "name");
            var parent = values.TryGetValue("parent", out var parentValue) && !(parentValue is null || string.IsNullOrEmpty(parentValue)) ? parentValue : null;
            var role = ParseEnum<SettingComponentRole>(values, "role");
            var isTemplate = Require(values, "template") == "1";
            var templateId = values.TryGetValue("templateId", out var templateValue) && !(templateValue is null || string.IsNullOrEmpty(templateValue)) ? templateValue : null;
            var revision = (int)ParseDouble(values, "revision");
            var generated = (int)ParseDouble(values, "generated");

            return SettingDefinition.Restore(Require(values, "id"), name, stone, configuration, seat, dimensions,
                parent, role, isTemplate, templateId, revision, generated);
        }
        catch (Exception exception) when (exception is DomainValidationException or FormatException or InvalidCastException)
        {
            return null;
        }
    }

    private static void Append(StringBuilder builder, string key, string value) =>
        builder.Append(key).Append('=').Append(Escape(value)).Append('\n');

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string Escape(string value) => value
        .Replace("\\", "\\\\")
        .Replace("\n", "\\n")
        .Replace("\r", "\\r")
        .Replace("=", "\\e");

    private static string Unescape(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character == '\\' && index + 1 < value.Length)
            {
                index++;
                builder.Append(value[index] switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    'e' => '=',
                    _ => value[index]
                });
            }
            else builder.Append(character);
        }
        return builder.ToString();
    }

    private static string Require(Dictionary<string, string> values, string key)
    {
        if (!values.TryGetValue(key, out var value))
            throw new DomainValidationException($"The saved setting is missing '{key}'.", key);
        return value;
    }

    private static int ParseInt(Dictionary<string, string> values, string key)
    {
        if (!int.TryParse(Require(values,key), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            throw new DomainValidationException("Explicit integral channel count required.", key);
        return value;
    }

    private static double ParseDouble(Dictionary<string, string> values, string key)
    {
        var text = Require(values, key);
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            throw new DomainValidationException($"The saved value for '{key}' is not a number.", key);
        return value;
    }

    private static T ParseEnum<T>(Dictionary<string, string> values, string key) where T : struct
    {
        var text = Require(values, key);
        if (!Enum.TryParse<T>(text, out var value) || !Enum.IsDefined(typeof(T), value))
            throw new DomainValidationException($"The saved value for '{key}' is not a valid {typeof(T).Name}.", key);
        return value;
    }

    private static IReadOnlyList<OutlinePoint> ParseOutline(string text)
    {
        var points = new List<OutlinePoint>();
        foreach (var entry in text.Split(';'))
        {
            if (entry.Length == 0) continue;
            var parts = entry.Split(',');
            if (parts.Length != 2) throw new DomainValidationException("An outline entry must have two coordinates.", "outline");
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
                !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                throw new DomainValidationException("An outline coordinate is not a number.", "outline");
            points.Add(new OutlinePoint(x, y));
        }
        return points;
    }
}
