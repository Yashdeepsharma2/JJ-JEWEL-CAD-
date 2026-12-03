namespace JJ.JewelCad.Domain.Templates;

/// <summary>What the installation and the open document can actually do, supplied by the caller.</summary>
/// <param name="Engines">The engines this host can drive. A plugin missing the wristwear engine must not accept a bangle
/// template and fail three dialogs later.</param>
/// <param name="ComponentVersions">Component id to the highest version available locally. A template requiring version 3
/// of a component that is present at version 2 cannot be satisfied, and silently falling back to version 2 would change
/// the design.</param>
/// <param name="DocumentUnit">The open document's unit, or null when no document is open.</param>
/// <param name="ApplicationVersion">The running application's build number.</param>
/// <param name="HasOpenDocument">Whether a document is available to generate into.</param>
public sealed record TemplateHostCapabilities(
    IReadOnlyCollection<TemplateEngine> Engines,
    IReadOnlyDictionary<string, int> ComponentVersions,
    string? DocumentUnit,
    int ApplicationVersion,
    bool HasOpenDocument)
{
    /// <summary>An installation that can drive every engine and has every component at any version. Used by tests and by
    /// the catalogue's own self-check, never by the running application.</summary>
    public static TemplateHostCapabilities Permissive { get; } = new(
        Array.AsReadOnly(Enum.GetValues(typeof(TemplateEngine)).Cast<TemplateEngine>().ToArray()),
        new Dictionary<string, int>(StringComparer.Ordinal),
        "millimeter",
        int.MaxValue,
        HasOpenDocument: true);
}

/// <summary>One reason a template is or is not usable, with the text a user will read.</summary>
public sealed record TemplateCompatibilityIssue(
    string Code,
    string Message,
    TemplateCompatibility Severity);

/// <summary>The full compatibility verdict for one template against one host.</summary>
public sealed class TemplateCompatibilityReport
{
    private readonly TemplateCompatibilityIssue[] _issues;

    public TemplateCompatibilityReport(string templateId, TemplateCompatibility status,
        IReadOnlyList<TemplateCompatibilityIssue> issues, IReadOnlyList<string> resolvedDependencies)
    {
        TemplateId = templateId;
        Status = status;
        _issues = issues?.ToArray() ?? Array.Empty<TemplateCompatibilityIssue>();
        ResolvedDependencies = resolvedDependencies ?? Array.Empty<string>();
    }

    public string TemplateId { get; }

    public TemplateCompatibility Status { get; }

    public IReadOnlyList<TemplateCompatibilityIssue> Issues => Array.AsReadOnly((TemplateCompatibilityIssue[])_issues.Clone());

    /// <summary>Dependencies that were satisfied, so a details page can show "uses these parts" with a tick.</summary>
    public IReadOnlyList<string> ResolvedDependencies { get; }

    public bool CanStart => Status is TemplateCompatibility.Compatible or TemplateCompatibility.CompatibleWithWarnings;

    public IReadOnlyList<TemplateCompatibilityIssue> Errors =>
        _issues.Where(issue => issue.Severity == TemplateCompatibility.Incompatible).ToArray();

    /// <summary>The single most useful sentence for a disabled Start button.</summary>
    public string? BlockingReason => Errors.FirstOrDefault()?.Message;
}

/// <summary>
/// Decides whether a template can run against a host and a document.
///
/// The rule this class holds: a template is stopped *before* the user configures it, and always with a specific reason.
/// "This template needs component prong-round v3; you have v2" is fixable by the user. "Generation failed" is not.
///
/// Every check returns an issue rather than throwing, and severity distinguishes "cannot run" from "will run, but you
/// should know".
/// </summary>
public static class TemplateCompatibilityChecker
{
    public static TemplateCompatibilityReport Check(JewelleryTemplate template, TemplateHostCapabilities host)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (host is null) throw new ArgumentNullException(nameof(host));

        var issues = new List<TemplateCompatibilityIssue>();
        var resolved = new List<string>();

        // 1. The template must be structurally valid at all.
        if (!template.IsValid)
        {
            foreach (var error in template.Validate()
                         .Where(issue => issue.Severity == GeometryValidationSeverity.Error)
                         .Take(4))
                issues.Add(new TemplateCompatibilityIssue("template.invalid", error.Message,
                    TemplateCompatibility.Invalid));
            return new TemplateCompatibilityReport(template.TemplateId, TemplateCompatibility.Invalid,
                issues.AsReadOnly(), resolved.AsReadOnly());
        }

        // 2. Application version. A template written for a newer build may declare parameters this build cannot feed to
        //    its engine, so starting it would produce geometry from a subset of the intended values.
        if (template.Metadata.MinimumApplicationVersion > host.ApplicationVersion)
            issues.Add(new TemplateCompatibilityIssue("template.version.application",
                $"This template needs application build {template.Metadata.MinimumApplicationVersion} or later; " +
                $"this is build {host.ApplicationVersion}.",
                TemplateCompatibility.Incompatible));

