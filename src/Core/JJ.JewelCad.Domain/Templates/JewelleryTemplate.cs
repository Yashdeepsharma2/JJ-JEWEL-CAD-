namespace JJ.JewelCad.Domain.Templates;

/// <summary>
/// A template's declared dependency on something that must exist for it to generate.
///
/// Modelled explicitly rather than as a string list because the three kinds fail differently and must be reported
/// differently: a missing component means this installation cannot build the piece, a missing engine means the plugin is
/// too old, and a unit mismatch means the document is in inches.
/// </summary>
public sealed record TemplateDependency(
    TemplateDependencyKind Kind,
    string Reference,
    string? MinimumVersion = null,
    bool IsOptional = false)
{
    public string? Validate()
    {
        if (!Enum.IsDefined(typeof(TemplateDependencyKind), Kind))
            return "A template dependency has an unsupported kind.";
        if ((Reference is null || string.IsNullOrWhiteSpace(Reference)))
            return "A template dependency requires a reference.";
        return null;
    }

    public override string ToString() => $"{Kind}:{Reference}{(MinimumVersion is null ? string.Empty : "@" + MinimumVersion)}";
}

/// <summary>What a template can require before it will generate.</summary>
public enum TemplateDependencyKind
{
    /// <summary>A Phase 12 library component, by id and minimum version.</summary>
    Component = 0,

    /// <summary>An engine that must be available. <see cref="TemplateDependency.Reference"/> names the
    /// <see cref="TemplateEngine"/>.</summary>
    Engine = 1,

    /// <summary>A document unit the template's dimensions assume.</summary>
    Unit = 2
}

/// <summary>
/// One step of a <see cref="TemplateKind.Workflow"/> template.
///
/// A workflow template produces no geometry itself: it sequences the parametric, geometry and assembly templates a user
/// should work through. Modelling it as data rather than as C# means the sequence can be reviewed and tested without a
/// build, and a new workflow does not need a new class.
/// </summary>
public sealed record TemplateWorkflowStep(
    string StepId,
    string Title,
    string Instruction,
    string? TemplateIdToStart = null)
{
    public string? Validate()
    {
        if ((StepId is null || string.IsNullOrWhiteSpace(StepId))) return "A workflow step requires an id.";
        if ((Title is null || string.IsNullOrWhiteSpace(Title))) return "A workflow step requires a title.";
        if ((Instruction is null || string.IsNullOrWhiteSpace(Instruction))) return "A workflow step requires an instruction.";
        return null;
    }
}

/// <summary>
/// One jewellery template.
///
/// The definition holds three things and no geometry: who it is (<see cref="Metadata"/>), what can be configured
/// (<see cref="Configuration"/> at defaults), and how to build it (<see cref="Engine"/>, <see cref="RingStyle"/> or
/// <see cref="ComponentNodeRecipes"/>, and <see cref="Dependencies"/>).
///
/// Geometry is produced on demand by the engine the template names, which lives on the correct side of the IPC
/// boundary. Keeping a mesh on the template would make a 60-template browser hold 60 meshes in memory and would let the
/// template and the engine disagree about what a parameter means.
/// </summary>
public sealed class JewelleryTemplate
{
    public const int MaximumWorkflowSteps = 24;
    public const int MaximumComponentRecipes = 64;

    private readonly TemplateDependency[] _dependencies;
    private readonly TemplateWorkflowStep[] _workflow;
    private readonly ComponentTemplateRecipe[] _componentRecipes;

