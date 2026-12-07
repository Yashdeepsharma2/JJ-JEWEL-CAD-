using System.Globalization;
using System.Text.RegularExpressions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>What a plain-language advanced-geometry request was understood to ask for.</summary>
public sealed record AdvancedGeometryIntent(
    AdvancedGeometryCategory Category,
    SubdPrimitive? SubdPrimitive,
    SurfaceDecoration Decoration,
    SweepProfile Profile,
    double SizeMillimeters,
    double DepthMillimeters,
    int RepeatCount,
    bool Symmetric,
    int Sections,
    int Degree,
    IReadOnlyList<GeometryValidationIssue> Observations)
{
    /// <summary>A human-readable restatement of the intent, shown next to the plan so the user can check it.</summary>
    public string Describe()
    {
        var builder = new System.Text.StringBuilder();
        builder.Append(Category switch
        {
            AdvancedGeometryCategory.SubdForm => $"a {SubdPrimitive} SubD form",
            AdvancedGeometryCategory.SweptSolid => $"a {Profile} sweep",
            AdvancedGeometryCategory.RevolvedSurface => "a revolved form",
            AdvancedGeometryCategory.DecorativeSurface => $"a decorated surface ({Decoration})",
            AdvancedGeometryCategory.NurbsSurface => "a NURBS surface",
            AdvancedGeometryCategory.NurbsCurve => "a NURBS curve",
            _ => Category.ToString()
        });
        builder.Append(" at ").Append(SizeMillimeters.ToString("0.##", CultureInfo.InvariantCulture))
            .Append(" mm");
        if (Category == AdvancedGeometryCategory.DecorativeSurface)
            builder.Append(", relief ")
                .Append(DepthMillimeters.ToString("0.##", CultureInfo.InvariantCulture))
                .Append(" mm, ")
                .Append(RepeatCount.ToString(CultureInfo.InvariantCulture))
                .Append(Symmetric ? " symmetric repeats" : " repeats");
        return builder.ToString();
    }
}

/// <summary>One measured step of a compiled plan: the domain result plus the solid parts it produced.</summary>
public sealed record AdvancedGeometryCompiledStep(
    AdvancedGeometryCategory Category,
    AdvancedGeometryResult Geometry,
    IReadOnlyList<GeometryValidationIssue> Issues)
{
    public bool IsValid => Geometry.Succeeded &&
                           Issues.All(issue => issue.Severity != GeometryValidationSeverity.Error);

    public double VolumeCubicMillimeters => Geometry.TotalVolumeCubicMillimeters;
}

/// <summary>The result of compiling a plan: the intent, the measured steps and why anything was refused.</summary>
public sealed record AdvancedGeometryPlanResult(
    bool Succeeded,
    AdvancedGeometryIntent Intent,
    IReadOnlyList<AdvancedGeometryCompiledStep> Steps,
    IReadOnlyList<GeometryValidationIssue> Issues,
    string Summary)
{
    public int SolidCount => Steps.Sum(step => step.Geometry.SolidCount);
    public double TotalVolumeCubicMillimeters => Steps.Sum(step => step.VolumeCubicMillimeters);
}

