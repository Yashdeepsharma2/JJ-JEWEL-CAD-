using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Services;

/// <summary>
/// Reusable ring design template library: stable identifiers, save/load/duplicate/edit, versioning,
/// search and filtering, and corruption-tolerant import. Persistence is delegated to
/// <see cref="IRingDesignTemplateStore"/>; this class contains no file or JSON concerns.
/// </summary>
public sealed class RingDesignTemplateLibrary
{
    private const int MaximumTemplates = 2_000;

    private readonly IRingDesignTemplateStore _store;

    public RingDesignTemplateLibrary(IRingDesignTemplateStore store) =>
        _store = store ?? throw new ArgumentNullException(nameof(store));

    public IReadOnlyList<RingDesignTemplate> List(string? search = null, string? category = null)
    {
        var templates = LoadAll(out _);
        var query = search?.Trim();
        return templates
            .Where(template => category is null || string.Equals(template.Category, category, StringComparison.OrdinalIgnoreCase))
            .Where(template => query is null || query.Length == 0 ||
                               template.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               template.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               template.Parameters.Style.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            .OrderBy(template => template.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(template => template.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<string> Categories() =>
        LoadAll(out _).Select(template => template.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    public RingDesignTemplate Get(string templateId)
    {
        var template = LoadAll(out _).FirstOrDefault(item => string.Equals(item.TemplateId, templateId, StringComparison.OrdinalIgnoreCase));
        if (template is null)
            throw new RingDesignTemplateNotFoundException(templateId);
        return template;
    }

    public RingDesignTemplate SaveNew(RingDesignParameters parameters, string name, string category, string? previewNote = null)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));
        var templates = LoadAll(out _).ToList();
        if (templates.Count >= MaximumTemplates)
            throw new InvalidOperationException($"The ring design library is full ({MaximumTemplates} templates).");
        var template = new RingDesignTemplate(
            Guid.NewGuid().ToString("D"),
            name,
            category,
            RingDesignTemplate.CurrentVersion,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            previewNote,
            parameters);
        templates.Add(template);
        _store.SaveAll(templates);
        return template;
    }

    public RingDesignTemplate Save(RingDesignTemplate template)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        var templates = LoadAll(out var diagnostics).ToList();
        var existingIndex = templates.FindIndex(item => string.Equals(item.TemplateId, template.TemplateId, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
            templates[existingIndex] = template;
        else
        {
            if (templates.Count >= MaximumTemplates)
                throw new InvalidOperationException($"The ring design library is full ({MaximumTemplates} templates).");
            templates.Add(template);
        }
        _store.SaveAll(templates);
        return template;
    }

    public RingDesignTemplate Rename(string templateId, string name, string? previewNote = null)
    {
        var template = Get(templateId);
        return Save(template.Renamed(name, previewNote));
    }

    public RingDesignTemplate SaveParameters(string templateId, RingDesignParameters parameters)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));
        var template = Get(templateId);
        return Save(template.WithParameters(parameters));
    }

    public RingDesignTemplate Duplicate(string templateId, string name)
    {
        var template = Get(templateId);
        var newId = Guid.NewGuid().ToString("D");
        return Save(template.DuplicatedAs(newId, name));
    }

    public bool Remove(string templateId)
    {
        var templates = LoadAll(out _).ToList();
        var removed = templates.RemoveAll(item => string.Equals(item.TemplateId, templateId, StringComparison.OrdinalIgnoreCase)) > 0;
        if (removed) _store.SaveAll(templates);
        return removed;
    }

    /// <summary>Loads templates, skipping corrupted entries, and reports what was skipped. Never throws for data problems.</summary>
    public (IReadOnlyList<RingDesignTemplate> Templates, IReadOnlyList<string> Diagnostics) LoadWithDiagnostics() =>
        (LoadAll(out var diagnostics), diagnostics);

    private IReadOnlyList<RingDesignTemplate> LoadAll(out IReadOnlyList<string> diagnostics)
    {
        diagnostics = Array.Empty<string>();
        try
        {
            return _store.LoadAll(out diagnostics) ?? Array.Empty<RingDesignTemplate>();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException or DomainValidationException)
        {
            diagnostics = new[] { $"The ring design template store could not be read: {exception.GetType().Name}." };
            return Array.Empty<RingDesignTemplate>();
        }
    }
}

/// <summary>Thrown when a template identifier does not resolve inside the library.</summary>
public sealed class RingDesignTemplateNotFoundException : Exception
{
    public RingDesignTemplateNotFoundException(string templateId)
        : base($"No ring design template exists with identifier '{templateId}'.") =>
        TemplateId = templateId;

    public string TemplateId { get; }
}
