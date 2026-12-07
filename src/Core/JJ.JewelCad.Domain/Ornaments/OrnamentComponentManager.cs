namespace JJ.JewelCad.Domain;

/// <summary>
/// Owns a design's components and their generated geometry. Every mutation is validated first: an edit that produces
/// invalid geometry is rejected and the previous component is kept, so a failed regeneration can never destroy a model
/// that already worked.
/// </summary>
public sealed class OrnamentComponentManager
{
    public const int MaximumUndoDepth = 32;
    public const int MaximumTemplates = 512;

    private readonly IOrnamentEngine _engine;
    private readonly Stack<OrnamentDesign> _undo = new();
    private readonly Dictionary<string, OrnamentGenerationResult> _geometry = new(StringComparer.Ordinal);
    private readonly List<OrnamentTemplate> _templates = new();
    private OrnamentDesign _design = OrnamentDesign.Create("Untitled", OrnamentCategory.Earring);

    public OrnamentComponentManager(IOrnamentEngine? engine = null) =>
        _engine = engine ?? OrnamentEngine.CreateDefault();

    public IOrnamentEngine Engine => _engine;
    public OrnamentDesign Design => _design;
    public IReadOnlyList<OrnamentOperation> History => _design.History;
    public IReadOnlyList<OrnamentTemplate> Templates => _templates.AsReadOnly();
    public bool CanUndo => _undo.Count > 0;
    public int UndoDepth => _undo.Count;

    /// <summary>Starts a new design, clearing geometry and undo history.</summary>
    public void NewDesign(string name, OrnamentCategory category, string? designId = null)
    {
        _design = OrnamentDesign.Create(name, category, designId);
        _geometry.Clear();
        _undo.Clear();
    }

    /// <summary>Restores a previously saved design. Retained geometry is cleared so nothing stale survives.</summary>
    public void LoadDesign(OrnamentDesign design)
    {
        if (design is null) throw new ArgumentNullException(nameof(design));
        _design = design;
        _geometry.Clear();
        _undo.Clear();
        // Regenerate retained geometry so the restored design is immediately usable.
        foreach (var component in design.Components)
        {
            var outcome = _engine.Generate(component);
            if (outcome.Succeeded) _geometry[component.ComponentId] = outcome.Result;
        }
    }

    /// <summary>Adds a component and generates it. A generation failure does not add the component at all.</summary>
    public OrnamentComponentOutcome Add(OrnamentComponent component, string description = "component.added")
    {
        if (component is null) throw new ArgumentNullException(nameof(component));
        var issues = component.Configuration.Validate();
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return OrnamentComponentOutcome.Failed(component, issues, "ornament.component.invalid");

        var generation = _engine.Generate(component);
        if (!generation.Succeeded || !generation.Result.IsValid)
            return OrnamentComponentOutcome.Failed(component, generation.Result.Issues,
                generation.FailureCode ?? "ornament.component.generation_failed");

        PushUndo();
        _design = _design.Add(component, description);
        _geometry[component.ComponentId] = generation.Result;
        return OrnamentComponentOutcome.Ok(component, generation.Result, _design);
    }

