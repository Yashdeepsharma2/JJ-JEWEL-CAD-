using System.Globalization;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>One compiled plan step: the domain component it produces plus any engine issues it raised.</summary>
public sealed record OrnamentCompiledStep(
    OrnamentCommand Command,
    OrnamentComponent Component,
    OrnamentGenerationResult Geometry,
    IReadOnlyList<GeometryValidationIssue> Issues)
{
    public bool IsValid => Geometry.IsValid && Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);
}

/// <summary>The result of compiling a typed plan: the design to show the user and the reason if it cannot be used.</summary>
public sealed record OrnamentCommandPlanResult(
    bool Succeeded,
    OrnamentCommandPlan Plan,
    OrnamentDesign? Design,
    IReadOnlyList<OrnamentCompiledStep> Steps,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string Summary);

/// <summary>
/// Compiles an allow-listed ornament plan into real domain components and measures every step with the engine.
/// This is the boundary the AI never crosses: it can propose a typed plan (for example "18 mm drop earrings with oval
/// gemstones, decorative connectors, push-back fittings"), and this compiler either produces a validated design or a
/// list of concrete reasons why not. It cannot emit geometry, a script, or an unknown operation.
/// </summary>
public sealed class OrnamentCommandCompiler
{
    private readonly OrnamentEngine _engine;

    public OrnamentCommandCompiler(OrnamentEngine? engine = null) => _engine = engine ?? OrnamentEngine.CreateDefault();

    /// <summary>
    /// Compiles and validates a plan. The returned design is only produced when every step generated a valid solid
    /// that passed the engine's geometric checks.
    /// </summary>
    public OrnamentCommandPlanResult Compile(OrnamentCommandPlan plan)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        var issues = new List<GeometryValidationIssue>();
        var steps = new List<OrnamentCompiledStep>(plan.Commands.Count);
        var design = OrnamentDesign.Create($"Plan {plan.PlanId.Substring(0, 8)}", plan.Category, plan.DesignId);

        foreach (var command in plan.Commands)
        {
            if (!TryBuildComponent(command, plan.Category, out var component, out var error))
            {
                issues.Add(new GeometryValidationIssue(
                    "ornament.plan.command_invalid", error!, GeometryValidationSeverity.Error, command.TargetComponentId));
                continue;
            }

            var generated = _engine.Generate(component!);
            var stepIssues = generated.Result.Issues.ToList();
            steps.Add(new OrnamentCompiledStep(command, component!, generated.Result, stepIssues));
            issues.AddRange(stepIssues);
            if (generated.Succeeded && generated.Result.IsValid)
                design = design.Add(component!);
            else
                issues.Add(new GeometryValidationIssue(
                    "ornament.plan.geometry_invalid",
                    $"Step '{command.Kind}' did not produce a valid solid; it was left out of the design.",
                    GeometryValidationSeverity.Error, command.TargetComponentId));
        }

