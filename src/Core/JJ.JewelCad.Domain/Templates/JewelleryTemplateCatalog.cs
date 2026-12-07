namespace JJ.JewelCad.Domain.Templates;

/// <summary>How a template search is narrowed and ordered. Every order is stable so a paged list does not shuffle.</summary>
public sealed record TemplateSearchQuery(
    string? Text = null,
    TemplateCategory? Category = null,
    TemplateKind? Kind = null,
    TemplateEngine? Engine = null,
    TemplateStyle? Style = null,
    IReadOnlyList<string>? Tags = null,
    bool BuiltInOnly = false,
    bool UserCreatedOnly = false)
{
    public static TemplateSearchQuery All { get; } = new();
}

/// <summary>How results are ordered.</summary>
public enum TemplateSortOrder
{
    Name = 0,
    Category = 1,
    Newest = 2,
    Version = 3
}

/// <summary>One search result, carrying the reason it matched so a browser can explain itself.</summary>
public sealed record TemplateSearchHit(JewelleryTemplate Template, int Score, IReadOnlyList<string> MatchedOn)
{
    public string TemplateId => Template.TemplateId;
    public TemplateMetadata Metadata => Template.Metadata;
}

/// <summary>
/// The template catalogue: registration, discovery and lifecycle.
///
/// Thread-safe by a single lock, for the same reason the Phase 12 catalogue is: the browser reads while an import may be
/// writing, and a partially visible catalogue would be worse than a slow one.
///
/// Registration refuses to overwrite a version, and refuses to move a version backwards, exactly as the component
/// catalogue does. Those two rules are what stop a saved project from regenerating different geometry than it was
/// saved with.
/// </summary>
public sealed class JewelleryTemplateCatalog
{
    public const int MaximumTemplates = 2000;

    private readonly object _gate = new();
    private readonly Dictionary<string, SortedDictionary<int, JewelleryTemplate>> _byId = new(StringComparer.Ordinal);
    private readonly HashSet<string> _builtInIds = new(StringComparer.Ordinal);

    /// <summary>Ids of templates that shipped with the application and cannot be deleted by a user.</summary>
    public IReadOnlyList<string> BuiltInIds
    {
        get { lock (_gate) return _builtInIds.OrderBy(id => id, StringComparer.Ordinal).ToArray(); }
    }

    public int Count
    {
        get
        {
            lock (_gate) return _byId.Values.Sum(versions => versions.Count);
        }
    }