        // 3. Engine availability.
        if (template.Metadata.Kind != TemplateKind.Workflow && !host.Engines.Contains(template.Engine))
            issues.Add(new TemplateCompatibilityIssue("template.engine.unavailable",
                $"This template needs the {Describe(template.Engine)} engine, which this Rhino plugin build does not " +
                "provide. Update the plugin to use it.",
                TemplateCompatibility.Incompatible));

        // 4. Document presence and unit.
        if (!host.HasOpenDocument)
            issues.Add(new TemplateCompatibilityIssue("template.document.none",
                "Open a document in Rhino 8 before starting a design from a template.",
                TemplateCompatibility.Incompatible));
        else if (!string.Equals(host.DocumentUnit, template.RequiredUnit, StringComparison.OrdinalIgnoreCase))
            issues.Add(new TemplateCompatibilityIssue("template.document.unit",
                $"This template is dimensioned in {template.RequiredUnit}, but the open document is in " +
                $"{host.DocumentUnit ?? "an unknown unit"}. Convert the document or use a template for its unit: a " +
                "20 mm ring in an inch document would build roughly 25 times too large.",
                TemplateCompatibility.Incompatible));

        // 5. Dependencies. Engine dependencies were covered by the host capability check; components and units here.
        foreach (var dependency in template.Dependencies)
        {
            switch (dependency.Kind)
            {
                case TemplateDependencyKind.Component:
                {
                    var required = ParseVersion(dependency.MinimumVersion);
                    if (!host.ComponentVersions.TryGetValue(dependency.Reference, out var available))
                    {
                        var message =
                            $"This template uses the component '{dependency.Reference}', which is not in your library.";
                        if (dependency.IsOptional)
                            issues.Add(new TemplateCompatibilityIssue("template.component.missing_optional",
                                message + " It is optional, so the design will start without it.",
                                TemplateCompatibility.CompatibleWithWarnings));
                        else
                            issues.Add(new TemplateCompatibilityIssue("template.component.missing", message,
                                TemplateCompatibility.Incompatible));
                        break;
                    }

                    if (required is { } minimum && available < minimum)
                    {
                        var message =
                            $"This template needs '{dependency.Reference}' version {minimum} or later; version " +
                            $"{available} is installed. Update the component library before starting this design.";
                        issues.Add(new TemplateCompatibilityIssue("template.component.version", message,
                            dependency.IsOptional
                                ? TemplateCompatibility.CompatibleWithWarnings
                                : TemplateCompatibility.Incompatible));
                        break;
                    }

                    resolved.Add($"{dependency.Reference}@{available}");
                    break;
                }

                case TemplateDependencyKind.Unit:
                    if (!string.Equals(dependency.Reference, template.RequiredUnit, StringComparison.OrdinalIgnoreCase))
                        issues.Add(new TemplateCompatibilityIssue("template.dependency.unit_mismatch",
                            $"The template declares unit dependency '{dependency.Reference}' but its dimensions are in " +
                            $"{template.RequiredUnit}.",
                            TemplateCompatibility.Incompatible));
                    else
                        resolved.Add($"unit:{dependency.Reference}");
                    break;

                case TemplateDependencyKind.Engine:
                    if (Enum.TryParse<TemplateEngine>(dependency.Reference, ignoreCase: true, out var engine) &&
                        host.Engines.Contains(engine))
                        resolved.Add($"engine:{engine}");
                    break;
            }
        }

        // 6. Workflow steps may name templates that must exist. A workflow pointing at a template from a newer version
        //    is a dead end the user would only discover mid-sequence.
        foreach (var step in template.Workflow)
        {
            if (step.TemplateIdToStart is null) continue;
            issues.Add(new TemplateCompatibilityIssue("template.workflow.reference",
                $"Step '{step.Title}' starts template '{step.TemplateIdToStart}'; confirm it is present before following " +
                "this workflow.",
                TemplateCompatibility.CompatibleWithWarnings));
        }

        var status = issues.Any(issue => issue.Severity is TemplateCompatibility.Incompatible
                or TemplateCompatibility.Invalid)
            ? (issues.Any(issue => issue.Severity == TemplateCompatibility.Invalid)
                ? TemplateCompatibility.Invalid
                : TemplateCompatibility.Incompatible)
            : issues.Count > 0
                ? TemplateCompatibility.CompatibleWithWarnings
                : TemplateCompatibility.Compatible;

        return new TemplateCompatibilityReport(template.TemplateId, status, issues.AsReadOnly(),
            resolved.AsReadOnly());
    }

    private static int? ParseVersion(string? text) =>
        int.TryParse(text, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var version) && version > 0
            ? version
            : null;

    private static string Describe(TemplateEngine engine) => engine switch
    {
        TemplateEngine.RingDesign => "ring design",
        TemplateEngine.Ornament => "earring, pendant and necklace",
        TemplateEngine.Wristwear => "bangle, kada and bracelet",
        _ => "component assembly"
    };
}
