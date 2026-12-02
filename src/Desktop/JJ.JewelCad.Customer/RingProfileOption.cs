using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Customer;

/// <summary>Display binding for a selectable, non-scriptable ring cross-section profile.</summary>
public sealed class RingProfileOption
{
    public RingProfileOption(JewelleryProfileKind kind, string displayName)
    {
        Kind = kind;
        DisplayName = displayName;
    }

    public JewelleryProfileKind Kind { get; }
    public string DisplayName { get; }
}