    public JewelleryTemplate(
        TemplateMetadata metadata,
        TemplateConfiguration configuration,
        IEnumerable<TemplateDependency>? dependencies = null,
        IEnumerable<TemplateWorkflowStep>? workflow = null,
        IEnumerable<ComponentTemplateRecipe>? componentRecipes = null,
        string? requiredUnit = null,
        string? notes = null)
    {
        Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));

        _dependencies = (dependencies ?? Array.Empty<TemplateDependency>()).ToArray();
        foreach (var dependency in _dependencies)
        {
            var error = dependency?.Validate();
            if (error is not null) throw new DomainValidationException(error, nameof(dependencies));
        }

        _workflow = (workflow ?? Array.Empty<TemplateWorkflowStep>()).ToArray();
        if (_workflow.Length > MaximumWorkflowSteps)
            throw new DomainValidationException(
                $"A workflow template cannot exceed {MaximumWorkflowSteps} steps.", nameof(workflow));
        foreach (var step in _workflow)
        {
            var error = step?.Validate();
            if (error is not null) throw new DomainValidationException(error, nameof(workflow));
        }
        if (_workflow.Length > 0 && metadata.Kind != TemplateKind.Workflow)
            throw new DomainValidationException(
                "Only a workflow template may declare workflow steps.", nameof(workflow));
        if (metadata.Kind == TemplateKind.Workflow && _workflow.Length == 0)
            throw new DomainValidationException(
                "A workflow template must declare at least one step.", nameof(workflow));

        _componentRecipes = (componentRecipes ?? Array.Empty<ComponentTemplateRecipe>()).ToArray();
        if (_componentRecipes.Length > MaximumComponentRecipes)
            throw new DomainValidationException(
                $"A template cannot reference more than {MaximumComponentRecipes} components.",
                nameof(componentRecipes));
        if (metadata.Engine == TemplateEngine.ComponentAssembly && _componentRecipes.Length == 0)
            throw new DomainValidationException(
                "An assembly template must reference at least one component.", nameof(componentRecipes));
        if (metadata.Engine != TemplateEngine.ComponentAssembly && _componentRecipes.Length > 0)
            throw new DomainValidationException(
                "Only a component-assembly template may carry component recipes.", nameof(componentRecipes));

        RequiredUnit = (requiredUnit is null || string.IsNullOrWhiteSpace(requiredUnit)) ? "millimeter" : Guard.Required(requiredUnit, nameof(requiredUnit), 40);
        Notes = (notes is null || string.IsNullOrWhiteSpace(notes)) ? null : Guard.Required(notes, nameof(notes), 2000);
    }

    public TemplateMetadata Metadata { get; }

    /// <summary>The configuration at its declared defaults. A live design holds its own copy, so editing a design can
    /// never change the template it came from.</summary>
    public TemplateConfiguration Configuration { get; }

    public IReadOnlyList<TemplateDependency> Dependencies => Array.AsReadOnly((TemplateDependency[])_dependencies.Clone());

    public IReadOnlyList<TemplateWorkflowStep> Workflow => Array.AsReadOnly((TemplateWorkflowStep[])_workflow.Clone());

    public IReadOnlyList<ComponentTemplateRecipe> ComponentRecipes =>
        Array.AsReadOnly((ComponentTemplateRecipe[])_componentRecipes.Clone());

    /// <summary>The document unit the template's dimensions assume. Converting is the document adapter's job, not the
    /// template's, but a template that assumed millimetres into an inch document silently builds a 25x piece.</summary>
    public string RequiredUnit { get; }

    public string? Notes { get; }

    public TemplateEngine Engine => Metadata.Engine;

    public string TemplateId => Metadata.TemplateId;

    /// <summary>The parameters grouped for the editor, in display order.</summary>
    public IReadOnlyList<TemplateParameterGroup> ParameterGroups() =>
        Configuration.Parameters
            .Select(parameter => parameter.Schema.Group)
            .Distinct()
            .OrderBy(group => group)
            .ToArray();

    /// <summary>
    /// Structural validation of the template itself.
    ///
    /// Returns issues rather than throwing so the browser can list a malformed template as invalid instead of failing to
    /// load the whole catalogue — the same reasoning that made the Phase 12 library skip a corrupt entry and keep the
    /// rest.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        void Error(string code, string message) =>
            issues.Add(new GeometryValidationIssue(code, Truncate(message), GeometryValidationSeverity.Error));
        void Warning(string code, string message) =>
            issues.Add(new GeometryValidationIssue(code, Truncate(message), GeometryValidationSeverity.Warning));

        if (Metadata.Category == TemplateCategory.Custom && Metadata.Engine == TemplateEngine.RingDesign)
            Warning("template.category.engine_mismatch",
                "A custom template drives the ring engine; the browser will file it under Custom but it is still a ring.");

        foreach (var dependency in _dependencies)
        {
            if (dependency.Kind != TemplateDependencyKind.Engine) continue;
            if (!Enum.TryParse<TemplateEngine>(dependency.Reference, ignoreCase: true, out var required))
                Error("template.dependency.unknown_engine",
                    $"The template requires engine '{dependency.Reference}', which is not a known engine.");
            else if (required != Metadata.Engine && Metadata.Kind != TemplateKind.Workflow)
                Warning("template.dependency.engine_mismatch",
                    $"The template drives {Metadata.Engine} but declares a dependency on {required}.");
        }

        // A template that drives an engine must also declare it, or a plugin missing that engine would accept the
        // template and fail during generation instead of refusing it up front.
        if (Metadata.Kind != TemplateKind.Workflow)
        {
            var declaresOwnEngine = _dependencies.Any(dependency =>
                dependency.Kind == TemplateDependencyKind.Engine &&
                string.Equals(dependency.Reference, Metadata.Engine.ToString(), StringComparison.OrdinalIgnoreCase));
            if (!declaresOwnEngine)
                Warning("template.dependency.engine_undeclared",
                    $"The template drives {Metadata.Engine} but does not declare it as a dependency, so a host without " +
                    "that engine would accept it and fail later.");
        }

        if (Metadata.Kind == TemplateKind.Geometry && Configuration.ModifiedParameters().Count > 0)
            Warning("template.kind.geometry_modified",
                "A geometry template ships with parameters that differ from their declared defaults.");

        foreach (var recipe in _componentRecipes)
        {
            var error = recipe.Validate();
            if (error is not null) Error("template.component.invalid", error);
        }

        // Duplicate component instance ids would make the assembly's user-string keys collide, so the second one could
        // never be regenerated independently.
        foreach (var duplicate in _componentRecipes
                     .GroupBy(recipe => recipe.InstanceId, StringComparer.Ordinal)
                     .Where(group => group.Count() > 1))
            Error("template.component.duplicate_instance",
                $"Component instance '{duplicate.Key}' appears {duplicate.Count()} times in the template.");

        return issues.AsReadOnly();
    }

    /// <summary>True when the template has no error-level issues.</summary>
    public bool IsValid => Validate().All(issue => issue.Severity != GeometryValidationSeverity.Error);

    /// <summary>A copy at a new version with a new configuration, used when a user saves changes as a template.</summary>
    public JewelleryTemplate WithConfiguration(TemplateConfiguration configuration, TemplateMetadata? metadata = null) =>
        new(metadata ?? Metadata, configuration, _dependencies, _workflow, _componentRecipes, RequiredUnit, Notes);

    /// <summary>A copy under a new identity, for duplication. The configuration is re-based on the same schemas, so the
    /// duplicate starts from whatever defaults the copy declares rather than from the source's current values.</summary>
    public JewelleryTemplate DuplicatedAs(string templateId, string name)
    {
        var metadata = Metadata.WithIdentity(templateId, name);
        return new JewelleryTemplate(metadata, Configuration.ResetToDefaults(), _dependencies, _workflow,
            _componentRecipes, RequiredUnit, Notes);
    }

    private static string Truncate(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";

    public override string ToString() => $"{Metadata.Name} ({Metadata.TemplateId})";
}

