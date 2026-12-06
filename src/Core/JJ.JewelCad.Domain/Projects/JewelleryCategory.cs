namespace JJ.JewelCad.Domain.Projects;

/// <summary>
/// What kind of jewellery a project makes.
///
/// <para><b>Why this is a closed enum rather than a free-text category.</b> The brief asks for jewellery-specific filters, and a filter over free text
/// is a search box with extra steps. A closed set means the browser can offer eight real filters, and it means a project cannot be filed under a
/// category the rest of the application has never heard of.</para>
///
/// <para><see cref="Custom"/> exists because a jeweller makes things this list does not name, and forcing those into <see cref="Pendants"/> would
/// make the filter lie. A custom project carries its own <c>CustomCategoryName</c>.</para>
/// </summary>
public enum JewelleryCategory
{
    Rings = 0,
    Earrings = 1,
    Pendants = 2,
    Necklaces = 3,
    Bracelets = 4,
    Bangles = 5,
    Kada = 6,

    /// <summary>Something this list does not name. Carries a user-supplied category name.</summary>
    Custom = 7
}

/// <summary>The jewellery categories, with the names the browser shows.</summary>
public static class JewelleryCategories
{
    public static readonly IReadOnlyList<JewelleryCategory> All = Array.AsReadOnly(new[]
    {
        JewelleryCategory.Rings, JewelleryCategory.Earrings, JewelleryCategory.Pendants,
        JewelleryCategory.Necklaces, JewelleryCategory.Bracelets, JewelleryCategory.Bangles,
        JewelleryCategory.Kada, JewelleryCategory.Custom
    });

    public static string DisplayName(JewelleryCategory category) => category switch
    {
        JewelleryCategory.Rings => "Rings",
        JewelleryCategory.Earrings => "Earrings",
        JewelleryCategory.Pendants => "Pendants",
        JewelleryCategory.Necklaces => "Necklaces",
        JewelleryCategory.Bracelets => "Bracelets",
        JewelleryCategory.Bangles => "Bangles",
        JewelleryCategory.Kada => "Kada",
        _ => "Custom"
    };

    /// <summary>The singular form, for a sentence about one project.</summary>
    public static string Singular(JewelleryCategory category) => category switch
    {
        JewelleryCategory.Rings => "ring",
        JewelleryCategory.Earrings => "pair of earrings",
        JewelleryCategory.Pendants => "pendant",
        JewelleryCategory.Necklaces => "necklace",
        JewelleryCategory.Bracelets => "bracelet",
        JewelleryCategory.Bangles => "bangle",
        JewelleryCategory.Kada => "kada",
        _ => "piece"
    };

    /// <summary>Maps the ornament families the modelling engine already knows onto a project category.</summary>
    public static JewelleryCategory FromOrnamentFamily(string? familyName) => familyName?.Trim().ToLowerInvariant() switch
    {
        "earrings" or "earring" => JewelleryCategory.Earrings,
        "pendant" or "pendants" => JewelleryCategory.Pendants,
        "necklace" or "necklaces" => JewelleryCategory.Necklaces,
        _ => JewelleryCategory.Custom
    };
}
