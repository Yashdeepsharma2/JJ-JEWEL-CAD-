using System.Globalization;
using System.Text;

namespace JJ.JewelCad.Domain;

/// <summary>
/// Line-oriented, culture-invariant text persistence for wristwear designs.
///
/// Written by hand for the same reason <see cref="OrnamentPersistence"/> is: the domain targets netstandard2.0
/// with no JSON dependency, and the domain layer is the one place a third-party parser is least welcome. Every
/// number is written with the invariant culture and round-trip formatting, so a design saved on a machine with
/// comma decimals reopens identically elsewhere.
///
/// <see cref="Deserialize"/> never throws for bad input - it returns null - because a corrupt file must not
/// crash the application or overwrite the design the user still has open. Every enum is stored by NAME, so a
/// future change to a member's ordinal cannot silently re-map a saved clasp into a different mechanism.
/// </summary>
public static class WristwearPersistence
{
    public const string Header = "jjjcad-wristwear/1";
    private const int MaximumPayloadLength = 4_194_304;

    public static string Serialize(WristwearDesign design)
    {
        if (design is null) throw new ArgumentNullException(nameof(design));
        var builder = new StringBuilder(2048);
        builder.Append(Header).Append('\n');
        builder.Append("design=").Append(Escape(design.DesignId)).Append('\n');
        builder.Append("name=").Append(Escape(design.Name)).Append('\n');
        builder.Append("category=").Append(design.Category).Append('\n');
        builder.Append("engine=").Append(Escape(WristwearEngine.Version)).Append('\n');
        builder.Append("notes=").Append(Escape(design.Notes ?? string.Empty)).Append('\n');

        foreach (var component in design.Components)
        {
            builder.Append("component=").Append(Escape(component.ComponentId)).Append('\n');
            builder.Append("displayName=").Append(Escape(component.DisplayName)).Append('\n');
            builder.Append("role=").Append(component.Role).Append('\n');
            builder.Append("parent=").Append(Escape(component.ParentComponentId ?? string.Empty)).Append('\n');
            builder.Append("gemstone=").Append(Escape(component.GemstoneId ?? string.Empty)).Append('\n');
            builder.Append("setting=").Append(Escape(component.SettingId ?? string.Empty)).Append('\n');
            AppendConfiguration(builder, component.Configuration);
            foreach (var attachment in component.Attachments)
            {
                builder.Append("attach=").Append(Escape(attachment.AttachmentId)).Append('|')
                    .Append(Escape(attachment.Label)).Append('|')
                    .Append(Number(attachment.AngleRadians)).Append('|')
                    .Append(Number(attachment.OffsetMillimeters)).Append('|')
                    .Append(attachment.Surface).Append('\n');
            }
            builder.Append("endcomponent\n");
        }

        foreach (var connection in design.Connections)
        {
            builder.Append("connection=").Append(Escape(connection.ConnectionId)).Append('|')
                .Append(Escape(connection.FromComponentId)).Append('|')
                .Append(Escape(connection.ToComponentId)).Append('|')
                .Append(connection.Kind).Append('|')
                .Append(Number(connection.ToleranceMillimeters)).Append('\n');
        }
        return builder.ToString();
    }

    /// <summary>Parses a design. Returns null for anything malformed rather than throwing.</summary>
    public static WristwearDesign? Deserialize(string? payload)
    {
        if (payload is null || string.IsNullOrWhiteSpace(payload) || payload.Length > MaximumPayloadLength) return null;
        var lines = payload.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length < 2 || !string.Equals(lines[0], Header, StringComparison.Ordinal)) return null;