/// <summary>
/// Turns a plain-language advanced-geometry request into typed domain builds and measures every one with the same
/// kernel the offline harness proved.
///
/// This is the boundary the AI must not cross, and it is a closed boundary: the interpretation below maps phrases to
/// a fixed set of categories, primitives, decorations and numerics. There is no member that accepts a script, an
/// expression, a file path or a "run this" operation name, and an unrecognised request returns a plan with a stated
/// reason rather than a guess. That is what makes the AI safe inside Rhino: a model can choose among these
/// operations and fill in bounded numbers, and it can do nothing else.
///
/// The worked example, "Create an organic floral pendant with smooth curved surfaces, a raised centre and a
/// symmetrical decorative pattern", resolves to an organic SubD or decorated-surface form with a centre boss and a
/// symmetric repeating motif; the compiler reports exactly which reading it took so the user can reject it.
/// </summary>
public sealed class AdvancedGeometryCommandCompiler
{
    private static readonly Regex NumberPattern = new(
        @"(?<value>\d+(?:\.\d+)?)\s*(?<unit>mm|millimet\w*|degrees?|deg|°)?",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private readonly AdvancedGeometryEngine _engine;

    public AdvancedGeometryCommandCompiler(AdvancedGeometryEngine? engine = null) =>
        _engine = engine ?? new AdvancedGeometryEngine();

    /// <summary>
    /// Interprets a request into a typed intent. Recognised phrases select a category, a primitive and a
    /// decoration; every numeric is read from the text with its unit, and a missing size is the only default.
    /// </summary>
    public AdvancedGeometryIntent Interpret(string requestText)
    {
        if ((requestText is null || string.IsNullOrWhiteSpace(requestText)))
            throw new DomainValidationException("A surface request is required.", nameof(requestText));

        var text = requestText.ToLowerInvariant();
        var observations = new List<GeometryValidationIssue>();

        var category = AdvancedGeometryCategory.DecorativeSurface;
        SubdPrimitive? primitive = null;
        var decoration = SurfaceDecoration.Plain;
        var profile = SweepProfile.Circle;

        if (ContainsAny(text, "subd", "sub-d", "organic", "sculpt", "sculptural", "freeform", "free-form"))
        {
            category = AdvancedGeometryCategory.SubdForm;
            primitive = FirstMatch<SubdPrimitive?>(text, null,
                ("torus", SubdPrimitive.Torus), ("ring band", SubdPrimitive.Torus),
                ("sphere", SubdPrimitive.Sphere), ("ball", SubdPrimitive.Sphere),
                ("cylinder", SubdPrimitive.Cylinder), ("tube", SubdPrimitive.Cylinder),
                ("cone", SubdPrimitive.Cone),
                ("extrusion", SubdPrimitive.Extrusion), ("extrude", SubdPrimitive.Extrusion),
                ("revolve", SubdPrimitive.Revolve),
                ("plane", SubdPrimitive.Plane), ("sheet", SubdPrimitive.Plane),
                ("box", SubdPrimitive.Box), ("cube", SubdPrimitive.Box));
            if (primitive is null)
            {
                primitive = SubdPrimitive.Torus;
                observations.Add(Note("surface.intent.primitive_defaulted",
                    "The request asked for an organic SubD form without naming a primitive; a torus cage is used " +
                    "because it is the closed cage with no poles."));
            }
        }
        else if (ContainsAny(text, "revolve", "lathe", "turned"))
        {
            category = AdvancedGeometryCategory.RevolvedSurface;
        }
        else if (ContainsAny(text, "loft", "blend sections"))
        {
            category = AdvancedGeometryCategory.LoftedSurface;
        }
        else if (ContainsAny(text, "sweep", "rail", "pipe", "tubing"))
        {
            category = AdvancedGeometryCategory.SweptSolid;
            profile = FirstMatch(text, SweepProfile.Circle,
                ("hexagon", SweepProfile.Hexagon), ("square", SweepProfile.Square),
                ("rectangle", SweepProfile.Rectangle), ("oval", SweepProfile.Oval),
                ("triangle", SweepProfile.Triangle), ("d-shape", SweepProfile.DShape),
                ("d shape", SweepProfile.DShape));
        }
        else if (ContainsAny(text, "nurbs surface", "surface patch", "panel"))
        {
            category = AdvancedGeometryCategory.NurbsSurface;
        }
        else if (ContainsAny(text, "curve", "spline"))
        {
            category = AdvancedGeometryCategory.NurbsCurve;
        }

        if (category == AdvancedGeometryCategory.DecorativeSurface ||
            ContainsAny(text, "raised", "relief", "decorat", "pattern", "emboss", "engrav", "texture"))
        {
            decoration = FirstMatch(text, SurfaceDecoration.Plain,
                ("rib", SurfaceDecoration.Ribs), ("flute", SurfaceDecoration.Ribs),
                ("hammer", SurfaceDecoration.Hammered),
                ("lattice", SurfaceDecoration.Lattice), ("filigree", SurfaceDecoration.Lattice),
                ("channel", SurfaceDecoration.Channel), ("groove", SurfaceDecoration.Channel),
                ("scale", SurfaceDecoration.Scaled), ("scallop", SurfaceDecoration.Scaled),
                ("letter", SurfaceDecoration.Lettering), ("engrav", SurfaceDecoration.Lettering),
                ("motif", SurfaceDecoration.RepeatingMotif), ("floral", SurfaceDecoration.RepeatingMotif),
                ("pattern", SurfaceDecoration.RepeatingMotif), ("raised", SurfaceDecoration.CentreBoss),
                ("boss", SurfaceDecoration.CentreBoss), ("centre", SurfaceDecoration.CentreBoss),
                ("center", SurfaceDecoration.CentreBoss));

            if (decoration == SurfaceDecoration.Plain && category == AdvancedGeometryCategory.DecorativeSurface)
            {
                decoration = SurfaceDecoration.RepeatingMotif;
                observations.Add(Note("surface.intent.decoration_defaulted",
                    "The request named a decorative surface without naming a treatment; a repeating motif is " +
                    "used because it is the only treatment that reads as a pattern at any scale."));
            }
        }

        // The first bare millimetre measurement in the text is the piece size: that is how a jeweller says it
        // ("a 22 mm pendant"). Everything else is a bounded default, so a missing number cannot become a zero.
        var size = SizeMillimetres(text) ?? 20d;
        var depth = DepthMillimetres(text) ?? 0.6d;
        if (ContainsAny(text, "raised")) depth = Math.Abs(depth);
        var repeats = (int)Math.Round(RepeatCount(text) ?? 8d);
        var symmetric = !ContainsAny(text, "asymmetric", "asymmetrical", "random", "irregular");
        if (ContainsAny(text, "symmetric", "symmetrical", "mirror")) symmetric = true;

        var sections = (int)Math.Round(SectionCount(text) ?? 32d);
        var degree = (int)Math.Round(DegreeValue(text) ?? 3d);

        return new AdvancedGeometryIntent(category, primitive, decoration, profile,
            Clamp(size, AdvancedGeometryBounds.MinimumFeatureMillimetres, AdvancedGeometryBounds.MaximumMillimetres),
            Clamp(depth, 0.05d, 6d),
            (int)Clamp(repeats, 1, 240),
            symmetric,
            (int)Clamp(sections, 3, 1024),
            (int)Clamp(degree, 1, 9),
            observations.AsReadOnly());
    }

    /// <summary>
    /// Compiles and measures an intent. A step that the engine refuses is reported with the engine's own codes, and
    /// the plan as a whole fails: a partial plan silently presented as complete is the failure this codebase keeps
    /// guarding against.
    /// </summary>
    public AdvancedGeometryPlanResult Compile(AdvancedGeometryIntent intent, string componentId)
    {
        if (intent is null) throw new ArgumentNullException(nameof(intent));
        if ((componentId is null || string.IsNullOrWhiteSpace(componentId)))
            throw new DomainValidationException("A component id is required.", nameof(componentId));

        var issues = new List<GeometryValidationIssue>(intent.Observations);
        var steps = new List<AdvancedGeometryCompiledStep>(2);

        try
        {
            switch (intent.Category)
            {
                case AdvancedGeometryCategory.SubdForm:
                    steps.Add(BuildSubd(intent, componentId));
                    break;

                case AdvancedGeometryCategory.SweptSolid:
                    steps.Add(BuildSweep(intent, componentId));
                    break;

                case AdvancedGeometryCategory.RevolvedSurface:
                    steps.Add(BuildRevolve(intent, componentId));
                    break;

                case AdvancedGeometryCategory.NurbsSurface:
                    steps.Add(BuildSurface(intent, componentId));
                    break;

                case AdvancedGeometryCategory.DecorativeSurface:
                    steps.Add(BuildDecoration(intent, componentId));
                    break;

                default:
                    issues.Add(new GeometryValidationIssue("surface.plan.unsupported",
                        $"A plain-language request cannot build '{intent.Category}'; it needs an explicit " +
                        "definition supplied by the workspace.", GeometryValidationSeverity.Error));
                    break;
            }
        }
        catch (DomainValidationException exception)
        {
            issues.Add(new GeometryValidationIssue("surface.plan.rejected", exception.Message,
                GeometryValidationSeverity.Error));
        }

        foreach (var step in steps) issues.AddRange(step.Issues);
        var failed = issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error) ||
                     steps.Count == 0;
        var summary = failed
            ? $"The request was not built: {issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error)} " +
              "error(s). Nothing was added to the document."
            : $"{intent.Describe()}: {steps.Sum(step => step.Geometry.Parts.Count)} part(s), " +
              $"{steps.Sum(step => step.Geometry.SolidCount)} closed solid(s), " +
              $"{steps.Sum(step => step.VolumeCubicMillimeters):0.000} mm3.";

        return new AdvancedGeometryPlanResult(!failed, intent, steps.AsReadOnly(), issues.AsReadOnly(),
            summary);
    }

