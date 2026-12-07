using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

/// <summary>
/// Persistence boundary for the ring design template library. Implementations may use any bounded
/// local store; the library itself is persistence-agnostic and safe against corrupted entries.
/// </summary>
public interface IRingDesignTemplateStore
{
    /// <summary>
    /// Loads every stored template. Valid entries are returned; corrupted entries are reported
    /// through the returned diagnostics instead of failing the load. Implementations must not
    /// throw for a single bad entry.
    /// </summary>
    public IReadOnlyList<RingDesignTemplate> LoadAll(out IReadOnlyList<string> loadDiagnostics);

    /// <summary>Atomically replaces the stored template set with the supplied list.</summary>
    public void SaveAll(IReadOnlyList<RingDesignTemplate> templates);
}