        try
        {
            string? designId = null;
            string? name = null;
            WristwearCategory? category = null;
            string notes = string.Empty;
            var connections = new List<WristwearConnection>();
            var blocks = new List<List<string>>();
            var componentLines = new List<string>();

            foreach (var rawLine in lines)
            {
                if (rawLine.Length == 0) continue;
                if (string.Equals(rawLine, "endcomponent", StringComparison.Ordinal))
                {
                    blocks.Add(new List<string>(componentLines));
                    componentLines.Clear();
                    continue;
                }
                if (componentLines.Count > 0 || rawLine.StartsWith("component=", StringComparison.Ordinal))
                {
                    componentLines.Add(rawLine);
                    continue;
                }
                var separator = rawLine.IndexOf('=');
                if (separator <= 0) continue;
                var key = rawLine.Substring(0, separator);
                var value = rawLine.Substring(separator + 1);
                switch (key)
                {
                    case "design": designId = Unescape(value); break;
                    case "name": name = Unescape(value); break;
                    case "notes": notes = Unescape(value); break;
                    case "category":
                        if (!Enum.TryParse<WristwearCategory>(value, out var parsed) ||
                            !Enum.IsDefined(typeof(WristwearCategory), parsed)) return null;
                        category = parsed;
                        break;
                    case "connection":
                        if (!TryParseConnection(value, out var connection)) return null;
                        connections.Add(connection!);
                        break;
                }
            }

            if (designId is null || name is null || category is null) return null;
            var design = WristwearDesign.Create(name, category.Value, designId, notes);
            foreach (var block in blocks)
            {
                if (!TryParseComponent(block, out var component)) return null;
                design = design.Add(component!, "design.restored");
            }
            foreach (var connection in connections)
            {
                var (next, issues) = design.Connect(connection);
                if (issues.Count > 0) return null;
                design = next;
            }
            return design;
        }
        catch (DomainValidationException)
        {
            // A saved design that no longer satisfies the current rules is reported as unreadable rather than
            // being half-loaded; the caller keeps its old document.
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ components

    private static void AppendConfiguration(StringBuilder builder, IWristwearConfiguration configuration)
    {
        switch (configuration)
        {
            case BangleConfiguration bangle:
                builder.Append("config=BangleConfiguration\n");
                builder.Append("style=").Append(bangle.Style).Append('\n');
                AppendDimensions(builder, bangle.Dimensions);
                builder.Append("profile=").Append(bangle.Profile).Append('\n');
                builder.Append("segments=").Append(bangle.RadialSegments).Append('\n');
                builder.Append("closed=").Append(bangle.Closed ? '1' : '0').Append('\n');
                AppendOutline(builder, bangle.CustomProfile);
                break;
            case KadaConfiguration kada:
                builder.Append("config=KadaConfiguration\n");
                builder.Append("style=").Append(kada.Style).Append('\n');
                AppendDimensions(builder, kada.Dimensions);
                builder.Append("profile=").Append(kada.Profile).Append('\n');
                builder.Append("wall=").Append(Number(kada.WallThicknessMillimeters)).Append('\n');
                builder.Append("closed=").Append(kada.Closed ? '1' : '0').Append('\n');
                builder.Append("stones=").Append(kada.StoneCount).Append('\n');
                builder.Append("stoneDiameter=").Append(Number(kada.StoneDiameterMillimeters)).Append('\n');
                AppendOutline(builder, kada.CustomProfile);
                if (kada.Decoration is not null) AppendDecoration(builder, kada.Decoration);
                break;
            case BraceletConfiguration bracelet:
                builder.Append("config=BraceletConfiguration\n");
                builder.Append("style=").Append(bracelet.Style).Append('\n');
                builder.Append("sizing=").Append(Number(bracelet.Sizing.LengthMillimeters)).Append('|')
                    .Append(Number(bracelet.Sizing.WidthMillimeters)).Append('|')
                    .Append(Number(bracelet.Sizing.FitAllowanceMillimeters)).Append('\n');
                builder.Append("link=").Append(Number(bracelet.LinkLengthMillimeters)).Append('|')
                    .Append(Number(bracelet.LinkWidthMillimeters)).Append('|')
                    .Append(Number(bracelet.LinkThicknessMillimeters)).Append('|')
                    .Append(Number(bracelet.LinkPitchMillimeters)).Append('\n');
                builder.Append("rows=").Append(bracelet.Rows).Append('\n');
                builder.Append("stones=").Append(bracelet.StoneCount).Append('\n');
                builder.Append("stoneDiameter=").Append(Number(bracelet.StoneDiameterMillimeters)).Append('\n');
                builder.Append("bead=").Append(Number(bracelet.BeadDiameterMillimeters)).Append('\n');
                if (bracelet.Hinge is not null) AppendHinge(builder, bracelet.Hinge);
                if (bracelet.Clasp is not null) AppendClasp(builder, bracelet.Clasp);
                break;
            case HingeParameters hinge:
                builder.Append("config=HingeParameters\n");
                AppendHinge(builder, hinge);
                break;
            case LockingParameters clasp:
                builder.Append("config=LockingParameters\n");
                AppendClasp(builder, clasp);
                break;
            case DecorationParameters decoration:
                builder.Append("config=DecorationParameters\n");
                AppendDecoration(builder, decoration);
                break;
            default:
                builder.Append("config=Unknown\n");
                break;
        }
    }

    private static void AppendDimensions(StringBuilder builder, BandDimensions dimensions) =>
        builder.Append("dimensions=").Append(Number(dimensions.InnerDiameterMillimeters)).Append('|')
            .Append(Number(dimensions.WidthMillimeters)).Append('|')
            .Append(Number(dimensions.ThicknessMillimeters)).Append('|')
            .Append(Number(dimensions.OvalRatio)).Append('|')
            .Append(Number(dimensions.TaperRatio)).Append('\n');

    private static void AppendOutline(StringBuilder builder, IReadOnlyList<OutlinePoint>? outline)
    {
        if (outline is null || outline.Count == 0) return;
        builder.Append("outline=");
        for (var index = 0; index < outline.Count; index++)
        {
            if (index > 0) builder.Append(';');
            builder.Append(Number(outline[index].X)).Append(',').Append(Number(outline[index].Y));
        }
        builder.Append('\n');
    }

    private static void AppendHinge(StringBuilder builder, HingeParameters hinge) =>
        builder.Append("hinge=").Append(hinge.Mechanism).Append('|')
            .Append(Number(hinge.KnuckleDiameterMillimeters)).Append('|')
            .Append(Number(hinge.KnuckleLengthMillimeters)).Append('|')
            .Append(Number(hinge.PinDiameterMillimeters)).Append('|')
            .Append(hinge.KnuckleCount).Append('|')
            .Append(Number(hinge.OpeningAngleDegrees)).Append('|')
            .Append(Number(hinge.AlignmentToleranceMillimeters)).Append('|')
            .Append(Number(hinge.AxialClearanceMillimeters)).Append('|')
            .Append(Number(hinge.AxisAngleRadians)).Append('|')
            .Append(Number(hinge.LimitingAngleDegrees)).Append('\n');

    private static void AppendClasp(StringBuilder builder, LockingParameters clasp) =>
        builder.Append("clasp=").Append(clasp.Mechanism).Append('|')
            .Append(Number(clasp.BodyLengthMillimeters)).Append('|')
            .Append(Number(clasp.BodyWidthMillimeters)).Append('|')
            .Append(Number(clasp.BodyThicknessMillimeters)).Append('|')
            .Append(Number(clasp.AlignmentToleranceMillimeters)).Append('\n');

    private static void AppendDecoration(StringBuilder builder, DecorationParameters decoration) =>
        builder.Append("decoration=").Append(decoration.Pattern).Append('|')
            .Append(decoration.Surface).Append('|')
            .Append(Number(decoration.DepthMillimeters)).Append('|')
            .Append(decoration.RepeatCount).Append('|')
            .Append(Number(decoration.SpacingDegrees)).Append('|')
            .Append(decoration.Symmetric ? '1' : '0').Append('|')
            .Append(decoration.CarriesGemstones ? '1' : '0').Append('|')
            .Append(Number(decoration.GemstoneDiameterMillimeters)).Append('\n');

    // ------------------------------------------------------------------ parsing

    private static bool TryParseComponent(List<string> block, out WristwearComponent? component)
    {
        component = null;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var attachments = new List<WristwearAttachment>();
        var outline = new List<OutlinePoint>();

        foreach (var line in block)
        {
            var separator = line.IndexOf('=');
            if (separator <= 0) continue;
            var key = line.Substring(0, separator);
            var value = line.Substring(separator + 1);
            if (string.Equals(key, "attach", StringComparison.Ordinal))
            {
                if (!TryParseAttachment(value, out var attachment)) return false;
                attachments.Add(attachment!);
                continue;
            }
            if (string.Equals(key, "outline", StringComparison.Ordinal))
            {
                if (!TryParseOutline(value, outline)) return false;
                continue;
            }
            values[key] = value;
        }

        if (!values.TryGetValue("component", out var componentId) ||
            !values.TryGetValue("displayName", out var displayName) ||
            !values.TryGetValue("role", out var roleText) ||
            !values.TryGetValue("config", out var configText)) return false;
        if (!Enum.TryParse<WristwearComponentRole>(roleText, out var role) ||
            !Enum.IsDefined(typeof(WristwearComponentRole), role)) return false;

        IWristwearConfiguration configuration;
        switch (configText)
        {
            case "BangleConfiguration":
            {
                if (!values.TryGetValue("style", out var styleText) ||
                    !values.TryGetValue("dimensions", out var dimensionsText) ||
                    !values.TryGetValue("profile", out var profileText)) return false;
                if (!Enum.TryParse<BangleStyle>(styleText, out var style) ||
                    !Enum.TryParse<BandProfile>(profileText, out var profile)) return false;
                if (!TryParseDimensions(dimensionsText, out var dimensions)) return false;
                var segments = ReadInt(values, "segments", 64);
                var closed = ReadBool(values, "closed", true);
                configuration = new BangleConfiguration(style, dimensions!, profile, segments,
                    outline.Count >= 3 ? outline.AsReadOnly() : null, closed);
                break;
            }
            case "KadaConfiguration":
            {
                if (!values.TryGetValue("style", out var styleText) ||
                    !values.TryGetValue("dimensions", out var dimensionsText) ||
                    !values.TryGetValue("profile", out var profileText)) return false;
                if (!Enum.TryParse<KadaStyle>(styleText, out var style) ||
                    !Enum.TryParse<BandProfile>(profileText, out var profile)) return false;
                if (!TryParseDimensions(dimensionsText, out var dimensions)) return false;
                var wall = ReadNumber(values, "wall", 1.6d);
                var closed = ReadBool(values, "closed", true);
                var stones = ReadInt(values, "stones", 0);
                var stoneDiameter = ReadNumber(values, "stoneDiameter", 0d);
                DecorationParameters? decoration = null;
                if (values.TryGetValue("decoration", out var decorationText) &&
                    !TryParseDecoration(decorationText, out decoration)) return false;
                configuration = new KadaConfiguration(style, dimensions!, profile, wall, closed, decoration,
                    stones, stoneDiameter, outline.Count >= 3 ? outline.AsReadOnly() : null);
                break;
            }
            case "BraceletConfiguration":
            {
                if (!values.TryGetValue("style", out var styleText) ||
                    !Enum.TryParse<BraceletStyle>(styleText, out var style)) return false;
                if (!values.TryGetValue("sizing", out var sizingText) ||
                    !TryParseBraceletSizing(sizingText, out var sizing)) return false;
                var link = new[] { 5d, 3d, 1.2d, 4.2d };
                if (values.TryGetValue("link", out var linkText))
                {
                    var parts = linkText.Split('|');
                    if (parts.Length != 4) return false;
                    for (var index = 0; index < 4; index++)
                        if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture,
                                out link[index])) return false;
                }
                HingeParameters? hinge = null;
                if (values.TryGetValue("hinge", out var hingeText) && !TryParseHinge(hingeText, out hinge))
                    return false;
                LockingParameters? clasp = null;
                if (values.TryGetValue("clasp", out var claspText) && !TryParseClasp(claspText, out clasp))
                    return false;
                configuration = new BraceletConfiguration(style, sizing!,
                    link[0], link[1], link[2], link[3],
                    ReadInt(values, "rows", 1), ReadInt(values, "stones", 0),
                    ReadNumber(values, "stoneDiameter", 0d), clasp, hinge,
                    ReadNumber(values, "bead", 0d));
                break;
            }
            case "HingeParameters":
            {
                if (!values.TryGetValue("hinge", out var hingeText) ||
                    !TryParseHinge(hingeText, out var hinge)) return false;
                configuration = hinge!;
                break;
            }
            case "LockingParameters":
            {
                if (!values.TryGetValue("clasp", out var claspText) ||
                    !TryParseClasp(claspText, out var clasp)) return false;
                configuration = clasp!;
                break;
            }
            case "DecorationParameters":
            {
                if (!values.TryGetValue("decoration", out var decorationText) ||
                    !TryParseDecoration(decorationText, out var decoration)) return false;
                configuration = decoration!;
                break;
            }
            default:
                return false;
        }