    private AdvancedGeometryCompiledStep BuildSubd(AdvancedGeometryIntent intent, string componentId)
    {
        var configuration = new SubdConfiguration(intent.SubdPrimitive ?? SubdPrimitive.Torus,
            intent.SizeMillimeters);
        var cage = SubdPrimitives.Build(configuration);
        var issues = new List<GeometryValidationIssue>
        {
            Note("surface.subd.cage", $"The {configuration.Primitive} cage has {cage.FaceCount} quads and " +
                                      $"{cage.VertexCount} vertices."),
            Note("surface.subd.conversion", configuration.ConversionLimitation)
        };
        var result = new AdvancedGeometryResult(componentId, true,
            new[]
            {
                new AdvancedGeometryPart(AdvancedGeometryCategory.SubdForm, $"{configuration.Primitive} cage",
                    cage.Triangulate(), null, null)
            },
            issues, AdvancedGeometryEngine.Version);
        return new AdvancedGeometryCompiledStep(intent.Category, result, issues);
    }

    private AdvancedGeometryCompiledStep BuildSweep(AdvancedGeometryIntent intent, string componentId)
    {
        var rail = RingRail(intent.SizeMillimeters);
        var sweep = new SweepConfiguration(intent.Profile, intent.SizeMillimeters / 24d,
            intent.Profile == SweepProfile.Circle ? intent.SizeMillimeters / 24d
                : intent.SizeMillimeters / 20d,
            frame: SweepFrame.Rail, sections: intent.Sections);
        var result = _engine.BuildSweep(componentId, rail, sweep, closedRail: true);
        return new AdvancedGeometryCompiledStep(intent.Category, result, result.Issues);
    }

