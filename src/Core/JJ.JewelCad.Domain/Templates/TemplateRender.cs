namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// One piece of generated metal: a labelled, closed mesh ready for the host to convert into a Brep.
///
/// The mesh is host-independent on purpose. The template layer never touches RhinoCommon, which is what lets every
/// template in the catalogue be built and measured in a test without Rhino installed.
/// </summary>
public sealed record TemplatePart(string PartLabel, SettingMesh Mesh)
{
    public double VolumeCubicMillimeters => Mesh.VolumeCubicMillimeters();
}

/// <summary>
/// The geometry a template produced, or the reasons it produced none.
///
/// A failed render carries <c>Parts == empty</c>. That is the contract that makes "a failed regeneration never destroys
/// existing geometry" enforceable: there is nothing in a failure that a caller could mistake for a replacement.
/// </summary>
public sealed class TemplateRenderResult
{
    public const int MaximumParts = 256;

    private readonly TemplatePart[] _parts;
    private readonly GeometryValidationIssue[] _issues;

    public TemplateRenderResult(
        string templateId,
        int templateVersion,
        TemplateEngine engine,
        bool succeeded,
        IReadOnlyList<TemplatePart> parts,
        IReadOnlyList<GeometryValidationIssue> issues,
        string engineVersion)
    {
        if ((templateId is null || string.IsNullOrWhiteSpace(templateId)))
            throw new DomainValidationException("A render result requires a template id.", nameof(templateId));
        TemplateId = templateId;
        TemplateVersion = templateVersion;
        Engine = engine;
        Succeeded = succeeded;
        _parts = parts?.ToArray() ?? Array.Empty<TemplatePart>();
        _issues = issues?.ToArray() ?? Array.Empty<GeometryValidationIssue>();
        EngineVersion = (engineVersion is null || string.IsNullOrWhiteSpace(engineVersion)) ? "template/1.0.0" : engineVersion;

        if (_parts.Length > MaximumParts)
            throw new DomainValidationException(
                $"A template cannot produce more than {MaximumParts} parts.", nameof(parts));

        if (succeeded)
        {
            foreach (var part in _parts)
            {
                if (part is null)
                    throw new DomainValidationException("A rendered part cannot be null.", nameof(parts));
                // A part that is not a closed manifold cannot become a Rhino solid, so a "successful" render containing
                // one would be a lie the host would discover later.
                if (!part.Mesh.IsClosedManifold())
                    throw new DomainValidationException(
                        $"Rendered part '{part.PartLabel}' is not a closed manifold; it cannot become a Rhino solid.",
                        nameof(parts));
            }
            if (_parts.Length == 0 && engine != TemplateEngine.ComponentAssembly)
                throw new DomainValidationException(
                    "A successful render must produce at least one part.", nameof(parts));
        }
    }

    public string TemplateId { get; }

    public int TemplateVersion { get; }

    public TemplateEngine Engine { get; }

    public bool Succeeded { get; }

    public IReadOnlyList<TemplatePart> Parts => Array.AsReadOnly((TemplatePart[])_parts.Clone());

    public IReadOnlyList<GeometryValidationIssue> Issues =>
        Array.AsReadOnly((GeometryValidationIssue[])_issues.Clone());

    public string EngineVersion { get; }

    public double TotalVolumeCubicMillimeters => _parts.Sum(part => part.VolumeCubicMillimeters);

    public int TriangleCount => _parts.Sum(part => part.Mesh.TriangleCount);

    public IReadOnlyList<GeometryValidationIssue> Errors =>
        _issues.Where(issue => issue.Severity == GeometryValidationSeverity.Error).ToArray();

    public static TemplateRenderResult Failure(string templateId, int version, TemplateEngine engine,
        string code, string message) =>
        new(templateId, version, engine, false, Array.Empty<TemplatePart>(),
            new[] { new GeometryValidationIssue(code, Truncate(message), GeometryValidationSeverity.Error) },
            "template/1.0.0");

    private static string Truncate(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";
}

/// <summary>
/// Builds the geometry for a template from a configuration.
///
/// One interface, three implementations, one per engine family:
///
///  * the ring renderer produces a <see cref="SettingMesh"/> by sweeping the ring profile, so a ring preview and a ring
///    ring-like solid are measured from the same mesh;
///  * the ornament renderer drives <c>OrnamentEngine</c>;
///  * the wristwear renderer drives <c>WristwearEngine</c>.
///
/// The component-assembly engine has no renderer here: it is resolved by the host against the Phase 12 library, because a
/// template cannot know which components an installation actually has.
/// </summary>
public interface ITemplateRenderer
{
    public TemplateEngine Engine { get; }

    /// <summary>Human-readable engine identifier recorded in the render result and in user strings.</summary>
    public string EngineVersion { get; }

    public TemplateRenderResult Render(JewelleryTemplate template, TemplateConfiguration configuration);
}

/// <summary>
/// A renderer that refuses an engine, for the case where the host is missing it. Present so a caller never has to branch
/// on null and forget to.
/// </summary>
public sealed class UnavailableTemplateRenderer : ITemplateRenderer
{
    public UnavailableTemplateRenderer(TemplateEngine engine, string reason)
    {
        Engine = engine;
        Reason = reason;
    }

    public TemplateEngine Engine { get; }

    public string EngineVersion => "unavailable/0";

    private string Reason { get; }

    public TemplateRenderResult Render(JewelleryTemplate template, TemplateConfiguration configuration) =>
        TemplateRenderResult.Failure(template.TemplateId, template.Metadata.Version, Engine,
            "template.engine.unavailable", Reason);
}
