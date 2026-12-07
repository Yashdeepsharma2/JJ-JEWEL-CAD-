using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>Outcome of a setting design operation that may or may not reach the host.</summary>
public sealed record SettingDesignOutcome(
    bool Succeeded,
    SettingDefinition Definition,
    SettingGenerationResult? Geometry,
    SettingModellingResult? HostResult,
    IReadOnlyList<GeometryValidationIssue> Issues)
{
    public bool IsValid
    {
        get
        {
            foreach (var issue in Issues) if (issue.Severity == GeometryValidationSeverity.Error) return false;
            return true;
        }
    }
}

/// <summary>
/// Application-level setting workflow: creates settings from real gemstones, edits parameters, generates geometry
/// locally (host-independent, so the design is always previewable), then optionally pushes it to Rhino through the
/// typed host service. Validation failures never mutate the stored design.
/// </summary>
public sealed class SettingDesignService
{
    private readonly SettingEngine _engine;
    private readonly SettingComponentManager _components;

    public SettingDesignService(SettingEngine? engine = null)
    {
        _engine = engine ?? SettingEngine.CreateDefault();
        _components = new SettingComponentManager(_engine);
    }

    public SettingEngine Engine => _engine;
    public SettingComponentManager Components => _components;

    /// <summary>Creates a setting for a real gemstone and generates its geometry immediately.</summary>
    public SettingDesignOutcome Create(
        string name,
        GemstoneDefinition gemstone,
        ISettingConfiguration configuration,
        string? parentComponentId = null,
        SettingComponentRole role = SettingComponentRole.CentreStone,
        StoneSeatParameters? seat = null)
    {
        if (gemstone is null) throw new ArgumentNullException(nameof(gemstone));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        SettingDefinition definition;
        try
        {
            var stone = SettingStoneReference.FromGemstone(gemstone);
            definition = SettingDefinition.Create(name, stone, configuration, seat, parentComponentId: parentComponentId, componentRole: role);
        }
        catch (DomainValidationException exception)
        {
            return new SettingDesignOutcome(false,
                null!, null, null,
                new[] { new GeometryValidationIssue("setting.create.invalid", exception.Message, GeometryValidationSeverity.Error) });
        }

        return GenerateAndStore(definition);
    }

    /// <summary>Applies a parameter change, regenerates, and rolls the stored definition back on failure.</summary>
    public SettingDesignOutcome Edit(string settingId, ISettingConfiguration configuration, string description)
    {
        var existing = _components.Find(settingId);
        if (existing is null)
            return new SettingDesignOutcome(false, null!, null, null, new[]
            {
                new GeometryValidationIssue("setting.missing", "The setting does not exist.", GeometryValidationSeverity.Error)
            });

        SettingDefinition updated;
        try { updated = existing.WithConfiguration(configuration, description); }
        catch (DomainValidationException exception)
        {
            return new SettingDesignOutcome(false, existing, _engine.LastValidResult(settingId), null, new[]
            {
                new GeometryValidationIssue("setting.edit.invalid", exception.Message, GeometryValidationSeverity.Error)
            });
        }

        return GenerateAndStore(updated);
    }

    /// <summary>Re-targets a setting at an updated gemstone and regenerates only that setting.</summary>
    public SettingDesignOutcome Retarget(string settingId, GemstoneDefinition gemstone)
    {
        if (gemstone is null) throw new ArgumentNullException(nameof(gemstone));
        var existing = _components.Find(settingId);
        if (existing is null)
            return new SettingDesignOutcome(false, null!, null, null, new[]
            {
                new GeometryValidationIssue("setting.missing", "The setting does not exist.", GeometryValidationSeverity.Error)
            });

        var stone = SettingStoneReference.FromGemstone(gemstone);
        var updated = existing.WithStone(stone, "gemstone re-targeted");
        return GenerateAndStore(updated);
    }

    /// <summary>Generates geometry locally without touching the host (used by the WPF preview).</summary>
    public SettingDesignOutcome Preview(SettingDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        var outcome = _engine.Generate(definition);
        return new SettingDesignOutcome(outcome.Succeeded, outcome.Setting, outcome.Result, null, outcome.Issues);
    }

    /// <summary>Generates locally and then asks Rhino to create the solids under an explicit approval id.</summary>
    public async Task<SettingDesignOutcome> GenerateInRhinoAsync(
        SettingDefinition definition, ISettingModellingService host, string approvalId,
        string documentId, string designId, string componentId, string documentRevision,
        CancellationToken cancellationToken)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (host is null) throw new ArgumentNullException(nameof(host));
        if ((approvalId is null || string.IsNullOrWhiteSpace(approvalId)))
            return new SettingDesignOutcome(false, definition, null, null, new[]
            {
                new GeometryValidationIssue("setting.approval.missing", "Generating in Rhino requires an approval id.", GeometryValidationSeverity.Error)
            });

        var preview = _engine.Generate(definition);
        if (!preview.Succeeded || preview.Result is null)
            return new SettingDesignOutcome(false, preview.Setting, preview.Result, null, preview.Issues);

        var request = SettingModellingRequests.For(
            SettingModellingOperation.Generate, preview.Setting, approvalId,
            documentId, designId, componentId, documentRevision);
        SettingModellingResult hostResult;
        try
        {
            hostResult = await host.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new SettingDesignOutcome(false, preview.Setting, preview.Result, null, new[]
            {
                new GeometryValidationIssue("setting.host.failed", exception.Message, GeometryValidationSeverity.Error)
            });
        }

        var issues = new List<GeometryValidationIssue>(preview.Issues);
        issues.AddRange(hostResult.Issues);
        if (hostResult.Succeeded)
        {
            _components.Replace(preview.Setting.MarkGenerated(), "generated in Rhino");
        }
        else if (hostResult.FailureCode is not null)
        {
            issues.Add(new GeometryValidationIssue(hostResult.FailureCode, "The Rhino host rejected the setting operation.", GeometryValidationSeverity.Error));
        }

        return new SettingDesignOutcome(hostResult.Succeeded, preview.Setting, preview.Result, hostResult, issues.AsReadOnly());
    }

    private SettingDesignOutcome GenerateAndStore(SettingDefinition definition)
    {
        var outcome = _engine.Generate(definition);
        if (!outcome.Succeeded)
            return new SettingDesignOutcome(false, outcome.Setting, outcome.Result, null, outcome.Issues);

        var stored = outcome.Setting.MarkGenerated();
        var existing = _components.Find(stored.Id);
        var operation = existing is null
            ? _components.Add(stored, "setting created")
            : _components.Replace(stored, "setting regenerated");
        if (!operation.Succeeded)
            return new SettingDesignOutcome(false, stored, outcome.Result, null, operation.Issues);

        return new SettingDesignOutcome(true, stored, outcome.Result, null, outcome.Issues);
    }
}
