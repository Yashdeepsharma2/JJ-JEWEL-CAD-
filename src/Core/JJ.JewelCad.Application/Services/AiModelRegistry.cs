using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Models;

namespace JJ.JewelCad.Application.Services;

/// <summary>Bounded thread-safe registry. Discovery can observe identity, never grant capabilities/paid consent.</summary>
public sealed class AiModelRegistry
{
    private readonly object _sync = new();
    private readonly Dictionary<string, AiModelRegistration> _entries = new(StringComparer.Ordinal);
    private readonly HashSet<string> _favourites = new(StringComparer.Ordinal);
    private readonly Dictionary<ModelTask, string> _defaults = new();
    public const int MaximumEntries = 1000;
    private static string Key(string provider, string model) => provider.Length + ":" + provider + model;

    public void Register(AiModelRegistration entry)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));
        entry.Validate();
        lock (_sync)
        {
            var key = Key(entry.ProviderId, entry.ModelId);
            if (!_entries.ContainsKey(key) && _entries.Count >= MaximumEntries) throw new DomainValidationException("Model registry capacity reached; no partial replacement.");
            _entries[key] = entry;
        }
    }
    public IReadOnlyList<AiModelRegistration> Search(string? provider = null, string? query = null, ModelCapabilities required = ModelCapabilities.Unknown,
        bool favouritesOnly = false)
    {
        lock (_sync)
            return _entries.Values.Where(e => (provider is null || e.ProviderId == provider) &&
                (string.IsNullOrWhiteSpace(query) || (e.ModelId + " " + e.DisplayName).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) &&
                (e.Capabilities & required) == required && (!favouritesOnly || _favourites.Contains(Key(e.ProviderId, e.ModelId))))
                .OrderBy(e => e.ProviderId, StringComparer.Ordinal).ThenBy(e => e.ModelId, StringComparer.Ordinal).ToArray();
    }
    public void ObserveCatalogue(string providerId, IReadOnlyList<string> modelIds, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(providerId) || providerId.Length > 120 || providerId.Any(char.IsControl) || providerId != providerId.Trim())
            throw new DomainValidationException("A bounded exact provider identity is required.");
        if (modelIds is null || modelIds.Count > MaximumEntries || modelIds.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 160 || id.Any(char.IsControl) || id != id.Trim()) ||
            modelIds.Distinct(StringComparer.Ordinal).Count() != modelIds.Count) throw new DomainValidationException("Ambiguous or oversized model catalogue.");
        lock (_sync)
        {
            var known = _entries.Values.Where(e => e.ProviderId == providerId).ToArray();
            var missing = modelIds.Count(id => !_entries.ContainsKey(Key(providerId, id)));
            if (_entries.Count + missing > MaximumEntries) throw new DomainValidationException("Model catalogue exceeds registry capacity; previous snapshot retained.");
            var incoming = new HashSet<string>(modelIds, StringComparer.Ordinal);
            foreach (var entry in known)
                _entries[Key(providerId, entry.ModelId)] = entry with { Availability = incoming.Contains(entry.ModelId) ? ModelAvailability.Available : ModelAvailability.Unavailable, ObservedAt = now };
            foreach (var id in modelIds.Where(id => !_entries.ContainsKey(Key(providerId, id))))
            {
                var entry = new AiModelRegistration(1, providerId, id, id, null, ModelCapabilities.Unknown, null,
                    ModelCostStatus.Unknown, null, null, null, null, null, ModelAvailability.Available, now, false);
                entry.Validate(); _entries.Add(Key(providerId, id), entry);
            }
        }
    }
    public void SetFavourite(string provider, string model, bool enabled)
    {
        lock (_sync) { var key = Existing(provider, model); if (enabled) _favourites.Add(key); else _favourites.Remove(key); }
    }
    public void SetDefault(ModelTask task, string provider, string model)
    {
        if (!Enum.IsDefined(typeof(ModelTask), task)) throw new DomainValidationException("Unsupported task.");
        lock (_sync) { _defaults[task] = Existing(provider, model); }
    }
    public AiModelRegistration? GetDefault(ModelTask task)
    { lock (_sync) return _defaults.TryGetValue(task, out var key) && _entries.TryGetValue(key, out var entry) ? entry : null; }
    private string Existing(string provider, string model)
    {
        var key = Key(provider, model); if (!_entries.ContainsKey(key)) throw new DomainValidationException("Model identity not registered."); return key;
    }
}

public sealed record ModelRouteDecision(bool Allowed, bool IsBackup, AiModelRegistration? Model, string Reason);
public static class AiModelTaskRouter
{
    public static ModelRouteDecision Review(AiModelRegistration primary, AiModelRegistration? backup, ModelTask task,
        DateTimeOffset now, TimeSpan maximumMetadataAge, bool freeOnly, bool commercialOnly, bool backupConsented)
    {
        if (!Enum.IsDefined(typeof(ModelTask), task)) throw new DomainValidationException("Unsupported model task.");
        var required = task switch { ModelTask.Vision => ModelCapabilities.Vision | ModelCapabilities.Text, ModelTask.Reasoning => ModelCapabilities.Reasoning | ModelCapabilities.Text,
            ModelTask.Planning => ModelCapabilities.Planning | ModelCapabilities.Text, ModelTask.Coding => ModelCapabilities.Coding | ModelCapabilities.Text,
            ModelTask.TextTo3D => ModelCapabilities.TextTo3D, ModelTask.ImageTo3D => ModelCapabilities.ImageTo3D, _ => ModelCapabilities.Unknown };
        string? Refusal(AiModelRegistration model)
        {
            model.Validate();
            if (!model.ApprovedForRequests || model.IsStale(now, maximumMetadataAge)) return "Model is unapproved or its reviewed metadata is stale/unknown.";
            if (model.Availability != ModelAvailability.Available || model.ObservedAt is null || model.ObservedAt > now || now - model.ObservedAt > maximumMetadataAge)
                return "Model availability is unavailable, stale or unknown; no inference probe was sent.";
            if ((model.Capabilities & required) != required) return "Required task capability is unverified.";
            if (freeOnly && !model.HasCurrentFreeHostedAccess(now, maximumMetadataAge)) return "Current free hosted API access is unverified; free weights, self-hosting and trial credits do not qualify.";
            if (commercialOnly && model.CommercialUseAllowed != true) return "Commercial-use permission is unknown or not allowed.";
            return null;
        }
        var reason = Refusal(primary);
        if (reason is null) return new(true, false, primary, "Explicit primary satisfies dated capability/availability and requested cost/licence filters; execution still requires scoped consent.");
        if (backup is not null && backupConsented && Refusal(backup) is null)
            return new(true, true, backup, "Primary refused. Explicitly consented backup satisfies the requested filters; no automatic upload or request was made.");
        return new(false, false, null, reason + " No eligible consented backup; nothing uploaded.");
    }
}
