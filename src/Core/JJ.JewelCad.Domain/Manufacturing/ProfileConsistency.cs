using System.Globalization;

namespace JJ.JewelCad.Domain.Manufacturing;

/// <summary>
/// Consistency checks for a manufacturing profile, independent of any model and of any file format.
///
/// Import is the right place for these: a profile whose rule range is inverted, or whose unit is not one this build measures
/// in, is a defect in the profile rather than in a design, and finding it at import means the user sees it before a single
/// model is validated against it. The checks live in the domain because they are statements about the rules themselves; the
/// file format they arrive in belongs to the layer that does IO.
/// </summary>
public static class ProfileConsistency
{
    /// <summary>
    /// Checks that a profile's own numbers are internally consistent, independently of any model.
    ///
    /// Import is the right place for this: a profile with a rule whose range is inverted, or whose unit is not one this
    /// build measures in, is a defect in the profile rather than in a design, and finding it at import means the user sees it
    /// before a single model is validated against it.
    /// </summary>
    public static IReadOnlyList<string> CheckConsistency(ManufacturingProfile profile)
    {
        if (profile is null) throw new ArgumentNullException(nameof(profile));

        var problems = new List<string>();

        foreach (var rule in profile.Rules)
        {
            if (rule.Minimum.HasValue && rule.Maximum.HasValue && rule.Minimum.Value >= rule.Maximum.Value)
            {
                problems.Add(
                    $"rules.{rule.Id}: the minimum {Format(rule.Minimum.Value)} is not below the maximum " +
                    $"{Format(rule.Maximum.Value)}, so nothing can satisfy it.");
            }

            // Every unit this build measures in. A profile in inches or carats would be compared against millimetres and
            // grams without conversion, so it is refused rather than silently misapplied.
            if (rule.Unit is not ("" or "mm" or "mm2" or "mm²" or "g" or "fraction" or "count"))
            {
                problems.Add(
                    $"rules.{rule.Id}: the unit '{rule.Unit}' is not one this build measures in. Supported units are mm, " +
                    "mm2, g, fraction and count; a value in another unit would be compared without conversion.");
            }

            if (rule.Category == ValidationCategory.WallThickness && rule.Unit is "g")
            {
                problems.Add($"rules.{rule.Id}: a wall-thickness rule measured in grams cannot be compared to a wall.");
            }
        }

        if (profile.EffectiveTo is { } end && end <= profile.EffectiveFrom)
        {
            problems.Add(
                $"profile.effectiveTo ({end:yyyy-MM-dd}) is not after effectiveFrom ({profile.EffectiveFrom:yyyy-MM-dd}), " +
                "so the profile would never be in force.");
        }

        return problems;
    }

    private static string Format(double value) =>
        value.ToString("0.######", CultureInfo.InvariantCulture);
}