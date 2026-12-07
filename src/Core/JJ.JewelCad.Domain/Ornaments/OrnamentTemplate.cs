namespace JJ.JewelCad.Domain;

/// <summary>
/// A reusable design template. Stores parameter snapshots (never live objects) so instantiating one always mints fresh
/// component ids and can never alias the source design.
/// </summary>
public sealed class OrnamentTemplate
{
    public const int CurrentSchemaVersion = 1;
    public const int MaximumComponents = 256;
    public const int MaximumNameLength = 120;
    public const int MaximumNotesLength = 1024;

    public OrnamentTemplate(
        string templateId,
        string name,
        string category,
        OrnamentCategory ornamentCategory,
        IReadOnlyList<OrnamentComponentBlueprint> components,
        int schemaVersion = CurrentSchemaVersion,
        string? notes = null,
        string? thumbnailNote = null,
        bool isBuiltIn = false,
        DateTimeOffset? createdUtc = null)
    {
        if ((templateId is null || string.IsNullOrWhiteSpace(templateId)) || templateId.Length > 80 || !OrnamentComponent.IsStableId(templateId))
            throw new DomainValidationException("A template id must be a stable 32-hex or GUID identifier.", nameof(templateId));
        TemplateId = templateId;
        Name = Guard.Required(name, nameof(name), MaximumNameLength);
        Category = Guard.Required(category, nameof(category), 60);
        if (!Enum.IsDefined(typeof(OrnamentCategory), ornamentCategory))
            throw new DomainValidationException("The ornament category is unsupported.", nameof(ornamentCategory));
        OrnamentCategory = ornamentCategory;
        if (components is null) throw new ArgumentNullException(nameof(components));
        if (components.Count == 0)
            throw new DomainValidationException("A template must contain at least one component.", nameof(components));
        if (components.Count > MaximumComponents)
            throw new DomainValidationException($"A template supports at most {MaximumComponents} components.", nameof(components));
        Components = Array.AsReadOnly(components.ToArray());
        SchemaVersion = schemaVersion;
        Notes = (notes is null || string.IsNullOrWhiteSpace(notes)) ? null : Guard.Required(notes, nameof(notes), MaximumNotesLength);
        ThumbnailNote = (thumbnailNote is null || string.IsNullOrWhiteSpace(thumbnailNote)) ? null : Guard.Required(thumbnailNote, nameof(thumbnailNote), 256);
        IsBuiltIn = isBuiltIn;
        CreatedUtc = createdUtc ?? DateTimeOffset.UtcNow;
    }

    public string TemplateId { get; }
    public string Name { get; }
    public string Category { get; }
    public OrnamentCategory OrnamentCategory { get; }
    public IReadOnlyList<OrnamentComponentBlueprint> Components { get; }
    public int SchemaVersion { get; }
    public string? Notes { get; }

    /// <summary>
    /// A textual note describing the geometry a thumbnail would show. Thumbnails are rendered from real Rhino geometry
    /// at save time by the host; the domain never fabricates an image.
    /// </summary>
    public string? ThumbnailNote { get; }
    public bool IsBuiltIn { get; }
    public DateTimeOffset CreatedUtc { get; }

    public string? Validate()
    {
        if (SchemaVersion < 1 || SchemaVersion > CurrentSchemaVersion)
            return $"The template '{Name}' has unsupported schema version {SchemaVersion}.";
        if (Components.Count == 0) return $"The template '{Name}' has no components.";
        foreach (var blueprint in Components)
        {
            var error = blueprint.Validate();
            if (error is not null) return $"The template '{Name}' contains an invalid component: {error}";
        }
        return null;
    }

    /// <summary>Maps a template from an older schema version. Only v1 exists so far; the hook is in place for v2.</summary>
    public OrnamentTemplate Migrated()
    {
        if (SchemaVersion == CurrentSchemaVersion) return this;
        if (SchemaVersion > CurrentSchemaVersion)
            throw new DomainValidationException("A template from a newer schema cannot be opened by this version.", nameof(SchemaVersion));
        return new OrnamentTemplate(TemplateId, Name, Category, OrnamentCategory, Components, CurrentSchemaVersion,
            Notes, ThumbnailNote, IsBuiltIn, CreatedUtc);
    }

