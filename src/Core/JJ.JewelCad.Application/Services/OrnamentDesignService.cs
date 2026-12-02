using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>Outcome of one design-workspace step: geometry, the component it belongs to, and any diagnostics.</summary>
public sealed record OrnamentDesignOutcome(
    bool Succeeded,
    OrnamentComponent Component,
    OrnamentGenerationResult? Geometry,
    OrnamentModellingResult? HostResult,
    IReadOnlyList<GeometryValidationIssue> Issues)
{
    public bool IsValid
    {
        get
        {
            foreach (var issue in Issues)
                if (issue.Severity == GeometryValidationSeverity.Error) return false;
            return true;
        }
    }

    public static OrnamentDesignOutcome FromGeneration(OrnamentComponent component, OrnamentComponentOutcome outcome) =>
        new(outcome.Succeeded, outcome.Component ?? component, outcome.Geometry, null, outcome.Issues);

    public static OrnamentDesignOutcome Fail(OrnamentComponent component, string code, string message) =>
        new(false, component, null, null,
            new[] { new GeometryValidationIssue(code, message, GeometryValidationSeverity.Error) });
}

/// <summary>
/// Application-level ornament workflow shared by the earring, pendant and chain workspaces: preview geometry locally,
/// edit and regenerate through the component manager, then optionally push the result to Rhino through the typed host
/// service. Validation failures never mutate the stored design.
/// </summary>
public sealed class OrnamentDesignService
{
    private readonly OrnamentComponentManager _components;

    public OrnamentDesignService(OrnamentComponentManager? components = null) =>
        _components = components ?? new OrnamentComponentManager(OrnamentEngine.CreateDefault());

    public OrnamentComponentManager Components => _components;
    public OrnamentDesign Design => _components.Design;

    /// <summary>Generates geometry without touching the host — used by the WPF preview on every parameter change.</summary>
    public OrnamentDesignOutcome Preview(OrnamentComponent component)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        var outcome = _components.Engine.Generate(component);
        return new OrnamentDesignOutcome(outcome.Succeeded, component, outcome.Result, null, outcome.Result.Issues);
    }

    /// <summary>Previews an already-added component by id.</summary>
    public OrnamentDesignOutcome PreviewById(string componentId)
    {
        var component = Design.Find(componentId);
        if (component is null)
            return OrnamentDesignOutcome.Fail(OrnamentPlaceholder(OrnamentCategory.Earring), "ornament.component.missing",
                $"No component '{componentId}' exists in this design.");
        return Preview(component);
    }

    /// <summary>Adds a component and its geometry to the design.</summary>
    public OrnamentDesignOutcome Add(OrnamentComponent component, string description = "component.added") =>
        OrnamentDesignOutcome.FromGeneration(component, _components.Add(component, description));

    /// <summary>Edits a component's parameters, regenerating it. Rejected edits keep the previous model.</summary>
    public OrnamentDesignOutcome Edit(string componentId, IOrnamentConfiguration configuration, string? displayName = null)
    {
        var outcome = _components.Edit(componentId, configuration, displayName);
        var component = outcome.Component ?? Design.Find(componentId) ?? OrnamentPlaceholder(OrnamentCategory.Earring);
        return OrnamentDesignOutcome.FromGeneration(component, outcome);
    }

    /// <summary>Regenerates one component without touching any other geometry.</summary>
    public OrnamentDesignOutcome Regenerate(string componentId) =>
        OrnamentDesignOutcome.FromGeneration(
            Design.Find(componentId) ?? OrnamentPlaceholder(OrnamentCategory.Earring),
            _components.Regenerate(componentId));

    /// <summary>Full design validation: connections, pair symmetry, and per-component geometry.</summary>
    public IReadOnlyList<GeometryValidationIssue> Validate() => _components.Validate();

    /// <summary>
    /// Generates the component locally and then asks Rhino to create it under an explicit approval id. The local
    /// generation runs first, so a geometry failure never reaches the host at all.
    /// </summary>
    public async Task<OrnamentDesignOutcome> GenerateInRhinoAsync(
        OrnamentComponent component, IOrnamentModellingService host, string approvalId,
        string documentId, string designId, string documentRevision,
        IReadOnlyList<OrnamentConnection>? connections, CancellationToken cancellationToken)
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        if (host is null) throw new ArgumentNullException(nameof(host));

        var preview = _components.Engine.Generate(component);
        if (!preview.Succeeded || !preview.Result.IsValid)
            return new OrnamentDesignOutcome(false, component, preview.Result, null, preview.Result.Issues);

        var request = OrnamentModellingRequest.For(OrnamentModellingOperation.Generate, component,
            approvalId, documentId, designId, component.ComponentId, documentRevision, connections);
        var structuralError = request.Validate();
        if (structuralError is not null)
            return OrnamentDesignOutcome.Fail(component, "ornament.request.invalid", structuralError);

        OrnamentModellingResult hostResult;
        try
        {
            hostResult = await host.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return OrnamentDesignOutcome.Fail(component, "operation.canceled",
                "The ornament operation was canceled before a committed geometry replacement.");
        }

        if (hostResult.Succeeded)
        {
            // Only a confirmed host success is recorded in the design.
            _components.Add(component, "component.generated_in_rhino");
            return new OrnamentDesignOutcome(true, component, hostResult.Geometry ?? preview.Result, hostResult,
                hostResult.Issues);
        }
        return new OrnamentDesignOutcome(false, component, preview.Result, hostResult, hostResult.Issues);
    }

    /// <summary>Removes an ornament from the document through the typed host service.</summary>
    public async Task<OrnamentDesignOutcome> RemoveInRhinoAsync(
        string componentId, IOrnamentModellingService host, string approvalId,
        string documentId, string designId, string documentRevision, CancellationToken cancellationToken)
    {
        if (host is null) throw new ArgumentNullException(nameof(host));
        var component = Design.Find(componentId);
        if (component is null)
            return OrnamentDesignOutcome.Fail(OrnamentPlaceholder(OrnamentCategory.Earring), "ornament.component.missing",
                $"No component '{componentId}' exists in this design.");

        var request = OrnamentModellingRequest.For(OrnamentModellingOperation.Remove, component,
            approvalId, documentId, designId, componentId, documentRevision, null);
        var structuralError = request.Validate();
        if (structuralError is not null)
            return OrnamentDesignOutcome.Fail(component, "ornament.request.invalid", structuralError);

        var hostResult = await host.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        if (hostResult.Succeeded) _components.Remove(componentId);
        return new OrnamentDesignOutcome(hostResult.Succeeded, component, null, hostResult, hostResult.Issues);
    }

    private static OrnamentComponent OrnamentPlaceholder(OrnamentCategory category) =>
        new(Guid.NewGuid().ToString("N"),
            category == OrnamentCategory.Pendant ? "Pendant" : category == OrnamentCategory.Necklace ? "Necklace" : "Earring",
            OrnamentComponentRole.Body, OrnamentSide.Centre,
            category == OrnamentCategory.Pendant ? PendantConfiguration.Default()
            : category == OrnamentCategory.Necklace ? (IOrnamentConfiguration)NecklaceConfiguration.Default()
            : EarringConfiguration.Default());
}
