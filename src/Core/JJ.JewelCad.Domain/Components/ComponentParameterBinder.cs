using System.Collections.ObjectModel;

namespace JJ.JewelCad.Domain;

/// <summary>
/// Binds a component's parameter schema to real geometry, so editing a parameter actually changes the shape.
///
/// This is the other half of <see cref="StandardComponentLibrary"/>. A parametric component stores a builder that runs
/// at its defaults; this class runs the same build at edited values. That is the difference between "parameters are
/// persisted" and "parameters do anything", and it is the thing a library that ships a parameter panel but a fixed mesh
/// is faking.
///
/// Regeneration is deliberately conservative:
///
///  * Every value is validated against its definition before the builder is called, so a bad combination is reported
///    as a parameter error rather than as a geometry exception three layers down.
///  * A build that throws leaves the *previous* mesh intact. The result carries both, and a caller cannot accidentally
///    use the new one when the status is <see cref="ComponentRegenerationStatus.Failed"/>.
///  * The component identity never changes. The id, version and anchors survive regeneration; only the mesh and the
///    measured volume do. That is what lets a design reopen and find the same component rather than a replacement.
/// </summary>
public static class ComponentParameterBinder
{
    /// <summary>
    /// Builds a parametric component at edited values.
    ///
    /// The returned result always carries the mesh that is currently valid. On failure that is
    /// <paramref name="previousMesh"/> - the geometry already in the document - together with the parameter errors that
    /// explain why it was not replaced. Returning the previous mesh rather than null is what makes "a failed edit does
    /// not delete the user's work" true downstream.
    /// </summary>
    public static ComponentRegenerationResult Apply(
        JewelleryComponentDefinition component,
        IReadOnlyDictionary<string, ParametricParameterValue> values,
        SettingMesh? previousMesh = null)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (values is null) throw new ArgumentNullException(nameof(values));

        if (!component.IsParametric)
            return ComponentRegenerationResult.Failed(component, previousMesh,
                new[]
                {
                    new GeometryValidationIssue("component.parameters.not_parametric",
                        $"Component '{component.Metadata.ComponentId}' is {component.Metadata.Kind} and has no " +
                        "editable parameters.", GeometryValidationSeverity.Error)
                });

        var issues = new List<GeometryValidationIssue>();
        var ordered = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        foreach (var definition in component.Parameters)
        {
            if (!values.TryGetValue(definition.Name, out var value))
            {
                issues.Add(new GeometryValidationIssue("component.parameters.missing",
                    $"Parameter '{definition.Name}' has no value.", GeometryValidationSeverity.Error,
                    definition.Name));
                continue;
            }

            var error = definition.ValidateValue(value, definition.Name);
            if (error is not null)
            {
                issues.Add(new GeometryValidationIssue("component.parameters.out_of_range", Truncate(error),
                    GeometryValidationSeverity.Error, definition.Name));
                continue;
            }
            ordered[definition.Name] = value;
        }

        // An unknown value is a stale UI or an old saved file, not a geometry problem. Naming it is more useful than
        // ignoring it, because a silently dropped parameter is how a saved design reopens looking different.
        foreach (var name in values.Keys)
        {
            if (component.Parameters.Any(definition =>
                    string.Equals(definition.Name, name, StringComparison.Ordinal))) continue;
            issues.Add(new GeometryValidationIssue("component.parameters.unknown",
                $"Parameter '{name}' is not part of this component's schema.",
                GeometryValidationSeverity.Warning, name));
        }

        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return ComponentRegenerationResult.Failed(component, previousMesh, issues);

        SettingMesh rebuilt;
        try
        {
            rebuilt = component.BuildAt(ordered);
        }
        catch (DomainValidationException exception)
        {
            // The builder refused the combination - for example a tip wider than its base. That is a parameter
            // problem, and it is reported as one rather than as an anonymous geometry failure.
            issues.Add(new GeometryValidationIssue("component.parameters.combination_invalid",
                Truncate(exception.Message), GeometryValidationSeverity.Error));
            return ComponentRegenerationResult.Failed(component, previousMesh, issues);
        }
        catch (InvalidOperationException exception)
        {
            issues.Add(new GeometryValidationIssue("component.regeneration.failed",
                Truncate(exception.Message), GeometryValidationSeverity.Error));
            return ComponentRegenerationResult.Failed(component, previousMesh, issues);
        }