    /// <summary>
    /// Registers a template. Returns the stored instance, which may be the one supplied.
    ///
    /// Throws <see cref="DomainValidationException"/> for the three cases a catalogue must never silently accept:
    /// a structurally invalid template, a different definition under an existing identity, and a version that moves
    /// backwards.
    /// </summary>
    public JewelleryTemplate Register(JewelleryTemplate template)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));

        var issues = template.Validate();
        var error = issues.FirstOrDefault(issue => issue.Severity == GeometryValidationSeverity.Error);
        if (error is not null)
            throw new DomainValidationException(
                $"Template '{template.TemplateId}' failed validation: {error.Message}", nameof(template));

        lock (_gate)
        {
            var id = template.TemplateId;
            var version = template.Metadata.Version;

            if (!_byId.TryGetValue(id, out var versions))
            {
                if (_byId.Count >= MaximumTemplates)
                    throw new DomainValidationException(
                        $"The template catalogue is capped at {MaximumTemplates} templates.", nameof(template));
                versions = new SortedDictionary<int, JewelleryTemplate>();
                _byId[id] = versions;
            }
            else if (versions.TryGetValue(version, out var existing))
            {
                if (ReferenceEquals(existing, template)) return existing;
                // Two different templates under one identity is the one thing a versioned catalogue must never permit:
                // a design saved against this version would reopen with different geometry.
                if (!ExistingMatches(existing, template))
                    throw new DomainValidationException(
                        $"Template '{id}' is already registered at version {version} with different content. " +
                        "Publish a new version instead of reusing this one.", nameof(template));
                return existing;
            }

            if (versions.Count > 0)
            {
                var highest = versions.Keys.Max();
                if (version < highest)
                    throw new DomainValidationException(
                        $"Template '{id}' is already registered at version {highest}; version {version} would move it " +
                        "backwards and break saved designs.", nameof(template));
            }

            versions[version] = template;
            if (template.Metadata.IsBuiltIn) _builtInIds.Add(id);
            return template;
        }
    }

    /// <summary>Registers many templates, all-or-nothing in the sense that a failure leaves earlier ones registered.
    /// Returns the reason for each template that failed rather than aborting the batch, so one bad template in an
    /// imported package does not cost the user the rest.</summary>
    public IReadOnlyList<string> RegisterMany(IEnumerable<JewelleryTemplate> templates)
    {
        if (templates is null) throw new ArgumentNullException(nameof(templates));
        var failures = new List<string>();
        foreach (var template in templates)
        {
            if (template is null) continue;
            try
            {
                Register(template);
            }
            catch (DomainValidationException exception)
            {
                failures.Add($"{template.TemplateId}@{template.Metadata.Version}: {exception.Message}");
            }
        }
        return failures.AsReadOnly();
    }

    /// <summary>A specific version, or null.</summary>
    public JewelleryTemplate? Find(string templateId, int? version = null)
    {
        if ((templateId is null || string.IsNullOrWhiteSpace(templateId))) return null;
        lock (_gate)
        {
            if (!_byId.TryGetValue(templateId, out var versions) || versions.Count == 0) return null;
            return version is { } requested
                ? versions.TryGetValue(requested, out var exact) ? exact : null
                : versions.Values.Last();
        }
    }

    /// <summary>Every version of a template, oldest first. Used by the version-history view and by migration.</summary>
    public IReadOnlyList<JewelleryTemplate> Versions(string templateId)
    {
        if ((templateId is null || string.IsNullOrWhiteSpace(templateId))) return Array.Empty<JewelleryTemplate>();
        lock (_gate)
            return _byId.TryGetValue(templateId, out var versions) ? versions.Values.ToArray() : Array.Empty<JewelleryTemplate>();
    }

    /// <summary>Every template at its highest version, in id order. This is what the browser lists.</summary>
    public IReadOnlyList<JewelleryTemplate> Snapshot()
    {
        lock (_gate)
            return _byId.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Value.Values.Last())
                .ToArray();
    }

    /// <summary>
    /// Resolves the template a saved design recorded, falling back to the highest version when the exact one is gone.
    ///
    /// The fallback is explicit about itself: a design saved against v2 that reopens against v4 may not match the design
    /// the user saved, so the caller is told which version it actually got.
    /// </summary>
    public TemplateResolution Resolve(string templateId, int? recordedVersion)
    {
        if ((templateId is null || string.IsNullOrWhiteSpace(templateId)))
            return new TemplateResolution(null, false, false, "No template id was recorded.");
        lock (_gate)
        {
            if (!_byId.TryGetValue(templateId, out var versions) || versions.Count == 0)
                return new TemplateResolution(null, false, false,
                    $"Template '{templateId}' is not installed. The design can still be opened, but it cannot be " +
                    "regenerated until the template is restored.");

            if (recordedVersion is { } recorded && versions.TryGetValue(recorded, out var exact))
                return new TemplateResolution(exact, true, false, null);

            var latest = versions.Values.Last();
            var reason = recordedVersion is { } missing
                ? $"Version {missing} of '{templateId}' is not installed; version {latest.Metadata.Version} was used " +
                  "instead, so the design may differ from the one that was saved."
                : null;
            return new TemplateResolution(latest, false, true, reason);
        }
    }

    /// <summary>
    /// Removes a user template. Refuses a built-in template, because it is not stored anywhere the user can delete it
    /// from and the next start would restore it anyway.
    /// </summary>
    public bool Remove(string templateId, bool force = false)
    {
        if ((templateId is null || string.IsNullOrWhiteSpace(templateId))) return false;
        lock (_gate)
        {
            if (!_byId.ContainsKey(templateId)) return false;
            if (_builtInIds.Contains(templateId) && !force) return false;
            _byId.Remove(templateId);
            _builtInIds.Remove(templateId);
            return true;
        }
    }

    /// <summary>
    /// Searches the catalogue.
    ///
    /// Scoring mirrors the component catalogue so the two browsers behave the same way: id beats name beats tag beats
    /// description, and a text match is case- and accent-folded phrase containment. That consistency is worth more than
    /// a marginally cleverer algorithm, because a user who learns to search one panel should not have to learn the
    /// other.
    /// </summary>
    public IReadOnlyList<TemplateSearchHit> Search(TemplateSearchQuery? query = null,
        TemplateSortOrder sort = TemplateSortOrder.Name, bool descending = false)
    {
        query ??= TemplateSearchQuery.All;
        var text = (query.Text is null || string.IsNullOrWhiteSpace(query.Text)) ? null : Fold(query.Text.Trim());
        var tags = query.Tags is null
            ? Array.Empty<string>()
            : query.Tags.Where(tag => !(tag is null || string.IsNullOrWhiteSpace(tag)))
                .Select(tag => tag.Trim().ToLowerInvariant()).ToArray();

        List<TemplateSearchHit> hits = new();
        lock (_gate)
        {
            foreach (var pair in _byId)
            {
                var template = pair.Value.Values.Last();
                var metadata = template.Metadata;

                if (query.Category is { } category && metadata.Category != category) continue;
                if (query.Kind is { } kind && metadata.Kind != kind) continue;
                if (query.Engine is { } engine && metadata.Engine != engine) continue;
                if (query.Style is { } style && !metadata.Styles.Contains(style)) continue;
                if (query.BuiltInOnly && !metadata.IsBuiltIn) continue;
                if (query.UserCreatedOnly && metadata.IsBuiltIn) continue;
                if (tags.Length > 0 && !tags.All(tag => metadata.Tags.Contains(tag, StringComparer.Ordinal))) continue;

                var matchedOn = new List<string>();
                var score = 0;
                if (text is not null)
                {
                    if (Fold(metadata.TemplateId).Contains(text, StringComparison.Ordinal))
                    {
                        score += 100;
                        matchedOn.Add("id");
                    }
                    if (Fold(metadata.Name).Contains(text, StringComparison.Ordinal))
                    {
                        score += 60;
                        matchedOn.Add("name");
                    }
                    if (metadata.Tags.Any(tag => Fold(tag).Contains(text, StringComparison.Ordinal)))
                    {
                        score += 30;
                        matchedOn.Add("tag");
                    }
                    if (Fold(metadata.Description).Contains(text, StringComparison.Ordinal))
                    {
                        score += 10;
                        matchedOn.Add("description");
                    }
                    if (score == 0) continue;
                }

                hits.Add(new TemplateSearchHit(template, score, matchedOn.AsReadOnly()));
            }
        }

        var ordered = sort switch
        {
            TemplateSortOrder.Category => hits
                .OrderBy(hit => hit.Metadata.Category)
                .ThenBy(hit => hit.Metadata.Name, StringComparer.OrdinalIgnoreCase),
            TemplateSortOrder.Newest => hits
                .OrderByDescending(hit => hit.Metadata.CreatedAt)
                .ThenBy(hit => hit.Metadata.TemplateId, StringComparer.Ordinal),
            TemplateSortOrder.Version => hits
                .OrderByDescending(hit => hit.Metadata.Version)
                .ThenBy(hit => hit.Metadata.TemplateId, StringComparer.Ordinal),
            _ => hits
                .OrderByDescending(hit => hit.Score)
                .ThenBy(hit => hit.Metadata.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(hit => hit.Metadata.TemplateId, StringComparer.Ordinal)
        };

        return Array.AsReadOnly((descending ? ordered.Reverse() : ordered).ToArray());
    }

    /// <summary>Lower-case accent folding, matching the component catalogue's behaviour so both searches feel the same.</summary>
    public static string Fold(string text)
    {
        if ((text is null || string.IsNullOrEmpty(text))) return string.Empty;
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var character in text)
        {
            builder.Append(char.ToLowerInvariant(character) switch
            {
                'á' or 'à' or 'â' or 'ä' or 'ã' or 'å' => 'a',
                'é' or 'è' or 'ê' or 'ë' => 'e',
                'í' or 'ì' or 'î' or 'ï' => 'i',
                'ó' or 'ò' or 'ô' or 'ö' or 'õ' => 'o',
                'ú' or 'ù' or 'û' or 'ü' => 'u',
                'ç' => 'c',
                'ñ' => 'n',
                'ß' => 's',
                var lowered => lowered
            });
        }
        return builder.ToString();
    }

    /// <summary>
    /// Two templates are the same under one identity when their metadata and their configuration match. Compared on
    /// content rather than reference, because a store round trip produces a new object for the same template.
    /// </summary>
    private static bool ExistingMatches(JewelleryTemplate existing, JewelleryTemplate candidate) =>
        string.Equals(existing.Metadata.Name, candidate.Metadata.Name, StringComparison.Ordinal) &&
        existing.Metadata.Category == candidate.Metadata.Category &&
        existing.Metadata.Kind == candidate.Metadata.Kind &&
        existing.Metadata.Engine == candidate.Metadata.Engine &&
        string.Equals(existing.Metadata.Description, candidate.Metadata.Description, StringComparison.Ordinal) &&
        existing.Metadata.Tags.SequenceEqual(candidate.Metadata.Tags, StringComparer.Ordinal) &&
        string.Equals(existing.Configuration.Fingerprint(), candidate.Configuration.Fingerprint(), StringComparison.Ordinal) &&
        existing.Dependencies.SequenceEqual(candidate.Dependencies) &&
        existing.ComponentRecipes.SequenceEqual(candidate.ComponentRecipes);
}

/// <summary>
/// The template a design resolves to, whether the recorded version was found, and why if it was not.
///
/// <see cref="UsedFallbackVersion"/> is the field that matters: a design regenerated from a different version than it
/// was saved with can look perfectly successful while producing different geometry.
/// </summary>
public sealed record TemplateResolution(
    JewelleryTemplate? Template,
    bool ExactVersion,
    bool UsedFallbackVersion,
    string? Message)
{
    public bool Found => Template is not null;
}