/// <summary>
/// One placed Phase 12 component inside a component-assembly template.
///
/// The recipe carries parameter overrides rather than a built mesh, for the same reason the Phase 12 store does: the
/// component is rebuilt from its own builder, so a shared template cannot smuggle geometry into a customer's document.
/// </summary>
public sealed record ComponentTemplateRecipe(
    string InstanceId,
    string ComponentId,
    int ComponentVersion,
    double OffsetXMillimeters = 0d,
    double OffsetYMillimeters = 0d,
    double OffsetZMillimeters = 0d,
    double RotationXRadians = 0d,
    double RotationYRadians = 0d,
    double RotationZRadians = 0d,
    double Scale = 1d,
    string? ParentInstanceId = null,
    IReadOnlyDictionary<string, double>? ParameterOverrides = null)
{
    public string? Validate()
    {
        if ((InstanceId is null || string.IsNullOrWhiteSpace(InstanceId))) return "A component recipe requires an instance id.";
        if (InstanceId.Length > 80) return "A component instance id cannot exceed 80 characters.";
        if ((ComponentId is null || string.IsNullOrWhiteSpace(ComponentId))) return $"Component recipe '{InstanceId}' has no component id.";
        if (ComponentVersion < 1) return $"Component recipe '{InstanceId}' needs a version of at least 1.";
        if (double.IsNaN(Scale) || Scale is <= 0d or > 100d)
            return $"Component recipe '{InstanceId}' has an unsupported scale.";
        foreach (var value in new[] { OffsetXMillimeters, OffsetYMillimeters, OffsetZMillimeters,
                     RotationXRadians, RotationYRadians, RotationZRadians })
            if (double.IsNaN(value) || double.IsInfinity(value))
                return $"Component recipe '{InstanceId}' has a non-finite placement value.";
        if (ParameterOverrides is { Count: > 32 })
            return $"Component recipe '{InstanceId}' overrides too many parameters.";
        return null;
    }
}