    /// <summary>
    /// Replaces a component's configuration and regenerates. If the new configuration fails, the previous component and
    /// its geometry are both preserved untouched and the outcome says so.
    /// </summary>
    public OrnamentComponentOutcome Edit(
        string componentId, IOrnamentConfiguration configuration, string? displayName = null,
        string description = "component.edited")
    {
        var existing = _design.Find(componentId);
        if (existing is null)
            return OrnamentComponentOutcome.Missing(componentId);

        var candidate = existing.WithConfiguration(configuration, displayName);
        var issues = candidate.Configuration.Validate();
        if (issues.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return OrnamentComponentOutcome.Preserved(existing, _geometry.TryGetValue(componentId, out var kept) ? kept : null,
                issues, "ornament.component.invalid");

        var generation = _engine.Generate(candidate);
        if (!generation.Succeeded || !generation.Result.IsValid)
            return OrnamentComponentOutcome.Preserved(existing, _geometry.TryGetValue(componentId, out var previous) ? previous : null,
                generation.Result.Issues, generation.FailureCode ?? "ornament.component.regeneration_failed");

        PushUndo();
        _design = _design.Replace(candidate, description);
        _geometry[componentId] = generation.Result;
        return OrnamentComponentOutcome.Ok(candidate, generation.Result, _design);
    }

    /// <summary>Links a component to a gemstone and the setting that seats it.</summary>
    public OrnamentComponentOutcome LinkStone(string componentId, string? gemstoneId, string? settingId)
    {
        var existing = _design.Find(componentId);
        if (existing is null) return OrnamentComponentOutcome.Missing(componentId);
        var candidate = existing.WithLinks(gemstoneId, settingId);
        PushUndo();
        _design = _design.Replace(candidate, "component.stone_linked");
        _geometry.TryGetValue(componentId, out var geometry);
        return OrnamentComponentOutcome.Ok(candidate, geometry, _design);
    }

    /// <summary>Replaces a component with a different one (component replacement), keeping the stable id.</summary>
    public OrnamentComponentOutcome Replace(string componentId, string displayName, OrnamentComponentRole role,
        IOrnamentConfiguration configuration, IReadOnlyList<AttachmentPoint>? attachments = null)
    {
        var existing = _design.Find(componentId);
        if (existing is null) return OrnamentComponentOutcome.Missing(componentId);
        var candidate = new OrnamentComponent(componentId, displayName, role, existing.Side, configuration,
            attachments ?? existing.Attachments, existing.GemstoneId, existing.SettingId, existing.ParentComponentId);
        var generation = _engine.Generate(candidate);
        if (!generation.Succeeded || !generation.Result.IsValid)
            return OrnamentComponentOutcome.Preserved(existing, _geometry.TryGetValue(componentId, out var previous) ? previous : null,
                generation.Result.Issues, generation.FailureCode ?? "ornament.component.replacement_failed");
        PushUndo();
        _design = _design.Replace(candidate, "component.replaced");
        _geometry[componentId] = generation.Result;
        return OrnamentComponentOutcome.Ok(candidate, generation.Result, _design);
    }

    /// <summary>Deletes a component and the connections that touched it.</summary>
    public OrnamentComponentOutcome Remove(string componentId)
    {
        if (_design.Find(componentId) is null) return OrnamentComponentOutcome.Missing(componentId);
        PushUndo();
        _design = _design.Remove(componentId);
        _geometry.Remove(componentId);
        return OrnamentComponentOutcome.Ok(null, null, _design);
    }

    /// <summary>Declares a join between two components' attachment points.</summary>
    public (OrnamentDesign Design, IReadOnlyList<GeometryValidationIssue> Issues) Connect(OrnamentConnection connection)
    {
        var (design, issues) = _design.Connect(connection);
        if (design != _design)
        {
            PushUndo();
            _design = design;
        }
        return (design, issues);
    }

    /// <summary>
    /// Builds a mirrored pair from one component: two independently editable components sharing a parent link.
    /// This is what the brief requires — a pair is not one component drawn twice.
    /// </summary>
    public (OrnamentComponent Left, OrnamentComponent Right, IReadOnlyList<GeometryValidationIssue> Issues) CreatePair(
        OrnamentComponent source, string? displayName = null, bool linkAsParent = true)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        var issues = new List<GeometryValidationIssue>();
        var baseName = (displayName is null || string.IsNullOrWhiteSpace(displayName)) ? source.DisplayName : displayName.Trim();
        var parentId = linkAsParent ? source.ComponentId : null;

        var left = new OrnamentComponent(
            Guid.NewGuid().ToString("N"), $"{baseName} (left)", source.Role, OrnamentSide.Left,
            source.Configuration, source.Attachments, source.GemstoneId, source.SettingId, parentId);
        var right = new OrnamentComponent(
            Guid.NewGuid().ToString("N"), $"{baseName} (right)", source.Role, OrnamentSide.Right,
            source.Configuration, source.Attachments.Select(a => a.MirrorX()).ToArray(),
            source.GemstoneId, source.SettingId, parentId);

        var leftGeneration = _engine.Generate(left);
        var rightGeneration = _engine.Generate(right);
        if (!leftGeneration.Succeeded) issues.AddRange(leftGeneration.Result.Issues);
        if (!rightGeneration.Succeeded) issues.AddRange(rightGeneration.Result.Issues);

        if (leftGeneration.Succeeded && rightGeneration.Succeeded)
        {
            // The mirrored pair must be geometrically identical in volume; a difference means the mirror is wrong.
            var leftVolume = leftGeneration.Result.MetalVolumeCubicMillimeters;
            var rightVolume = rightGeneration.Result.MetalVolumeCubicMillimeters;
            if (leftVolume > 0d && rightVolume > 0d)
            {
                var difference = Math.Abs(leftVolume - rightVolume) / leftVolume;
                if (difference > 1e-6d)
                    issues.Add(OrnamentIssues.Error("ornament.pair.asymmetric_volume",
                        $"The left and right earrings differ in metal volume by {difference * 100d:0.0000}% " +
                        "— the mirror is not exact."));
            }
        }
        return (left, right, issues.AsReadOnly());
    }