        var failed = issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error);
        var valid = !failed ? design : null;
        var summary = failed
            ? $"The plan was rejected: {issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error)} error(s)."
            : $"The plan produced {steps.Count} component(s), " +
              $"{steps.Sum(step => step.Geometry.Parts.Count)} solid part(s) and " +
              $"{steps.Sum(step => step.Geometry.MetalVolumeCubicMillimeters):0.000} mm3 of metal.";
        return new OrnamentCommandPlanResult(!failed, plan, valid, steps.AsReadOnly(), issues.AsReadOnly(), summary);
    }

    /// <summary>
    /// Parses a plain-language request into a plan. Deliberately rule-based and closed: an unrecognised phrase fails the
    /// request rather than inventing geometry, and every phrase maps to a known style or a numeric measurement.
    /// </summary>
    public OrnamentCommandPlan Interpret(string requestText, string designId, string requestedBy, OrnamentCategory? expectedCategory = null)
    {
        if ((requestText is null || string.IsNullOrWhiteSpace(requestText)))
            throw new DomainValidationException("A request is required.", nameof(requestText));
        var text = requestText.ToLowerInvariant();
        var commands = new List<OrnamentCommand>();
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var flags = new Dictionary<string, bool>(StringComparer.Ordinal);

        OrnamentCategory category;
        OrnamentCommandKind kind;
        if (text.Contains("earring", StringComparison.Ordinal))
        {
            category = OrnamentCategory.Earring;
            kind = OrnamentCommandKind.CreateEarring;
            // Order matters: the more specific construction wins, so "chandelier drop" is a chandelier.
            parameters["style"] = FirstMatch(text, "Stud",
                ("chandelier", "Chandelier"), ("jhumka", "Jhumka"), ("huggie", "Huggie"), ("hoop", "Hoop"),
                ("cuff", "EarCuff"), ("dangle", "Dangle"), ("drop", "Drop"), ("cluster", "Cluster"));
            parameters["back"] = FirstMatch(text, "PushBack",
                ("screw", "ScrewBack"), ("lever", "LeverBack"), ("butterfly", "ButterflyBack"), ("push", "PushBack"));
            if (ContainsAny(text, "decorative connector", "decorative connectors"))
                flags["dropConnector"] = true;
        }
        else if (text.Contains("necklace", StringComparison.Ordinal) || text.Contains("chain", StringComparison.Ordinal))
        {
            category = OrnamentCategory.Necklace;
            kind = OrnamentCommandKind.CreateNecklace;
            parameters["style"] = FirstMatch(text, "Cable",
                ("figaro", "Figaro"), ("curb", "Curb"), ("snake", "Snake"), ("box", "Box"),
                ("rope", "Rope"), ("ball", "Ball"), ("bead", "BeadNecklace"), ("link", "LinkChain"));
            if (ContainsAny(text, "clasp", "lobster", "spring ring", "toggle"))
                flags["addClasp"] = true;
            if (text.Contains("lobster", StringComparison.Ordinal)) parameters["clasp"] = "Lobster";
            else if (text.Contains("toggle", StringComparison.Ordinal)) parameters["clasp"] = "Toggle";
            else if (ContainsAny(text, "box clasp")) parameters["clasp"] = "Box";
        }
        else if (text.Contains("pendant", StringComparison.Ordinal) || text.Contains("locket", StringComparison.Ordinal))
        {
            category = OrnamentCategory.Pendant;
            kind = OrnamentCommandKind.CreatePendant;
            parameters["style"] = FirstMatch(text, "Solitaire",
                ("photo locket", "PhotoLocket"), ("heart locket", "HeartLocket"), ("locket", "HeartLocket"),
                ("halo", "Halo"), ("initial", "Initial"), ("floral", "Floral"), ("geometric", "Geometric"),
                ("religious", "ReligiousSymbol"), ("name", "Name"), ("heart", "HeartLocket"));
            if (ContainsAny(text, "locket", "hollow")) flags["hollow"] = true;
        }
        else
        {
            throw new DomainValidationException(
                "The request does not name an earring, pendant or necklace. Nothing was planned.",
                nameof(requestText));
        }

        if (expectedCategory is not null && expectedCategory != category)
            throw new DomainValidationException(
                $"The request describes a {category}, not a {expectedCategory}. Nothing was planned.", nameof(requestText));

        // A height in millimetres, e.g. "18 mm". The first measurement becomes the controlling dimension.
        var millimetres = ExtractFirstMeasurement(text);
        if (millimetres is not null) parameters["height"] = millimetres;

        if (ContainsAny(text, "oval")) parameters["stoneShape"] = "Oval";
        else if (ContainsAny(text, "round", "brilliant")) parameters["stoneShape"] = "Round";
        else if (ContainsAny(text, "pear")) parameters["stoneShape"] = "Pear";
        else if (ContainsAny(text, "marquise")) parameters["stoneShape"] = "Marquise";
        else if (ContainsAny(text, "emerald cut")) parameters["stoneShape"] = "Emerald";

        var stoneCount = ExtractStoneCount(text);
        if (stoneCount is not null) counts["stoneCount"] = stoneCount.Value;

        if (ContainsAny(text, "pair", "pairs", "both ears")) flags["pair"] = true;
        if (ContainsAny(text, "beam", "mirror", "symmetric")) flags["symmetric"] = true;
        if (ContainsAny(text, "needs a clasp", "with a clasp")) flags["addClasp"] = true;

        commands.Add(new OrnamentCommand(kind, Guid.NewGuid().ToString("N"), parameters, counts, flags));
        return new OrnamentCommandPlan(Guid.NewGuid().ToString("N"), designId, category, commands, requestedBy);
    }

    private static bool ContainsAny(string text, params string[] needles) =>
        needles.Any(needle => text.Contains(needle, StringComparison.Ordinal));

    /// <summary>Returns the value for the first phrase found in <paramref name="text"/>, in the order given.</summary>
    private static string FirstMatch(string text, string fallback, params (string Phrase, string Value)[] candidates)
    {
        foreach (var candidate in candidates)
            if (text.Contains(candidate.Phrase, StringComparison.Ordinal))
                return candidate.Value;
        return fallback;
    }

    private static string? ExtractFirstMeasurement(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            if (!char.IsDigit(text[index]))
            {
                index++;
                continue;
            }
            var start = index;
            while (index < text.Length && (char.IsDigit(text[index]) || text[index] == '.')) index++;
            var number = text.Substring(start, index - start);
            // Only accept a number that is immediately followed by a millimetre unit, so an address or a style
            // number is never mistaken for a dimension.
            var rest = text.Substring(index).TrimStart();
            if (rest.StartsWith("mm", StringComparison.Ordinal) ||
                rest.StartsWith("millimetre", StringComparison.Ordinal))
            {
                if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
                    value is >= 1 and <= 300)
                    return value.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }
        return null;
    }

    private static int? ExtractStoneCount(string text)
    {
        var words = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["single"] = 1, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
            ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10
        };
        foreach (var pair in words)
            if (text.Contains(pair.Key + " stone", StringComparison.Ordinal) ||
                text.Contains(pair.Key + " stones", StringComparison.Ordinal) ||
                text.Contains(pair.Key + " gemstone", StringComparison.Ordinal) ||
                text.Contains(pair.Key + " gemstones", StringComparison.Ordinal))
                return pair.Value;
        return null;
    }

    private bool TryBuildComponent(OrnamentCommand command, OrnamentCategory category,
        out OrnamentComponent? component, out string? error)
    {
        component = null;
        error = null;
        try
        {
            var dimensions = BuildDimensions(command, category);
            switch (command.Kind)
            {
                case OrnamentCommandKind.CreateEarring:
                {
                    var style = ParseStyle(command.Text("style"), EarringStyle.Stud);
                    var back = ParseStyle(command.Text("back"), EarringBackStyle.PushBack);
                    var configuration = new EarringConfiguration(style, dimensions, back,
                        command.Flag("pair", false) ? OrnamentSide.Left : OrnamentSide.Centre,
                        command.Count("stoneCount", 1), command.Number("stoneDiameter", 4.5),
                        command.Flag("dropConnector", false), command.Flag("decorativeFrame", false),
                        command.Number("postLength", 10.5), command.Number("hoopDiameter", 22),
                        ParseSeat(command.Text("stoneShape")));
                    component = new OrnamentComponent(command.TargetComponentId,
                        $"{style} earring", OrnamentComponentRole.Body, configuration.Side, configuration);
                    return true;
                }
                case OrnamentCommandKind.CreatePendant:
                {
                    var style = ParseStyle(command.Text("style"), PendantStyle.Solitaire);
                    var configuration = new PendantConfiguration(style, dimensions,
                        command.Count("stoneCount", 1), command.Number("stoneDiameter", 5),
                        command.Flag("hollow", false), command.Number("cavityDepth", 1.2),
                        command.Number("bailInner", 4), command.Number("bailWire", 0.9),
                        command.Flag("raisedBezel", true), command.Flag("hollow", false), command.Text("text"),
                        ParseSeat(command.Text("stoneShape")));
                    component = new OrnamentComponent(command.TargetComponentId,
                        $"{style} pendant", OrnamentComponentRole.Body, OrnamentSide.Centre, configuration);
                    return true;
                }
                case OrnamentCommandKind.CreateNecklace:
                {
                    var style = ParseStyle(command.Text("style"), NecklaceStyle.Cable);
                    var configuration = new NecklaceConfiguration(style,
                        command.Number("length", 450), command.Number("linkLength", 4),
                        command.Number("linkWidth", 2.6), command.Number("linkThickness", 0.8),
                        command.Number("linkPitch", 3), command.Count("figaroRepeat", 4),
                        command.Flag("addClasp", false), ParseStyle(command.Text("clasp"), ClaspStyle.SpringRing),
                        command.Flag("hollowLinks", false), command.Count("beadCount", 72),
                        command.Number("beadDiameter", 6));
                    component = new OrnamentComponent(command.TargetComponentId,
                        $"{style} necklace", OrnamentComponentRole.Link, OrnamentSide.Centre, configuration);
                    return true;
                }
                case OrnamentCommandKind.CreateClasp:
                {
                    var configuration = new ConnectorConfiguration(
                        ParseStyle(command.Text("style"), ClaspStyle.SpringRing),
                        command.Number("wireDiameter", 0.9), command.Number("outerDiameter", 6),
                        command.Number("gap", 1.2), command.Flag("springLoaded", true), command.Text("engraving"));
                    component = new OrnamentComponent(command.TargetComponentId,
                        $"{configuration.Style} clasp", OrnamentComponentRole.Clasp, OrnamentSide.Centre, configuration);
                    return true;
                }
                default:
                    error = $"The command '{command.Kind}' cannot create geometry on its own; it needs an existing part.";
                    return false;
            }
        }
        catch (DomainValidationException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private static OrnamentDimensions BuildDimensions(OrnamentCommand command, OrnamentCategory category)
    {
        var defaults = OrnamentDimensions.Default(category);
        var height = command.Number("height", defaults.HeightMillimeters);
        // A single stated measurement controls height; keep the category's own width/height proportion. Scaling the
        // width *by* the ratio would make an 18 mm earring 8 mm wide instead of 12 mm.
        var proportionalWidth = command.Parameters.ContainsKey("height")
            ? height * defaults.WidthMillimeters / defaults.HeightMillimeters
            : defaults.WidthMillimeters;
        return new OrnamentDimensions(
            command.Number("width", proportionalWidth),
            height,
            command.Number("thickness", defaults.ThicknessMillimeters),
            command.Number("wall", defaults.WallThicknessMillimeters),
            command.Number("profileRadius", defaults.ProfileRadiusMillimeters));
    }

    /// <summary>
    /// Maps a stated stone shape to a seat the generators can build. A shape with no seat implementation resolves to
    /// round rather than pretending to be modelled; <see cref="OrnamentCommandCompiler"/> rejects nothing here because a
    /// round seat is still a correct, if less specific, interpretation of "gemstone".
    /// </summary>
    private static StoneSeatShape ParseSeat(string? name) =>
        ParseStyle(name, StoneSeatShape.Round);

    private static T ParseStyle<T>(string? name, T fallback) where T : struct, Enum =>
        !(name is null || string.IsNullOrWhiteSpace(name)) && Enum.TryParse<T>(name, ignoreCase: true, out var value) ? value : fallback;
}