        return ComponentRegenerationResult.Success(component, rebuilt, ordered, issues);
    }

    /// <summary>
    /// Builds a fresh <see cref="ParametricDesignModel"/> for a component, so a UI can bind to it and get change
    /// notifications, dependency order and derived parameters without reimplementing any of that.
    /// </summary>
    public static ParametricDesignModel CreateModel(JewelleryComponentDefinition component, string designId)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (!component.IsParametric)
            throw new DomainValidationException(
                $"Component '{component.Metadata.ComponentId}' has no parameters.", nameof(component));

        // The schema version is the component version: a component that adds a parameter publishes a new version, and a
        // saved model then knows its schema moved.
        return new ParametricDesignModel(
            designId,
            component.Metadata.ComponentId,
            component.Metadata.Version,
            component.Parameters);
    }

    /// <summary>Current values as a dictionary, in schema order. Used to snapshot a component for saving.</summary>
    public static IReadOnlyDictionary<string, ParametricParameterValue> Capture(
        JewelleryComponentDefinition component,
        ParametricDesignModel model)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (model is null) throw new ArgumentNullException(nameof(model));
        var captured = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        foreach (var definition in component.Parameters)
            captured[definition.Name] = model.GetValue(definition.Name);
        return captured;
    }

    private static string Truncate(string message) =>
        message.Length <= 500 ? message : message.Substring(0, 497) + "...";
}

/// <summary>
/// What a regeneration produced.
///
/// <see cref="Mesh"/> is the geometry that is valid <em>now</em>, whatever the status. On success that is the new mesh;
/// on failure it is the previous one. This is the opposite of returning null on failure, and it is deliberate: a caller
/// that dereferences a null mesh has to invent a fallback, and the obvious fallback deletes the user's geometry.
/// </summary>
public sealed class ComponentRegenerationResult
{
    private ComponentRegenerationResult(
        JewelleryComponentDefinition component,
        SettingMesh mesh,
        IReadOnlyDictionary<string, ParametricParameterValue> appliedValues,
        IReadOnlyList<GeometryValidationIssue> issues,
        ComponentRegenerationStatus status)
    {
        Component = component;
        Mesh = mesh;
        AppliedValues = appliedValues;
        Issues = issues;
        Status = status;
        VolumeCubicMillimeters = mesh.VolumeCubicMillimeters();
        TriangleCount = mesh.TriangleCount;
    }

    public JewelleryComponentDefinition Component { get; }

    /// <summary>The geometry that is valid now. Never null, even on failure.</summary>
    public SettingMesh Mesh { get; }

    public IReadOnlyDictionary<string, ParametricParameterValue> AppliedValues { get; }

    public IReadOnlyList<GeometryValidationIssue> Issues { get; }

    public ComponentRegenerationStatus Status { get; }

    public double VolumeCubicMillimeters { get; }

    public int TriangleCount { get; }

    public bool Succeeded => Status is ComponentRegenerationStatus.Current;

    /// <summary>True when the mesh on screen is the previous one because the edit was refused.</summary>
    public bool IsShowingPreviousGeometry => Status is ComponentRegenerationStatus.Failed;

    public int ErrorCount => Issues.Count(issue => issue.Severity == GeometryValidationSeverity.Error);

    internal static ComponentRegenerationResult Success(
        JewelleryComponentDefinition component,
        SettingMesh mesh,
        IReadOnlyDictionary<string, ParametricParameterValue> values,
        IReadOnlyList<GeometryValidationIssue> issues) =>
        new(component, mesh, new ReadOnlyDictionary<string, ParametricParameterValue>(values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)),
            Array.AsReadOnly(issues.ToArray()), ComponentRegenerationStatus.Current);

    internal static ComponentRegenerationResult Failed(
        JewelleryComponentDefinition component,
        SettingMesh? previousMesh,
        IReadOnlyList<GeometryValidationIssue> issues) =>
        new(component,
            previousMesh ?? component.BuildMesh(),
            new ReadOnlyDictionary<string, ParametricParameterValue>(
                new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal)),
            Array.AsReadOnly(issues.ToArray()), ComponentRegenerationStatus.Failed);
}
