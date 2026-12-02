namespace JJ.JewelCad.Domain;

/// <summary>Normalized 2D cross-section vertex: radial fraction [0,1], axial fraction [-0.5,0.5].</summary>
public readonly struct ProfileVertex : IEquatable<ProfileVertex>
{
    public ProfileVertex(double radialFraction, double axialFraction)
    {
        if (double.IsNaN(radialFraction) || double.IsInfinity(radialFraction) || radialFraction is < 0d or > 1d)
            throw new DomainValidationException("Profile radial fraction must be between zero and one.", nameof(radialFraction));
        if (double.IsNaN(axialFraction) || double.IsInfinity(axialFraction) || axialFraction is < -0.5d or > 0.5d)
            throw new DomainValidationException("Profile axial fraction must be between minus one half and one half.", nameof(axialFraction));
        RadialFraction = radialFraction;
        AxialFraction = axialFraction;
    }

    public double RadialFraction { get; }
    public double AxialFraction { get; }
    public bool Equals(ProfileVertex other) => RadialFraction.Equals(other.RadialFraction) && AxialFraction.Equals(other.AxialFraction);
    public override bool Equals(object? obj) => obj is ProfileVertex other && Equals(other);
    public override int GetHashCode() => RadialFraction.GetHashCode() ^ (AxialFraction.GetHashCode() * 397);
}