        var parent = values.TryGetValue("parent", out var parentText) && parentText.Length > 0
            ? Unescape(parentText)
            : null;
        var gemstone = values.TryGetValue("gemstone", out var gemstoneText) && gemstoneText.Length > 0
            ? Unescape(gemstoneText)
            : null;
        var setting = values.TryGetValue("setting", out var settingText) && settingText.Length > 0
            ? Unescape(settingText)
            : null;

        component = new WristwearComponent(Unescape(componentId), Unescape(displayName), role, configuration,
            attachments.AsReadOnly(), gemstone, setting, parent);
        return true;
    }

    private static bool TryParseAttachment(string value, out WristwearAttachment? attachment)
    {
        attachment = null;
        var parts = value.Split('|');
        if (parts.Length != 5) return false;
        if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var angle) ||
            !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var offset))
            return false;
        if (!Enum.TryParse<BandSurface>(parts[4], out var surface) ||
            !Enum.IsDefined(typeof(BandSurface), surface)) return false;
        attachment = new WristwearAttachment(Unescape(parts[0]), Unescape(parts[1]), angle, offset, surface);
        return true;
    }

    private static bool TryParseOutline(string value, List<OutlinePoint> outline)
    {
        foreach (var pair in value.Split(';'))
        {
            if (pair.Length == 0) continue;
            var coordinates = pair.Split(',');
            if (coordinates.Length != 2) return false;
            if (!double.TryParse(coordinates[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
                !double.TryParse(coordinates[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                return false;
            outline.Add(new OutlinePoint(x, y));
        }
        return true;
    }

    private static bool TryParseDimensions(string value, out BandDimensions? dimensions)
    {
        dimensions = null;
        var parts = value.Split('|');
        if (parts.Length != 5) return false;
        var numbers = new double[5];
        for (var index = 0; index < 5; index++)
            if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture,
                    out numbers[index])) return false;
        dimensions = new BandDimensions(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]);
        return true;
    }

    private static bool TryParseBraceletSizing(string value, out BraceletSizing? sizing)
    {
        sizing = null;
        var parts = value.Split('|');
        if (parts.Length != 3) return false;
        var numbers = new double[3];
        for (var index = 0; index < 3; index++)
            if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture,
                    out numbers[index])) return false;
        // Stored in the order (length, width, fit allowance) because that is how a specification reads; the
        // BraceletSizing constructor takes (length, fit allowance, width), so the middle two are swapped here
        // rather than at every call site.
        sizing = new BraceletSizing(numbers[0], numbers[2], numbers[1]);
        return true;
    }

    private static bool TryParseHinge(string value, out HingeParameters? hinge)
    {
        hinge = null;
        var parts = value.Split('|');
        if (parts.Length != 10) return false;
        if (!Enum.TryParse<HingeMechanism>(parts[0], out var mechanism) ||
            !Enum.IsDefined(typeof(HingeMechanism), mechanism)) return false;
        var numbers = new double[9];
        for (var index = 0; index < 9; index++)
            if (!double.TryParse(parts[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture,
                    out numbers[index])) return false;
        hinge = new HingeParameters(mechanism, numbers[0], numbers[1], numbers[2], (int)numbers[3],
            numbers[4], numbers[5], numbers[6], numbers[7], numbers[8]);
        return true;
    }

    private static bool TryParseClasp(string value, out LockingParameters? clasp)
    {
        clasp = null;
        var parts = value.Split('|');
        if (parts.Length != 5) return false;
        if (!Enum.TryParse<LockingMechanism>(parts[0], out var mechanism) ||
            !Enum.IsDefined(typeof(LockingMechanism), mechanism)) return false;
        var numbers = new double[4];
        for (var index = 0; index < 4; index++)
            if (!double.TryParse(parts[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture,
                    out numbers[index])) return false;
        clasp = new LockingParameters(mechanism, numbers[0], numbers[1], numbers[2], numbers[3]);
        return true;
    }

    private static bool TryParseDecoration(string value, out DecorationParameters? decoration)
    {
        decoration = null;
        var parts = value.Split('|');
        if (parts.Length != 8) return false;
        if (!Enum.TryParse<DecorationPattern>(parts[0], out var pattern) ||
            !Enum.IsDefined(typeof(DecorationPattern), pattern)) return false;
        if (!Enum.TryParse<BandSurface>(parts[1], out var surface) ||
            !Enum.IsDefined(typeof(BandSurface), surface)) return false;
        if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var depth) ||
            !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var repeatCount) ||
            !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var spacing) ||
            !double.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out var stoneDiameter))
            return false;
        decoration = new DecorationParameters(pattern, surface, depth, repeatCount, spacing,
            parts[5] == "1", parts[6] == "1", stoneDiameter);
        return true;
    }

    private static bool TryParseConnection(string value, out WristwearConnection? connection)
    {
        connection = null;
        var parts = value.Split('|');
        if (parts.Length != 5) return false;
        if (!Enum.TryParse<WristwearJoinKind>(parts[3], out var kind) ||
            !Enum.IsDefined(typeof(WristwearJoinKind), kind)) return false;
        if (!double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var tolerance))
            return false;
        connection = new WristwearConnection(Unescape(parts[0]), Unescape(parts[1]), Unescape(parts[2]),
            kind, tolerance);
        return true;
    }

    // ------------------------------------------------------------------ helpers

    private static int ReadInt(Dictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var text) &&
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed : fallback;

    private static double ReadNumber(Dictionary<string, string> values, string key, double fallback) =>
        values.TryGetValue(key, out var text) &&
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed : fallback;

    private static bool ReadBool(Dictionary<string, string> values, string key, bool fallback) =>
        values.TryGetValue(key, out var text) ? text == "1" : fallback;

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Escapes the three characters that would break the line format. Everything else is left readable so a
    /// saved design can be inspected by eye.
    /// </summary>
    private static string Escape(string value)
    {
        if (value.Length == 0) return value;
        return value.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("|", "\\p");
    }

    private static string Unescape(string value)
    {
        if (value.IndexOf('\\') < 0) return value;
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character != '\\' || index + 1 >= value.Length)
            {
                builder.Append(character);
                continue;
            }
            index++;
            builder.Append(value[index] switch
            {
                'n' => '\n',
                'p' => '|',
                _ => value[index]
            });
        }
        return builder.ToString();
    }
}
