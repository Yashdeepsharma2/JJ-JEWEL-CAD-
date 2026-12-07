using System.Globalization;
using System.Text;

namespace JJ.JewelCad.Domain;

/// <summary>
/// Line-oriented, culture-invariant text serialization for ornament designs. Written by hand because the domain targets
/// netstandard2.0 with no JSON dependency. <see cref="Deserialize"/> never throws for bad input: it returns null so a
/// corrupt file cannot crash the application or destroy a good design.
/// </summary>
public static class OrnamentPersistence
{
    public const string Header = "jjjcad-ornament/1";
    private const int MaximumPayloadLength = 2_097_152;

    public static string Serialize(OrnamentDesign design)
    {
        if (design is null) throw new ArgumentNullException(nameof(design));
        var builder = new StringBuilder(1024);
        builder.Append(Header).Append('\n');
        builder.Append("design=").Append(Escape(design.DesignId)).Append('\n');
        builder.Append("name=").Append(Escape(design.Name)).Append('\n');
        builder.Append("category=").Append(design.Category).Append('\n');
        builder.Append("revision=").Append(design.Revision.ToString(CultureInfo.InvariantCulture)).Append('\n');
        builder.Append("notes=").Append(Escape(design.Notes ?? string.Empty)).Append('\n');

        foreach (var component in design.Components)
        {
            builder.Append("component=").Append(Escape(component.ComponentId)).Append('\n');
            builder.Append("displayName=").Append(Escape(component.DisplayName)).Append('\n');
            builder.Append("role=").Append(component.Role).Append('\n');
            builder.Append("side=").Append(component.Side).Append('\n');
            builder.Append("gemstone=").Append(Escape(component.GemstoneId ?? string.Empty)).Append('\n');
            builder.Append("setting=").Append(Escape(component.SettingId ?? string.Empty)).Append('\n');
            builder.Append("parent=").Append(Escape(component.ParentComponentId ?? string.Empty)).Append('\n');
            AppendConfiguration(builder, component.Configuration);
            foreach (var attachment in component.Attachments)
            {
                builder.Append("attach=").Append(Escape(attachment.Name)).Append('|')
                    .Append(attachment.Role).Append('|')
                    .Append(attachment.XMillimeters.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(attachment.YMillimeters.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(attachment.ZMillimeters.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(attachment.AxisX.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(attachment.AxisY.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(attachment.AxisZ.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                    .Append(attachment.ClearanceRadiusMillimeters.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }
            builder.Append("endcomponent\n");
        }

        foreach (var connection in design.Connections)
        {
            builder.Append("connection=").Append(Escape(connection.FromComponentId)).Append('|')
                .Append(Escape(connection.FromAttachment)).Append('|')
                .Append(Escape(connection.ToComponentId)).Append('|')
                .Append(Escape(connection.ToAttachment)).Append('|')
                .Append(connection.ClaspStyle?.ToString() ?? string.Empty).Append('\n');
        }
        return builder.ToString();
    }

    /// <summary>Parses a design. Returns null for anything malformed rather than throwing.</summary>
    public static OrnamentDesign? Deserialize(string? payload)
    {
        if ((payload is null || string.IsNullOrWhiteSpace(payload)) || payload.Length > MaximumPayloadLength) return null;
        var lines = payload.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length < 2 || !string.Equals(lines[0], Header, StringComparison.Ordinal)) return null;

        try
        {
            string? designId = null;
            string? name = null;
            OrnamentCategory? category = null;
            var connections = new List<OrnamentConnection>();
            var componentLines = new List<string>();
            var blocks = new List<List<string>>();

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
                    case "category":
                        if (!Enum.TryParse<OrnamentCategory>(value, out var parsedCategory)) return null;
                        category = parsedCategory;
                        break;
                    case "connection":
                        if (!TryParseConnection(value, out var connection)) return null;
                        connections.Add(connection!);
                        break;
                }
            }

            if (designId is null || name is null || category is null) return null;
            var design = OrnamentDesign.Create(name, category.Value, designId);
            foreach (var block in blocks)
            {
                if (!TryParseComponent(block, out var component)) return null;
                design = design.Add(component!, "design.restored");
            }
            foreach (var connection in connections)
            {
                var (next, issues) = design.Connect(connection);
                // A restore that cannot re-establish a join keeps the design and skips that join; it never aborts the load.
                if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error)) continue;
                design = next;
            }
            return design;
        }
        catch (DomainValidationException) { return null; }
        catch (ArgumentException) { return null; }
        catch (FormatException) { return null; }
        catch (OverflowException) { return null; }
    }

    private static bool TryParseComponent(IReadOnlyList<string> lines, out OrnamentComponent? component)
    {
        component = null;
        string? componentId = null, displayName = null, gemstone = null, setting = null, parent = null;
        OrnamentComponentRole? role = null;
        OrnamentSide? side = null;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var attachments = new List<AttachmentPoint>();

        foreach (var line in lines)
        {
            var separator = line.IndexOf('=');
            if (separator <= 0) continue;
            var key = line.Substring(0, separator);
            var value = line.Substring(separator + 1);
            switch (key)
            {
                case "component": componentId = Unescape(value); break;
                case "displayName": displayName = Unescape(value); break;
                case "role":
                    if (!Enum.TryParse<OrnamentComponentRole>(value, out var parsedRole)) return false;
                    role = parsedRole;
                    break;
                case "side":
                    if (!Enum.TryParse<OrnamentSide>(value, out var parsedSide)) return false;
                    side = parsedSide;
                    break;
                case "gemstone": gemstone = Unescape(value); break;
                case "setting": setting = Unescape(value); break;
                case "parent": parent = Unescape(value); break;
                case "attach":
                    if (!TryParseAttachment(value, out var attachment)) return false;
                    attachments.Add(attachment!);
                    break;
                default: values[key] = value; break;
            }
        }

        if (componentId is null || displayName is null || role is null || side is null) return false;
        if (!TryBuildConfiguration(values, out var configuration)) return false;
        component = new OrnamentComponent(componentId, displayName, role.Value, side.Value, configuration!,
            attachments.ToArray(),
            (gemstone is null || string.IsNullOrEmpty(gemstone)) ? null : gemstone,
            (setting is null || string.IsNullOrEmpty(setting)) ? null : setting,
            (parent is null || string.IsNullOrEmpty(parent)) ? null : parent);
        return true;
    }

    private static bool TryBuildConfiguration(IReadOnlyDictionary<string, string> values, out IOrnamentConfiguration? configuration)
    {
        configuration = null;
        if (!values.TryGetValue("configFamily", out var family)) return false;
        var dimensions = new OrnamentDimensions(
            Number(values, "width", 12d), Number(values, "height", 18d),
            Number(values, "thickness", 1.2d), Number(values, "wall", 0.8d),
            Number(values, "profileRadius", 0.4d));

        switch (family)
        {
            case "earring":
                if (!values.TryGetValue("style", out var earringStyle) ||
                    !Enum.TryParse<EarringStyle>(earringStyle, out var earringStyleValue)) return false;
                var back = EarringBackStyle.PushBack;
                if (values.TryGetValue("backStyle", out var backText) &&
                    Enum.TryParse<EarringBackStyle>(backText, out var parsedBack)) back = parsedBack;
                configuration = new EarringConfiguration(earringStyleValue, dimensions, back, OrnamentSide.Left,
                    Count(values, "stoneCount"), Number(values, "stoneDiameter", 4.5d),
                    Flag(values, "dropConnector"), Flag(values, "decorativeFrame"),
                    Number(values, "postLength", 10.5d), Number(values, "hoopDiameter", 22d));
                return true;
            case "pendant":
                if (!values.TryGetValue("style", out var pendantStyle) ||
                    !Enum.TryParse<PendantStyle>(pendantStyle, out var pendantStyleValue)) return false;
                configuration = new PendantConfiguration(pendantStyleValue, dimensions,
                    Count(values, "stoneCount"), Number(values, "stoneDiameter", 5d),
                    Flag(values, "hollow"), Number(values, "cavityDepth", 1.2d),
                    Number(values, "bailInner", 4d), Number(values, "bailWire", 0.9d),
                    Flag(values, "raisedBezel"), Flag(values, "recessedCentre"),
                    values.TryGetValue("text", out var text) ? Unescape(text) : null);
                return true;
            case "necklace":
                if (!values.TryGetValue("style", out var necklaceStyle) ||
                    !Enum.TryParse<NecklaceStyle>(necklaceStyle, out var necklaceStyleValue)) return false;
                var clasp = ClaspStyle.SpringRing;
                if (values.TryGetValue("clasp", out var claspText) &&
                    Enum.TryParse<ClaspStyle>(claspText, out var parsedClasp)) clasp = parsedClasp;
                configuration = new NecklaceConfiguration(necklaceStyleValue,
                    Number(values, "length", 450d), Number(values, "linkLength", 4d),
                    Number(values, "linkWidth", 2.6d), Number(values, "linkThickness", 0.8d),
                    Number(values, "linkPitch", 3d), Count(values, "figaroRepeat", 4),
                    Flag(values, "addClasp", true), clasp, Flag(values, "hollowLinks"),
                    Count(values, "beadCount"), Number(values, "beadDiameter", 6d));
                return true;
            case "connector":
                if (!values.TryGetValue("style", out var claspStyle) ||
                    !Enum.TryParse<ClaspStyle>(claspStyle, out var claspStyleValue)) return false;
                configuration = new ConnectorConfiguration(claspStyleValue,
                    Number(values, "wire", 0.9d), Number(values, "outer", 6d), Number(values, "gap", 1.2d),
                    Flag(values, "springLoaded"), null);
                return true;
            default:
                return false;
        }
    }

    private static void AppendConfiguration(StringBuilder builder, IOrnamentConfiguration configuration)
    {
        switch (configuration)
        {
            case EarringConfiguration earring:
                builder.Append("configFamily=earring\n");
                builder.Append("style=").Append(earring.Style).Append('\n');
                builder.Append("backStyle=").Append(earring.BackStyle).Append('\n');
                AppendDimensions(builder, earring.Dimensions);
                AppendNumber(builder, "stoneDiameter", earring.StoneDiameterMillimeters);
                AppendNumber(builder, "postLength", earring.PostLengthMillimeters);
                AppendNumber(builder, "hoopDiameter", earring.HoopDiameterMillimeters);
                AppendCount(builder, "stoneCount", earring.StoneCount);
                AppendFlag(builder, "dropConnector", earring.AddDropConnector);
                AppendFlag(builder, "decorativeFrame", earring.AddDecorativeFrame);
                break;
            case PendantConfiguration pendant:
                builder.Append("configFamily=pendant\n");
                builder.Append("style=").Append(pendant.Style).Append('\n');
                AppendDimensions(builder, pendant.Dimensions);
                AppendNumber(builder, "stoneDiameter", pendant.StoneDiameterMillimeters);
                AppendNumber(builder, "cavityDepth", pendant.CavityDepthMillimeters);
                AppendNumber(builder, "bailInner", pendant.BailInnerDiameterMillimeters);
                AppendNumber(builder, "bailWire", pendant.BailWireMillimeters);
                AppendCount(builder, "stoneCount", pendant.StoneCount);
                AppendFlag(builder, "hollow", pendant.HollowConstruction);
                AppendFlag(builder, "raisedBezel", pendant.RaisedBezel);
                AppendFlag(builder, "recessedCentre", pendant.RecessedCentre);
                if (!(pendant.InitialText is null || string.IsNullOrEmpty(pendant.InitialText)))
                    builder.Append("text=").Append(Escape(pendant.InitialText)).Append('\n');
                break;
            case NecklaceConfiguration necklace:
                builder.Append("configFamily=necklace\n");
                builder.Append("style=").Append(necklace.Style).Append('\n');
                builder.Append("clasp=").Append(necklace.Clasp).Append('\n');
                AppendNumber(builder, "length", necklace.LengthMillimeters);
                AppendNumber(builder, "linkLength", necklace.LinkLengthMillimeters);
                AppendNumber(builder, "linkWidth", necklace.LinkWidthMillimeters);
                AppendNumber(builder, "linkThickness", necklace.LinkThicknessMillimeters);
                AppendNumber(builder, "linkPitch", necklace.LinkPitchMillimeters);
                AppendNumber(builder, "beadDiameter", necklace.BeadDiameterMillimeters);
                AppendCount(builder, "figaroRepeat", necklace.FigureEightRepeat);
                AppendCount(builder, "beadCount", necklace.BeadCount);
                AppendFlag(builder, "addClasp", necklace.AddClasp);
                AppendFlag(builder, "hollowLinks", necklace.HollowLinks);
                break;
            case ConnectorConfiguration connector:
                builder.Append("configFamily=connector\n");
                builder.Append("style=").Append(connector.Style).Append('\n');
                AppendNumber(builder, "wire", connector.WireDiameterMillimeters);
                AppendNumber(builder, "outer", connector.OuterDiameterMillimeters);
                AppendNumber(builder, "gap", connector.GapMillimeters);
                AppendFlag(builder, "springLoaded", connector.SpringLoaded);
                break;
        }
    }

    private static void AppendDimensions(StringBuilder builder, OrnamentDimensions dimensions)
    {
        AppendNumber(builder, "width", dimensions.WidthMillimeters);
        AppendNumber(builder, "height", dimensions.HeightMillimeters);
        AppendNumber(builder, "thickness", dimensions.ThicknessMillimeters);
        AppendNumber(builder, "wall", dimensions.WallThicknessMillimeters);
        AppendNumber(builder, "profileRadius", dimensions.ProfileRadiusMillimeters);
    }

    private static void AppendNumber(StringBuilder builder, string key, double value) =>
        builder.Append(key).Append('=').Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');

    private static void AppendCount(StringBuilder builder, string key, int value) =>
        builder.Append(key).Append('=').Append(value.ToString(CultureInfo.InvariantCulture)).Append('\n');

    private static void AppendFlag(StringBuilder builder, string key, bool value) =>
        builder.Append(key).Append('=').Append(value ? '1' : '0').Append('\n');

    private static double Number(IReadOnlyDictionary<string, string> values, string key, double fallback = 0d) =>
        values.TryGetValue(key, out var text) &&
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
        Guard.IsFiniteValue(parsed)
            ? parsed
            : fallback;

    private static int Count(IReadOnlyDictionary<string, string> values, string key, int fallback = 0) =>
        values.TryGetValue(key, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    private static bool Flag(IReadOnlyDictionary<string, string> values, string key, bool fallback = false) =>
        values.TryGetValue(key, out var text) ? text == "1" : fallback;

    private static bool TryParseAttachment(string value, out AttachmentPoint? attachment)
    {
        attachment = null;
        var parts = SplitEscaped(value, '|');
        if (parts.Length != 9) return false;
        if (!Enum.TryParse<OrnamentComponentRole>(parts[1], out var role)) return false;
        if (!TryNumber(parts[2], out var x) || !TryNumber(parts[3], out var y) || !TryNumber(parts[4], out var z)) return false;
        if (!TryNumber(parts[5], out var ax) || !TryNumber(parts[6], out var ay) || !TryNumber(parts[7], out var az)) return false;
        if (!TryNumber(parts[8], out var clearance)) return false;
        try
        {
            attachment = new AttachmentPoint(Unescape(parts[0]), role, x, y, z, ax, ay, az, clearance);
            return true;
        }
        catch (DomainValidationException) { return false; }
    }

    private static bool TryParseConnection(string value, out OrnamentConnection? connection)
    {
        connection = null;
        var parts = SplitEscaped(value, '|');
        if (parts.Length < 4) return false;
        ClaspStyle? clasp = null;
        if (parts.Length >= 5 && !string.IsNullOrEmpty(parts[4]))
        {
            if (!Enum.TryParse<ClaspStyle>(parts[4], out var parsed)) return false;
            clasp = parsed;
        }
        try
        {
            connection = new OrnamentConnection(Unescape(parts[0]), Unescape(parts[1]),
                Unescape(parts[2]), Unescape(parts[3]), clasp);
            return true;
        }
        catch (DomainValidationException) { return false; }
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && Guard.IsFiniteValue(value);

    /// <summary>Splits on a separator while honouring backslash escapes, so a name may contain the separator.</summary>
    private static string[] SplitEscaped(string value, char separator)
    {
        var parts = new List<string>();
        var builder = new StringBuilder();
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character == '\\' && index + 1 < value.Length)
            {
                builder.Append(character).Append(value[index + 1]);
                index++;
                continue;
            }
            if (character == separator) { parts.Add(builder.ToString()); builder.Clear(); continue; }
            builder.Append(character);
        }
        parts.Add(builder.ToString());
        return parts.ToArray();
    }

    internal static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("=", "\\e").Replace("|", "\\p");

    internal static string Unescape(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\' && index + 1 < value.Length)
            {
                index++;
                builder.Append(value[index] switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    'e' => '=',
                    'p' => '|',
                    '\\' => '\\',
                    _ => value[index]
                });
                continue;
            }
            builder.Append(value[index]);
        }
        return builder.ToString();
    }
}