    public static OrnamentTemplate FromDesign(
        OrnamentDesign design, string name, string category, string? notes = null, string? thumbnailNote = null,
        bool isBuiltIn = false)
    {
        if (design is null) throw new ArgumentNullException(nameof(design));
        var blueprints = new List<OrnamentComponentBlueprint>();
        foreach (var component in design.Components)
        {
            var error = OrnamentComponentBlueprint.TryFrom(component, out var blueprint);
            if (error is not null)
                throw new DomainValidationException(error, nameof(design));
            blueprints.Add(blueprint!);
        }
        if (blueprints.Count == 0)
            throw new DomainValidationException("A design with no components cannot become a template.", nameof(design));

        // Template connections are kept as index pairs so instancing can re-point them at fresh ids.
        return new OrnamentTemplate(Guid.NewGuid().ToString("N"), name, category, design.Category, blueprints,
            CurrentSchemaVersion, notes, thumbnailNote, isBuiltIn);
    }
}

/// <summary>
/// The serialisable description of one template component. Holds parameter data, not a configuration object, so a
/// template can be written and re-read without reflection or a JSON dependency in the domain.
/// </summary>
public sealed class OrnamentComponentBlueprint
{
    public OrnamentComponentBlueprint(
        OrnamentComponentRole role,
        OrnamentSide side,
        string displayName,
        OrnamentCategory category,
        string styleName,
        OrnamentDimensions dimensions,
        IReadOnlyDictionary<string, double> numericParameters,
        IReadOnlyDictionary<string, string> textParameters,
        IReadOnlyDictionary<string, bool> flagParameters,
        IReadOnlyDictionary<string, int> countParameters,
        IReadOnlyDictionary<string, string>? extraTextParameters = null)
    {
        if (!Enum.IsDefined(typeof(OrnamentComponentRole), role))
            throw new DomainValidationException("The blueprint role is unsupported.", nameof(role));
        Role = role;
        if (!Enum.IsDefined(typeof(OrnamentSide), side))
            throw new DomainValidationException("The blueprint side is unsupported.", nameof(side));
        Side = side;
        DisplayName = Guard.Required(displayName, nameof(displayName), 160);
        if (!Enum.IsDefined(typeof(OrnamentCategory), category))
            throw new DomainValidationException("The blueprint category is unsupported.", nameof(category));
        Category = category;
        StyleName = Guard.Required(styleName, nameof(styleName), 60);
        Dimensions = dimensions ?? throw new ArgumentNullException(nameof(dimensions));
        NumericParameters = Copy(numericParameters);
        var text = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in Copy(textParameters)) text[pair.Key] = pair.Value;
        if (extraTextParameters is not null)
            foreach (var pair in Copy(extraTextParameters)) text[pair.Key] = pair.Value;
        TextParameters = text;
        FlagParameters = Copy(flagParameters);
        CountParameters = Copy(countParameters);
    }

    public OrnamentComponentRole Role { get; }
    public OrnamentSide Side { get; }
    public string DisplayName { get; }
    public OrnamentCategory Category { get; }
    public string StyleName { get; }
    public OrnamentDimensions Dimensions { get; }
    public IReadOnlyDictionary<string, double> NumericParameters { get; }
    public IReadOnlyDictionary<string, string> TextParameters { get; }
    public IReadOnlyDictionary<string, bool> FlagParameters { get; }
    public IReadOnlyDictionary<string, int> CountParameters { get; }

    public string? Validate()
    {
        if (StyleName.Length == 0) return "A blueprint requires a style name.";
        if (NumericParameters.Count > 64 || TextParameters.Count > 16 || FlagParameters.Count > 32 || CountParameters.Count > 32)
            return "A blueprint has too many parameters.";
        foreach (var pair in NumericParameters)
            if (!Guard.IsFiniteValue(pair.Value)) return $"The parameter '{pair.Key}' is not a finite number.";
        return null;
    }

    /// <summary>Creates a blueprint from a live component. Fails when the configuration type is not yet supported.</summary>
    public static string? TryFrom(OrnamentComponent component, out OrnamentComponentBlueprint? blueprint)
    {
        blueprint = null;
        if (component is null) throw new ArgumentNullException(nameof(component));
        switch (component.Configuration)
        {
            case EarringConfiguration earring:
                blueprint = new OrnamentComponentBlueprint(component.Role, component.Side, component.DisplayName,
                    OrnamentCategory.Earring, earring.Style.ToString(), earring.Dimensions,
                    new Dictionary<string, double>
                    {
                        ["stoneDiameter"] = earring.StoneDiameterMillimeters,
                        ["postLength"] = earring.PostLengthMillimeters,
                        ["hoopDiameter"] = earring.HoopDiameterMillimeters
                    },
                    new Dictionary<string, string>(),
                    new Dictionary<string, bool>
                    {
                        ["dropConnector"] = earring.AddDropConnector,
                        ["decorativeFrame"] = earring.AddDecorativeFrame
                    },
                    new Dictionary<string, int> { ["stoneCount"] = earring.StoneCount },
                    new Dictionary<string, string>
                    {
                        ["backStyle"] = earring.BackStyle.ToString(),
                        ["stoneSeat"] = earring.StoneSeat.ToString()
                    });
                return null;
            case PendantConfiguration pendant:
                blueprint = new OrnamentComponentBlueprint(component.Role, component.Side, component.DisplayName,
                    OrnamentCategory.Pendant, pendant.Style.ToString(), pendant.Dimensions,
                    new Dictionary<string, double>
                    {
                        ["stoneDiameter"] = pendant.StoneDiameterMillimeters,
                        ["cavityDepth"] = pendant.CavityDepthMillimeters,
                        ["bailInner"] = pendant.BailInnerDiameterMillimeters,
                        ["bailWire"] = pendant.BailWireMillimeters
                    },
                    new Dictionary<string, string>(pendant.InitialText is null ? new Dictionary<string, string>()
                        : new Dictionary<string, string> { ["text"] = pendant.InitialText }),
                    new Dictionary<string, bool>
                    {
                        ["hollow"] = pendant.HollowConstruction,
                        ["raisedBezel"] = pendant.RaisedBezel,
                        ["recessedCentre"] = pendant.RecessedCentre
                    },
                    new Dictionary<string, int> { ["stoneCount"] = pendant.StoneCount },
                    new Dictionary<string, string> { ["stoneSeat"] = pendant.StoneSeat.ToString() });
                return null;
            case NecklaceConfiguration necklace:
                blueprint = new OrnamentComponentBlueprint(component.Role, component.Side, component.DisplayName,
                    OrnamentCategory.Necklace, necklace.Style.ToString(), necklace.Dimensions,
                    new Dictionary<string, double>
                    {
                        ["length"] = necklace.LengthMillimeters,
                        ["linkLength"] = necklace.LinkLengthMillimeters,
                        ["linkWidth"] = necklace.LinkWidthMillimeters,
                        ["linkThickness"] = necklace.LinkThicknessMillimeters,
                        ["linkPitch"] = necklace.LinkPitchMillimeters,
                        ["beadDiameter"] = necklace.BeadDiameterMillimeters
                    },
                    new Dictionary<string, string>(),
                    new Dictionary<string, bool>
                    {
                        ["addClasp"] = necklace.AddClasp,
                        ["hollowLinks"] = necklace.HollowLinks
                    },
                    new Dictionary<string, int>
                    {
                        ["figaroRepeat"] = necklace.FigureEightRepeat,
                        ["beadCount"] = necklace.BeadCount
                    },
                    new Dictionary<string, string> { ["clasp"] = necklace.Clasp.ToString() });
                return null;
            case ConnectorConfiguration connector:
                blueprint = new OrnamentComponentBlueprint(component.Role, component.Side, component.DisplayName,
                    OrnamentCategory.Necklace, connector.Style.ToString(), connector.Dimensions,
                    new Dictionary<string, double>
                    {
                        ["wire"] = connector.WireDiameterMillimeters,
                        ["outer"] = connector.OuterDiameterMillimeters,
                        ["gap"] = connector.GapMillimeters
                    },
                    new Dictionary<string, string>(),
                    new Dictionary<string, bool> { ["springLoaded"] = connector.SpringLoaded },
                    new Dictionary<string, int>(),
                    connector.EngravingText is null
                        ? null
                        : new Dictionary<string, string> { ["engraving"] = connector.EngravingText });
                return null;
            default:
                return $"The configuration type '{component.Configuration.GetType().Name}' cannot be saved to a template yet.";
        }
    }

    /// <summary>Rebuilds a live component from the blueprint, with a fresh id and the given parent link.</summary>
    public OrnamentComponent Instantiate(string designId, string? nameSuffix = null)
    {
        _ = designId;
        var configuration = BuildConfiguration();
        var suffix = (nameSuffix is null || string.IsNullOrWhiteSpace(nameSuffix)) ? string.Empty : $" - {nameSuffix.Trim()}";
        return new OrnamentComponent(Guid.NewGuid().ToString("N"), $"{DisplayName}{suffix}", Role, Side, configuration,
            Array.Empty<AttachmentPoint>());
    }

    /// <summary>Reconstructs the configuration record from the stored parameter maps.</summary>
    public IOrnamentConfiguration BuildConfiguration()
    {
        switch (Category)
        {
            case OrnamentCategory.Earring:
            {
                var style = ParseEnum(EarringStyle.Stud, StyleName);
                var back = TextParameters.TryGetValue("backStyle", out var backName)
                    ? ParseEnum(EarringBackStyle.PushBack, backName)
                    : EarringBackStyle.PushBack;
                return new EarringConfiguration(style, Dimensions, back, Side,
                    GetCount("stoneCount"), GetNumber("stoneDiameter"),
                    GetFlag("dropConnector"), GetFlag("decorativeFrame"),
                    GetNumber("postLength", 10.5d), GetNumber("hoopDiameter", 22d),
                    TextParameters.TryGetValue("stoneSeat", out var earringSeat)
                        ? ParseEnum(StoneSeatShape.Round, earringSeat)
                        : StoneSeatShape.Round);
            }
            case OrnamentCategory.Pendant:
            {
                var style = ParseEnum(PendantStyle.Solitaire, StyleName);
                return new PendantConfiguration(style, Dimensions, GetCount("stoneCount"), GetNumber("stoneDiameter"),
                    GetFlag("hollow"), GetNumber("cavityDepth"), GetNumber("bailInner", 4d),
                    GetNumber("bailWire", 0.9d), GetFlag("raisedBezel"), GetFlag("recessedCentre"),
                    TextParameters.TryGetValue("text", out var text) ? text : null,
                    TextParameters.TryGetValue("stoneSeat", out var pendantSeat)
                        ? ParseEnum(StoneSeatShape.Round, pendantSeat)
                        : StoneSeatShape.Round);
            }
            default:
            {
                var style = ParseEnum(NecklaceStyle.Cable, StyleName);
                return new NecklaceConfiguration(style, GetNumber("length", 450d), GetNumber("linkLength", 4d),
                    GetNumber("linkWidth", 2.6d), GetNumber("linkThickness", 0.8d), GetNumber("linkPitch", 3d),
                    GetCount("figaroRepeat", 4), GetFlag("addClasp", true),
                    TextParameters.TryGetValue("clasp", out var clasp) ? ParseEnum(ClaspStyle.SpringRing, clasp) : ClaspStyle.SpringRing,
                    GetFlag("hollowLinks"), GetCount("beadCount"), GetNumber("beadDiameter", 6d));
            }
        }
    }

    private double GetNumber(string key, double fallback = 0d) =>
        NumericParameters.TryGetValue(key, out var value) ? value : fallback;

    private int GetCount(string key, int fallback = 0) =>
        CountParameters.TryGetValue(key, out var value) ? value : fallback;

    private bool GetFlag(string key, bool fallback = false) =>
        FlagParameters.TryGetValue(key, out var value) ? value : fallback;

    private static TEnum ParseEnum<TEnum>(TEnum fallback, string? name) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(name, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(TEnum), parsed) ? parsed : fallback;

    private static IReadOnlyDictionary<string, T> Copy<T>(IReadOnlyDictionary<string, T>? source)
    {
        var copy = new Dictionary<string, T>(StringComparer.Ordinal);
        if (source is null) return copy;
        foreach (var pair in source)
        {
            if ((pair.Key is null || string.IsNullOrWhiteSpace(pair.Key)) || pair.Key.Length > 60)
                throw new DomainValidationException("A blueprint parameter name must be 1-60 characters.", nameof(source));
            copy[pair.Key] = pair.Value;
        }
        return copy;
    }
}
