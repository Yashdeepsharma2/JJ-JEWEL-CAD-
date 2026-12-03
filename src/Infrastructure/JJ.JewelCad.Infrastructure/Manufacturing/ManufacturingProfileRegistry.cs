using JJ.JewelCad.Domain.Manufacturing;

namespace JJ.JewelCad.Infrastructure.Manufacturing;

/// <summary>
/// The profiles this installation knows: the built-in ones plus any the workshop has imported.
///
/// Built-in profiles are read-only and cannot be displaced by an imported profile with the same id - an imported profile that
/// silently replaced a shipped one would change the rules under reports that cited the shipped one. An import that collides
/// with a built-in id is therefore rejected, not merged.
///
/// Imported profiles are held in memory. Persistence is a separate decision: writing a profile to disk on import means a
/// half-finished edit becomes the shop's rules, and that is a decision the user makes explicitly, not one import makes for them.
/// </summary>
public sealed class ManufacturingProfileRegistry
{
    private readonly List<ManufacturingProfile> _imported = new();

    /// <summary>The imported profiles, in the order they were added.</summary>
    public IReadOnlyList<ManufacturingProfile> Imported => _imported;

    /// <summary>Every profile available, built-in first, then imported.</summary>
    public IEnumerable<ManufacturingProfile> All => StandardProfiles.All.Concat(_imported);

    /// <summary>
    /// Adds an imported profile, or explains why it cannot be added.
    ///
    /// The checks here are about coexistence rather than about the profile itself: whether it is well formed was decided at
    /// import, and re-deciding that here would give two places to disagree.
    /// </summary>
    public bool TryAdd(ManufacturingProfile profile, out string? refusal)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));
        refusal = null;

        var builtIn = StandardProfiles.All.FirstOrDefault(existing =>
            string.Equals(existing.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
        if (builtIn is not null)
        {
            refusal =
                $"A built-in profile already uses the id '{builtIn.Id}' ({builtIn.Name}). The imported profile was not added: " +
                "a report cites a profile by id and version, and a user-supplied profile taking over a shipped id would " +
                "quietly change what those citations mean.";
            return false;
        }

        var clash = _imported.FirstOrDefault(existing =>
            string.Equals(existing.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
        if (clash is not null)
        {
            // Same version is a duplicate. A higher version replaces: that is how a workshop revises its own rules, and
            // refusing would leave them stuck with a mistake they cannot correct.
            if (profile.Version <= clash.Version)
            {
                refusal =
                    $"A profile with the id '{clash.Id}' is already loaded at version {clash.Version}. The imported profile " +
                    $"is version {profile.Version}. Increase the version to replace it.";
                return false;
            }

            _imported.Remove(clash);
        }

        _imported.Add(profile);
        return true;
    }

    /// <summary>
    /// Resolves a profile by id, then by name, exactly as the host does.
    ///
    /// Deliberately not fuzzy: a near miss must fail rather than select a profile the caller did not name.
    /// </summary>
    public ManufacturingProfile? Resolve(string? idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName)) return null;

        return All.FirstOrDefault(profile => string.Equals(profile.Id, idOrName, StringComparison.OrdinalIgnoreCase))
               ?? All.FirstOrDefault(profile => string.Equals(profile.Name, idOrName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Imports a profile file and adds it in one step.</summary>
    public bool TryImport(string json, out ManufacturingProfile? profile, out IReadOnlyList<string> problems)
    {
        if (!ManufacturingProfileFile.TryImport(json, out profile, out var parseProblems))
        {
            problems = parseProblems;
            return false;
        }

        if (!TryAdd(profile!, out var refusal))
        {
            problems = new[] { refusal! };
            profile = null;
            return false;
        }

        problems = Array.Empty<string>();
        return true;
    }
}
