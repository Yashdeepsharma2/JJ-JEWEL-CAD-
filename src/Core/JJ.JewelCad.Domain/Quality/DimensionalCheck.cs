namespace JJ.JewelCad.Domain.Quality;

/// <summary>Comparison of supplied length measurements, NOT a Rhino measurement adapter or a physical sensor.</summary>
public sealed class DimensionalCheck
{
    public DimensionalCheck(string name, double nominal, double lowerTolerance, double upperTolerance,
        LengthUnit specificationUnit, double observed, LengthUnit observedUnit, InspectionScope scope, string source)
    {
        if (!Guard.IsFiniteValue(nominal) || !Guard.IsFiniteValue(observed) || nominal < 0 || observed < 0 ||
            !Guard.IsFiniteValue(lowerTolerance) || !Guard.IsFiniteValue(upperTolerance) ||
            lowerTolerance < 0 || upperTolerance < 0 || lowerTolerance > nominal ||
            !Enum.IsDefined(typeof(InspectionScope), scope))
            throw new DomainValidationException("Invalid dimensional values or tolerances.");
        Name = Guard.Required(name, nameof(name), 200);
        Source = Guard.Required(source, nameof(source), 1000); Scope = scope;
        NominalMm = LengthUnitConverter.Convert(nominal, specificationUnit, LengthUnit.Millimeters);
        ObservedMm = LengthUnitConverter.Convert(observed, observedUnit, LengthUnit.Millimeters);
        LowerBoundMm = LengthUnitConverter.Convert(nominal - lowerTolerance, specificationUnit, LengthUnit.Millimeters);
        UpperBoundMm = LengthUnitConverter.Convert(nominal + upperTolerance, specificationUnit, LengthUnit.Millimeters);
        if (!Guard.IsFiniteValue(UpperBoundMm) || !Guard.IsFiniteValue(ObservedMm))
            throw new DomainValidationException("Dimensional conversion overflow.");
    }
    public string Name { get; }
    public string Source { get; }
    public InspectionScope Scope { get; }
    public double NominalMm { get; }
    public double ObservedMm { get; }
    public double LowerBoundMm { get; }
    public double UpperBoundMm { get; }
    public bool WithinTolerance => ObservedMm >= LowerBoundMm && ObservedMm <= UpperBoundMm;
}