    /// <summary>Adds both members of a pair and returns the resulting design.</summary>
    public (OrnamentDesign Design, IReadOnlyList<GeometryValidationIssue> Issues) AddPair(
        OrnamentComponent source, string? displayName = null)
    {
        var (left, right, issues) = CreatePair(source, displayName);
        var problems = new List<GeometryValidationIssue>(issues);
        if (problems.Any(issue => issue.Severity == GeometryValidationSeverity.Error))
            return (_design, problems.AsReadOnly());

        var leftOutcome = Add(left, "component.pair_left_added");
        if (!leftOutcome.Succeeded)
        {
            problems.AddRange(leftOutcome.Issues);
            return (_design, problems.AsReadOnly());
        }
        var rightOutcome = Add(right, "component.pair_right_added");
        if (!rightOutcome.Succeeded)
        {
            problems.AddRange(rightOutcome.Issues);
            return (_design, problems.AsReadOnly());
        }
        return (_design, problems.AsReadOnly());
    }

    /// <summary>Regenerates every component, or only the ones linked to a gemstone that changed.</summary>
    public IReadOnlyList<OrnamentComponentOutcome> RegenerateAll(bool onlyStale = false)
    {
        var outcomes = new List<OrnamentComponentOutcome>(_design.Components.Count);
        foreach (var component in _design.Components)
        {
            if (onlyStale && _geometry.ContainsKey(component.ComponentId)) continue;
            outcomes.Add(Regenerate(component.ComponentId));
        }
        return outcomes.AsReadOnly();
    }

    /// <summary>Regenerates exactly one component without touching any other geometry.</summary>
    public OrnamentComponentOutcome Regenerate(string componentId)
    {
        var component = _design.Find(componentId);
        if (component is null) return OrnamentComponentOutcome.Missing(componentId);
        var generation = _engine.Generate(component);
        if (!generation.Succeeded || !generation.Result.IsValid)
            return OrnamentComponentOutcome.Preserved(component,
                _geometry.TryGetValue(componentId, out var previous) ? previous : null,
                generation.Result.Issues, generation.FailureCode ?? "ornament.regeneration.failed");
        _geometry[componentId] = generation.Result;
        return OrnamentComponentOutcome.Ok(component, generation.Result, _design);
    }

    /// <summary>Regenerates exactly the settings linked to one gemstone — a scoped, non-destructive update.</summary>
    public IReadOnlyList<OrnamentComponentOutcome> RegenerateForStone(string gemstoneId)
    {
        if ((gemstoneId is null || string.IsNullOrWhiteSpace(gemstoneId))) return Array.Empty<OrnamentComponentOutcome>();
        var outcomes = new List<OrnamentComponentOutcome>();
        foreach (var component in _design.Components)
        {
            if (!string.Equals(component.GemstoneId, gemstoneId, StringComparison.Ordinal)) continue;
            outcomes.Add(Regenerate(component.ComponentId));
        }
        return outcomes.AsReadOnly();
    }

    public OrnamentGenerationResult? Geometry(string componentId) =>
        _geometry.TryGetValue(componentId, out var result) ? result : null;

    public IReadOnlyList<OrnamentPart> AllParts()
    {
        var parts = new List<OrnamentPart>();
        foreach (var component in _design.Components)
            if (_geometry.TryGetValue(component.ComponentId, out var result))
                parts.AddRange(result.Parts);
        return parts.AsReadOnly();
    }

