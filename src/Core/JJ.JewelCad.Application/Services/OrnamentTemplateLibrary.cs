using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>Summary row the WPF template picker binds to.</summary>
public sealed record OrnamentTemplateSummary(
    string TemplateId,
    string Name,
    string Category,
    OrnamentCategory OrnamentCategory,
    int ComponentCount,
    bool IsBuiltIn,
    string? ThumbnailNote);

/// <summary>
/// Ornament template library: built-in templates plus user templates, with search, category filtering, duplicate
/// detection, validation on import, and separation of built-in from user-created entries. Contains no file or JSON
/// concerns — persistence is the caller's responsibility.
/// </summary>
public sealed class OrnamentTemplateLibrary
{
    public const int MaximumTemplates = 2_000;

    private readonly List<OrnamentTemplate> _templates = new();

    public OrnamentTemplateLibrary(bool includeBuiltIns = true)
    {
        if (includeBuiltIns) _templates.AddRange(BuiltInTemplates());
    }

    public IReadOnlyList<OrnamentTemplate> All => _templates.AsReadOnly();

    public IReadOnlyList<OrnamentTemplateSummary> List(string? search = null, OrnamentCategory? category = null, bool builtInOnly = false)
    {
        var query = search?.Trim();
        return _templates
            .Where(template => !builtInOnly || template.IsBuiltIn)
            .Where(template => category is null || template.OrnamentCategory == category.Value)
            .Where(template => (query is null || string.IsNullOrEmpty(query)) ||
                               template.Name.IndexOf(query!, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               template.Category.IndexOf(query!, StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderBy(template => template.OrnamentCategory)
            .ThenBy(template => template.Name, StringComparer.OrdinalIgnoreCase)
            .Select(template => new OrnamentTemplateSummary(template.TemplateId, template.Name, template.Category,
                template.OrnamentCategory, template.Components.Count, template.IsBuiltIn, template.ThumbnailNote))
            .ToArray();
    }

    public IReadOnlyList<string> Categories() =>
        _templates.Select(template => template.Category).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    public OrnamentTemplate Get(string templateId)
    {
        var template = _templates.FirstOrDefault(item =>
            string.Equals(item.TemplateId, templateId, StringComparison.OrdinalIgnoreCase));
        if (template is null)
            throw new DomainValidationException($"No template '{templateId}' exists in this library.", nameof(templateId));
        return template;
    }

    /// <summary>Saves a user template. Built-in names are protected so a user cannot shadow a shipped template.</summary>
    public OrnamentTemplate SaveNew(OrnamentTemplate template)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        if (_templates.Count >= MaximumTemplates)
            throw new DomainValidationException($"At most {MaximumTemplates} templates are supported.", nameof(template));
        var error = template.Validate();
        if (error is not null) throw new DomainValidationException(error, nameof(template));
        if (IsDuplicate(template))
            throw new DomainValidationException($"A template named '{template.Name}' already exists in '{template.Category}'.",
                nameof(template));
        _templates.Add(template);
        return template;
    }

    /// <summary>Saves the current design as a user template.</summary>
    public OrnamentTemplate SaveFromDesign(OrnamentDesign design, string name, string category, string? notes = null) =>
        SaveNew(OrnamentTemplate.FromDesign(design, name, category, notes));

    public bool IsDuplicate(OrnamentTemplate template) =>
        _templates.Any(existing =>
            string.Equals(existing.Name, template.Name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(existing.Category, template.Category, StringComparison.OrdinalIgnoreCase));

    /// <summary>Removes a user template. Built-in templates cannot be deleted.</summary>
    public bool Remove(string templateId)
    {
        var template = _templates.FirstOrDefault(item =>
            string.Equals(item.TemplateId, templateId, StringComparison.OrdinalIgnoreCase));
        if (template is null || template.IsBuiltIn) return false;
        return _templates.Remove(template);
    }

    /// <summary>
    /// Restores templates from untrusted storage: every entry is validated and migrated before it is accepted, and a
    /// corrupt entry is skipped with a reported issue rather than aborting the load.
    /// </summary>
    public IReadOnlyList<GeometryValidationIssue> Import(IEnumerable<OrnamentTemplate> templates)
    {
        var issues = new List<GeometryValidationIssue>();
        if (templates is null) return issues.AsReadOnly();
        var inspected = 0;
        foreach (var template in templates)
        {
            if (++inspected > MaximumTemplates || _templates.Count >= MaximumTemplates)
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.budget", "Import entry/library limit reached; remaining entries were not imported."));
                break;
            }

            if (template is null)
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.null", "A null template entry was skipped."));
                continue;
            }
            if (template.IsBuiltIn || _templates.Any(existing => string.Equals(existing.TemplateId, template.TemplateId, StringComparison.OrdinalIgnoreCase)))
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.identity", "Imported entries cannot claim built-in status or reuse an existing template identity."));
                continue;
            }
            if (template.SchemaVersion > OrnamentTemplate.CurrentSchemaVersion)
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.newer",
                    $"The template '{template.Name}' was saved by a newer version and was skipped."));
                continue;
            }
            OrnamentTemplate migrated;
            try
            {
                migrated = template.Migrated();
            }
            catch (DomainValidationException exception)
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.migration_failed", exception.Message));
                continue;
            }
            var error = migrated.Validate();
            if (error is not null)
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.invalid", error));
                continue;
            }
            if (IsDuplicate(migrated))
            {
                issues.Add(OrnamentIssues.Warning("ornament.template.duplicate",
                    $"The template '{migrated.Name}' already exists and was not imported twice."));
                continue;
            }
            _templates.Add(migrated);
        }
        return issues.AsReadOnly();
    }

    /// <summary>Instantiates a template into a manager, minting fresh component ids.</summary>
    public (OrnamentDesign Design, IReadOnlyList<GeometryValidationIssue> Issues) Instantiate(
        string templateId, OrnamentComponentManager manager)
    {
        if (manager is null) throw new ArgumentNullException(nameof(manager));
        return manager.InstantiateTemplate(Get(templateId));
    }

    /// <summary>
    /// Built-in templates. These are parameter sets authored for this project — no third-party or copyrighted designs
    /// are included.
    /// </summary>
    public static IReadOnlyList<OrnamentTemplate> BuiltInTemplates()
    {
        var templates = new List<OrnamentTemplate>
        {
            BuildEarringTemplate("dfd6efcb442a5c23b8e12b3bc98999bd" /* builtin-earring-stud-4mm */, "Classic 4 mm stud",
                new EarringConfiguration(EarringStyle.Stud, new OrnamentDimensions(8d, 8d, 1.2d, 0.8d, 0.5d),
                    EarringBackStyle.PushBack, OrnamentSide.Left, 1, 4d, false, false, 10.5d, 22d),
                "Round stud with a push back"),
            BuildEarringTemplate("3b92d3c70d755f8ab10edeaf4e337c70" /* builtin-earring-hoop-20mm */, "20 mm seamless hoop",
                new EarringConfiguration(EarringStyle.Hoop, new OrnamentDimensions(20d, 20d, 1d, 0.8d, 0.4d),
                    EarringBackStyle.HoopHinge, OrnamentSide.Left, 0, 0d, false, false, 10.5d, 20d),
                "Round-wire hoop with a hinge"),
            BuildEarringTemplate("7b4bc063649854bc991b503ae11bde77" /* builtin-earring-drop-pear */, "Pear drop earring",
                new EarringConfiguration(EarringStyle.Drop, new OrnamentDimensions(10d, 18d, 1.2d, 0.8d, 0.4d),
                    EarringBackStyle.PushBack, OrnamentSide.Left, 1, 5d, true, false, 10.5d, 22d),
                "Pear drop with a connector loop"),
            BuildEarringTemplate("fd728ff8c5c25f97985bab03b2d438c5" /* builtin-earring-jhumka */, "Jhumka with 12 bells",
                new EarringConfiguration(EarringStyle.Jhumka, new OrnamentDimensions(14d, 20d, 1.2d, 0.8d, 0.5d),
                    EarringBackStyle.PushBack, OrnamentSide.Left, 0, 0d, false, true, 10.5d, 22d),
                "Domed jhumka with a hanging fringe"),
            BuildEarringTemplate("81327d8d10585f6fb2f22e2f6f12f1a9" /* builtin-earring-huggie */, "Huggie band",
                new EarringConfiguration(EarringStyle.Huggie, new OrnamentDimensions(12d, 8d, 1.2d, 0.9d, 0.4d),
                    EarringBackStyle.HoopHinge, OrnamentSide.Left, 0, 0d, false, false, 10.5d, 12d),
                "Short thick-walled huggie"),
            BuildPendantTemplate("387589c6075a5a0ead19a36cc5e959b9" /* builtin-pendant-solitaire */, "Solitaire pendant",
                new PendantConfiguration(PendantStyle.Solitaire, new OrnamentDimensions(12d, 16d, 1.4d, 0.9d, 0.5d),
                    1, 5d, false, 0d, 4d, 0.9d, true, false, null), "Bezel-set solitaire"),
            BuildPendantTemplate("e18563c2d8ad53abaf48318b6d232147" /* builtin-pendant-halo */, "Halo pendant",
                new PendantConfiguration(PendantStyle.Halo, new OrnamentDimensions(14d, 18d, 1.4d, 0.9d, 0.5d),
                    1, 5d, false, 0d, 4d, 0.9d, true, false, null), "Halo of satellites around a centre stone"),
            BuildPendantTemplate("cb164329f1835ebcbf024bff4b2df67f" /* builtin-pendant-heart-locket */, "Heart locket",
                new PendantConfiguration(PendantStyle.HeartLocket, new OrnamentDimensions(16d, 16d, 2.4d, 0.9d, 0.4d),
                    0, 0d, true, 1.2d, 4d, 0.9d, false, false, null), "Hollow heart locket with a hinge"),
            BuildPendantTemplate("8eb34ba8590d57fab696c6312a2b7c9f" /* builtin-pendant-initial */, "Initial disc",
                new PendantConfiguration(PendantStyle.Initial, new OrnamentDimensions(12d, 12d, 1.4d, 0.9d, 0.5d),
                    0, 0d, false, 0d, 4d, 0.9d, false, true, "A"), "Engraved initial pendant"),
            BuildNecklaceTemplate("7551fc3b677655c6987e8718e5e892d6" /* builtin-chain-cable */, "Cable chain 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.Cable), "Classic alternating cable chain"),
            BuildNecklaceTemplate("74893b29eecd5b01a08340dadae3b5d7" /* builtin-chain-box */, "Box chain 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.Box), "Square box links"),
            BuildNecklaceTemplate("3c374a7b4dad53a4a73fb45d10cd7f0b" /* builtin-chain-rope */, "Rope chain 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.Rope), "Two interlaced strands"),
            BuildNecklaceTemplate("02ee06df59de5c07be4713a5eadb149a" /* builtin-chain-snake */, "Snake chain 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.Snake), "Closely stacked rings"),
            BuildNecklaceTemplate("5db26cd3c8ab588981e0c857489a111d" /* builtin-chain-curb */, "Curb chain 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.Curb), "Flat twisted links"),
            BuildNecklaceTemplate("f18aab14ebd758febcab04921c0eaff7" /* builtin-chain-figaro */, "Figaro chain 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.Figaro), "Long and short link groups"),
            BuildNecklaceTemplate("f039f160d515556c83eecc12822b6801" /* builtin-chain-ball */, "Ball chain 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.Ball), "Spheres at a fixed pitch"),
            BuildNecklaceTemplate("3d82931dde4d5c0d944bcb17b3c49e83" /* builtin-chain-bead */, "Bead necklace 450 mm",
                NecklaceConfiguration.Default(NecklaceStyle.BeadNecklace), "72 beads at 6 mm")
        };
        return templates.AsReadOnly();
    }

    private static OrnamentTemplate BuildEarringTemplate(string id, string name, EarringConfiguration configuration, string note) =>
        new(id, name, "Earrings", OrnamentCategory.Earring,
            new[] { new OrnamentComponentBlueprint(OrnamentComponentRole.Body, OrnamentSide.Left, name,
                OrnamentCategory.Earring, configuration.Style.ToString(), configuration.Dimensions,
                new Dictionary<string, double>
                {
                    ["stoneDiameter"] = configuration.StoneDiameterMillimeters,
                    ["postLength"] = configuration.PostLengthMillimeters,
                    ["hoopDiameter"] = configuration.HoopDiameterMillimeters
                },
                new Dictionary<string, string> { ["backStyle"] = configuration.BackStyle.ToString() },
                new Dictionary<string, bool>
                {
                    ["dropConnector"] = configuration.AddDropConnector,
                    ["decorativeFrame"] = configuration.AddDecorativeFrame
                },
                new Dictionary<string, int> { ["stoneCount"] = configuration.StoneCount }) },
            OrnamentTemplate.CurrentSchemaVersion, "Built-in template", note, isBuiltIn: true);

    private static OrnamentTemplate BuildPendantTemplate(string id, string name, PendantConfiguration configuration, string note) =>
        new(id, name, "Pendants", OrnamentCategory.Pendant,
            new[] { new OrnamentComponentBlueprint(OrnamentComponentRole.Body, OrnamentSide.Centre, name,
                OrnamentCategory.Pendant, configuration.Style.ToString(), configuration.Dimensions,
                new Dictionary<string, double>
                {
                    ["stoneDiameter"] = configuration.StoneDiameterMillimeters,
                    ["cavityDepth"] = configuration.CavityDepthMillimeters,
                    ["bailInner"] = configuration.BailInnerDiameterMillimeters,
                    ["bailWire"] = configuration.BailWireMillimeters
                },
                configuration.InitialText is null
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string> { ["text"] = configuration.InitialText },
                new Dictionary<string, bool>
                {
                    ["hollow"] = configuration.HollowConstruction,
                    ["raisedBezel"] = configuration.RaisedBezel,
                    ["recessedCentre"] = configuration.RecessedCentre
                },
                new Dictionary<string, int> { ["stoneCount"] = configuration.StoneCount }) },
            OrnamentTemplate.CurrentSchemaVersion, "Built-in template", note, isBuiltIn: true);

    private static OrnamentTemplate BuildNecklaceTemplate(string id, string name, NecklaceConfiguration configuration, string note) =>
        new(id, name, "Necklaces", OrnamentCategory.Necklace,
            new[] { new OrnamentComponentBlueprint(OrnamentComponentRole.Link, OrnamentSide.Centre, name,
                OrnamentCategory.Necklace, configuration.Style.ToString(), configuration.Dimensions,
                new Dictionary<string, double>
                {
                    ["length"] = configuration.LengthMillimeters,
                    ["linkLength"] = configuration.LinkLengthMillimeters,
                    ["linkWidth"] = configuration.LinkWidthMillimeters,
                    ["linkThickness"] = configuration.LinkThicknessMillimeters,
                    ["linkPitch"] = configuration.LinkPitchMillimeters,
                    ["beadDiameter"] = configuration.BeadDiameterMillimeters
                },
                new Dictionary<string, string> { ["clasp"] = configuration.Clasp.ToString() },
                new Dictionary<string, bool>
                {
                    ["addClasp"] = configuration.AddClasp,
                    ["hollowLinks"] = configuration.HollowLinks
                },
                new Dictionary<string, int>
                {
                    ["figaroRepeat"] = configuration.FigureEightRepeat,
                    ["beadCount"] = configuration.BeadCount
                }) },
            OrnamentTemplate.CurrentSchemaVersion, "Built-in template", note, isBuiltIn: true);
}
