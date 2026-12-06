namespace JJ.JewelCad.Domain;

/// <summary>Shared bounded angular placement; does not approve or certify geometry.</summary>
public static class ProngLayoutResolver
{
    public static IReadOnlyList<double> Resolve(ProngSettingConfiguration configuration)
    {
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        if (configuration.Validate().Any(i => i.Severity == GeometryValidationSeverity.Error))
            throw new DomainValidationException("Invalid prong configuration.");
        if (configuration.Layout == ProngLayout.SixSidePairs)
            return Array.AsReadOnly(new[] { 0d, Math.PI / 4, Math.PI * 3 / 4, Math.PI, Math.PI * 5 / 4, Math.PI * 7 / 4 });
        var angles = new List<double>(configuration.ProngCount);
        var start = Math.PI / 2d;
        for (var index = 0; index < configuration.ProngCount; index++)
        {
            switch (configuration.Style)
            {
                case ProngStyle.V:
                    // Two V-prongs face across the stone at ±90°, four at the diagonals.
                    start = configuration.ProngCount == 2 ? Math.PI / 2d : Math.PI / 4d + Math.PI / 2d;
                    angles.Add(start + Math.PI * 2d * index / configuration.ProngCount);
                    break;
                case ProngStyle.Claw:
                    angles.Add(start + Math.PI * 2d * index / configuration.ProngCount + Math.PI / configuration.ProngCount);
                    break;
                default:
                    angles.Add(start + Math.PI * 2d * index / configuration.ProngCount);
                    break;
            }
        }
        return angles.AsReadOnly();
    }

}