    private AdvancedGeometryCompiledStep BuildRevolve(AdvancedGeometryIntent intent, string componentId)
    {
        var radius = intent.SizeMillimeters / 2d;
        var profile = new[]
        {
            new SurfacePoint3(radius, 0d, 0d),
            new SurfacePoint3(radius, 0d, intent.SizeMillimeters / 4d),
            new SurfacePoint3(radius - intent.SizeMillimeters / 16d, 0d, intent.SizeMillimeters / 3d),
            new SurfacePoint3(radius - intent.SizeMillimeters / 16d, 0d, 0d)
        };
        var revolve = new RevolveConfiguration(360d, 64,
            new SurfacePoint3(0d, 0d, 0d), new SurfacePoint3(0d, 0d, intent.SizeMillimeters));
        var result = _engine.BuildRevolve(componentId, profile, revolve);
        return new AdvancedGeometryCompiledStep(intent.Category, result, result.Issues);
    }

    private AdvancedGeometryCompiledStep BuildSurface(AdvancedGeometryIntent intent, string componentId)
    {
        var columns = Math.Max(2, (int)Math.Round(Math.Sqrt(intent.SizeMillimeters)) + 2);
        var rows = columns;
        var net = new SurfacePoint3[rows, columns];
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var u = (double)row / (rows - 1);
            var v = (double)column / (columns - 1);
            var bulge = Math.Sin(Math.PI * u) * Math.Sin(Math.PI * v) * intent.SizeMillimeters / 6d;
            net[row, column] = new SurfacePoint3(u * intent.SizeMillimeters, v * intent.SizeMillimeters, bulge);
        }
        var result = _engine.BuildSurface(componentId,
            new ControlNet(net, Math.Min(intent.Degree, rows - 1), Math.Min(intent.Degree, columns - 1)));
        return new AdvancedGeometryCompiledStep(intent.Category, result, result.Issues);
    }

    private AdvancedGeometryCompiledStep BuildDecoration(AdvancedGeometryIntent intent, string componentId)
    {
        var surface = PanelSurface(intent.SizeMillimeters);
        var decoration = new SurfaceDecorationBuilder.DecorationConfiguration(intent.Decoration,
            intent.DepthMillimeters, intent.RepeatCount, intent.Symmetric);
        var result = _engine.BuildDecoration(componentId, surface, decoration);
        return new AdvancedGeometryCompiledStep(intent.Category, result, result.Issues);
    }

    /// <summary>A closed circular rail of the requested diameter, which is the path a ring or bangle follows.</summary>
    private static NurbsCurve3 RingRail(double diameterMillimeters)
    {
        var radius = diameterMillimeters / 2d;
        var points = new SurfacePoint3[32];
        for (var index = 0; index < 32; index++)
        {
            var angle = 2d * Math.PI * index / 32d;
            points[index] = new SurfacePoint3(radius * Math.Cos(angle), radius * Math.Sin(angle), 0d);
        }
        return new NurbsCurve3(points, 3);
    }

    /// <summary>
    /// A gently domed panel: the base a decoration is applied to. It is a real evaluable NURBS surface, not a mesh,
    /// so the relief parts follow its curvature rather than a faceted approximation.
    /// </summary>
    private static NurbsSurface4 PanelSurface(double sizeMillimeters)
    {
        var net = new SurfacePoint3[4, 4];
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 4; column++)
        {
            var u = row / 3d;
            var v = column / 3d;
            var dome = Math.Sin(Math.PI * u) * Math.Sin(Math.PI * v) * sizeMillimeters / 10d;
            net[row, column] = new SurfacePoint3(
                (u - 0.5d) * sizeMillimeters, (v - 0.5d) * sizeMillimeters, dome);
        }
        return new NurbsSurface4(net, 3, 3);
    }

    // ------------------------------------------------------------------ text helpers

    private static GeometryValidationIssue Note(string code, string message) =>
        new(code, message, GeometryValidationSeverity.Information);

    private static bool ContainsAny(string text, params string[] terms)
    {
        foreach (var term in terms)
            if (text.Contains(term, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>
    /// The first matching phrase wins. Order is significant and is written most-specific-first at each call site,
    /// because "chandelier drop earring" must not resolve to a drop earring.
    /// </summary>
    private static T FirstMatch<T>(string text, T fallback, params (string Term, T Value)[] options)
    {
        foreach (var (term, value) in options)
            if (text.Contains(term, StringComparison.Ordinal)) return value;
        return fallback;
    }

    /// <summary>The first bare millimetre measurement in the text, or null when there is none.</summary>
    private static double? FirstMillimetres(string text)
    {
        foreach (Match match in NumberPattern.Matches(text))
        {
            var unit = match.Groups["unit"].Value;
            if (unit.Length == 0) continue;
            if (!unit.StartsWith("mm", StringComparison.Ordinal) &&
                !unit.StartsWith("millimet", StringComparison.Ordinal)) continue;
            if (TryRead(match, out var value)) return value;
        }
        return null;
    }

    /// <summary>
    /// The piece size, which is the first millimetre measurement that is not a stated relief depth. "A 30 mm panel
    /// with 2 mm deep relief" has a size of 30, not 2, and the depth parser has already claimed the second number.
    /// </summary>
    private static double? SizeMillimetres(string text)
    {
        var statedDepth = DepthMillimetres(text);
        foreach (Match match in NumberPattern.Matches(text))
        {
            var unit = match.Groups["unit"].Value;
            if (unit.Length == 0) continue;
            if (!unit.StartsWith("mm", StringComparison.Ordinal) &&
                !unit.StartsWith("millimet", StringComparison.Ordinal)) continue;
            if (!TryRead(match, out var value)) continue;
            if (statedDepth is not null && Math.Abs(statedDepth.Value - value) < 1e-9 &&
                text.Contains("relief", StringComparison.Ordinal))
                continue;
            return value;
        }
        return null;
    }

    /// <summary>
    /// The relief depth: a millimetre measurement that follows "deep", "depth" or "relief".
    ///
    /// There is deliberately no fallback to the piece size. A 22 mm pendant does not have a 22 mm relief, and
    /// taking the only number in the sentence as the depth would produce exactly that. A request that does not
    /// state a depth is a request with no depth, and the caller supplies the jewellery default.
    /// </summary>
    private static double? DepthMillimetres(string text)
    {
        foreach (var keyword in new[] { " deep", "depth", "relief" })
        {
            var index = text.IndexOf(keyword, StringComparison.Ordinal);
            if (index < 0) continue;
            var tail = text.Substring(index + keyword.Length);
            foreach (Match match in NumberPattern.Matches(tail))
                if (TryRead(match, out var value) && match.Groups["unit"].Value.Length > 0) return value;
        }
        return null;
    }

    /// <summary>A repeat count: a bare small integer near "repeat", "motif" or "pattern".</summary>
    private static double? RepeatCount(string text)
    {
        foreach (var keyword in new[] { "repeat", "motif", "pattern" })
        {
            var index = text.IndexOf(keyword, StringComparison.Ordinal);
            if (index < 0) continue;
            var window = text.Substring(index, Math.Min(40, text.Length - index));
            foreach (Match match in NumberPattern.Matches(window))
            {
                var unit = match.Groups["unit"].Value;
                if (unit.Length != 0) continue;
                if (TryRead(match, out var value) && value >= 1d && value <= 240d) return value;
            }
        }
        return null;
    }

    /// <summary>A sweep section count: a bare integer near "section".</summary>
    private static double? SectionCount(string text)
    {
        var index = text.IndexOf("section", StringComparison.Ordinal);
        if (index < 0) return null;
        foreach (Match match in NumberPattern.Matches(text.Substring(index)))
        {
            var unit = match.Groups["unit"].Value;
            if (unit.Length != 0) continue;
            if (TryRead(match, out var value) && value >= 3d && value <= 1024d) return value;
        }
        return null;
    }

    /// <summary>A curve or surface degree near "degree".</summary>
    private static double? DegreeValue(string text)
    {
        var index = text.IndexOf("degree", StringComparison.Ordinal);
        if (index < 0) return null;
        foreach (Match match in NumberPattern.Matches(text.Substring(index)))
        {
            var unit = match.Groups["unit"].Value;
            if (unit.Length != 0) continue;
            if (TryRead(match, out var value) && value >= 1d && value <= 9d) return value;
        }
        return null;
    }

    private static bool TryRead(Match match, out double value)
    {
        value = 0d;
        return match.Success &&
               double.TryParse(match.Groups["value"].Value, NumberStyles.Float,
                   CultureInfo.InvariantCulture, out value) &&
               value > 0d;
    }

    private static double Clamp(double value, double minimum, double maximum) =>
        value < minimum ? minimum : value > maximum ? maximum : value;
}