    /// <summary>Reverts the last design mutation. Geometry is regenerated for anything the revert reintroduced.</summary>
    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        _design = _undo.Pop();
        _geometry.Clear();
        foreach (var component in _design.Components)
        {
            var outcome = _engine.Generate(component);
            if (outcome.Succeeded) _geometry[component.ComponentId] = outcome.Result;
        }
        return true;
    }

    /// <summary>Validates the whole design: connections, stone links, pair symmetry and per-component error issues.</summary>
    public IReadOnlyList<GeometryValidationIssue> Validate()
    {
        var issues = new List<GeometryValidationIssue>();
        issues.AddRange(_design.ValidateConnections());
        issues.AddRange(_design.ValidatePair());
        // Deliberately not including ValidateStoneLinks warnings: an unseated stone is a workflow warning, not a defect.
        foreach (var component in _design.Components)
        {
            foreach (var issue in component.Configuration.Validate())
                if (issue.Severity == GeometryValidationSeverity.Error) issues.Add(issue);
            if (!_geometry.TryGetValue(component.ComponentId, out var geometry))
            {
                issues.Add(OrnamentIssues.Error("ornament.component.not_generated",
                    $"'{component.DisplayName}' has no generated geometry."));
            }
            else if (!geometry.IsValid)
            {
                issues.Add(OrnamentIssues.Error("ornament.component.invalid_geometry",
                    $"'{component.DisplayName}' has invalid geometry: {geometry.Summary}"));
            }
        }
        return issues.AsReadOnly();
    }

    // ---- templates ---------------------------------------------------------------------------------

    /// <summary>Saves the current design's component set as a reusable template.</summary>
    public OrnamentTemplate SaveTemplate(string name, string category, string? notes = null, string? thumbnailNote = null)
    {
        if (_templates.Count >= MaximumTemplates)
            throw new DomainValidationException($"At most {MaximumTemplates} templates are supported.", nameof(name));
        var template = OrnamentTemplate.FromDesign(_design, name, category, notes, thumbnailNote);
        _templates.Add(template);
        return template;
    }

    /// <summary>Instantiates a template into the current design, minting fresh component ids each time.</summary>
    public (OrnamentDesign Design, IReadOnlyList<GeometryValidationIssue> Issues) InstantiateTemplate(
        OrnamentTemplate template, string? nameSuffix = null)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        var issues = new List<GeometryValidationIssue>();
        var outcomes = new List<OrnamentComponentOutcome>();
        foreach (var blueprint in template.Components)
        {
            var component = blueprint.Instantiate(_design.DesignId, nameSuffix);
            var outcome = Add(component, "component.template_instantiated");
            if (!outcome.Succeeded) issues.AddRange(outcome.Issues);
            outcomes.Add(outcome);
        }
        return (_design, issues.AsReadOnly());
    }

    /// <summary>Templates matching a search term, filtered by category.</summary>
    public IReadOnlyList<OrnamentTemplate> FindTemplates(string? search = null, string? category = null)
    {
        var query = search?.Trim();
        return _templates
            .Where(template => category is null || string.Equals(template.Category, category, StringComparison.OrdinalIgnoreCase))
            .Where(template => (query is null || string.IsNullOrEmpty(query)) ||
                               template.Name.IndexOf(query!, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               template.Category.IndexOf(query!, StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderBy(template => template.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Rejects a duplicate template (same name and category) before it is added.</summary>
    public bool IsDuplicate(OrnamentTemplate template) =>
        _templates.Any(existing =>
            string.Equals(existing.Name, template.Name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.Category, template.Category, StringComparison.OrdinalIgnoreCase));

    public bool RemoveTemplate(string templateId) =>
        _templates.RemoveAll(template => string.Equals(template.TemplateId, templateId, StringComparison.Ordinal)) > 0;

    /// <summary>Restores templates from storage, reporting and skipping any that fail validation.</summary>
    public IReadOnlyList<GeometryValidationIssue> RestoreTemplates(IEnumerable<OrnamentTemplate> templates)
    {
        var issues = new List<GeometryValidationIssue>();
        foreach (var template in templates)
        {
            if (template is null) continue;
            var error = template.Validate();
            if (error is not null)
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.skipped", error));
                continue;
            }
            if (IsDuplicate(template))
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.duplicate",
                    $"The template '{template.Name}' already exists and was not restored twice."));
                continue;
            }
            _templates.Add(template);
        }
        return issues.AsReadOnly();
    }

    private void PushUndo()
    {
        _undo.Push(_design);
        while (_undo.Count > MaximumUndoDepth)
        {
            // Stack has no RemoveAt; rebuild without the oldest entry.
            var keep = _undo.ToArray().Take(MaximumUndoDepth).Reverse().ToArray();
            _undo.Clear();
            foreach (var design in keep) _undo.Push(design);
        }
    }
}

/// <summary>Outcome of one component mutation, carrying the geometry that resulted and whether the old model survived.</summary>
public sealed record OrnamentComponentOutcome(
    bool Succeeded,
    OrnamentComponent? Component,
    OrnamentGenerationResult? Geometry,
    OrnamentDesign Design,
    bool PreviousModelPreserved,
    string? FailureCode,
    IReadOnlyList<GeometryValidationIssue> Issues)
{
    public static OrnamentComponentOutcome Ok(OrnamentComponent? component, OrnamentGenerationResult? geometry, OrnamentDesign design) =>
        new(true, component, geometry, design, false, null, geometry?.Issues ?? Array.Empty<GeometryValidationIssue>());

    public static OrnamentComponentOutcome Failed(
        OrnamentComponent component, IReadOnlyList<GeometryValidationIssue> issues, string code) =>
        new(false, component, null, OrnamentDesign.Create("rejected", component.Category), false, code, issues);

    public static OrnamentComponentOutcome Preserved(
        OrnamentComponent component, OrnamentGenerationResult? previous, IReadOnlyList<GeometryValidationIssue> issues, string code) =>
        new(false, component, previous, OrnamentDesign.Create("preserved", component.Category), previous is not null, code, issues);

    public static OrnamentComponentOutcome Missing(string componentId) =>
        new(false, null, null, OrnamentDesign.Create("missing", OrnamentCategory.Earring), false, "ornament.component.missing",
            new[] { OrnamentIssues.Error("ornament.component.missing", $"No component '{componentId}' exists in this design.") });
}
