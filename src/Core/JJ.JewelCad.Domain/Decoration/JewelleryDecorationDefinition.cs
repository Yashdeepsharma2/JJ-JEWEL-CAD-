namespace JJ.JewelCad.Domain;

public enum JewelleryDecorationOperation { IndependentMilgrain, JoinedMilgrain, RoundGroove, RaisedRoundPath, RaisedPlanarRelief, RecessedPlanarRelief }
/// <summary>Local versioned geometry recipe. Limits are adapter budgets, not manufacturing specifications.</summary>
public sealed class JewelleryDecorationDefinition
{
    public JewelleryDecorationDefinition(JewelleryDecorationOperation operation,double widthMm,double depthMm,int count)
    {
        if(!Enum.IsDefined(typeof(JewelleryDecorationOperation),operation)||!Guard.IsFiniteValue(widthMm)||widthMm<.02||widthMm>20||!Guard.IsFiniteValue(depthMm)||depthMm<.01||depthMm>10||count is <1 or >64)throw new DomainValidationException("Supported operation, explicit width 0.02–20 mm, depth 0.01–10 mm and count 1–64 required (adapter bounds, NOT process limits).");
        if(operation is JewelleryDecorationOperation.RoundGroove or JewelleryDecorationOperation.RaisedRoundPath&&Math.Abs(depthMm-widthMm/2)>1e-9)throw new DomainValidationException("Round pipe tool depth parameter must equal radius; independently controlled groove depth is unsupported. Place the centreline explicitly and review actual host cut.");
        Operation=operation;WidthMm=widthMm;DepthMm=depthMm;Count=count;
    }
    public int SchemaVersion=>1;public JewelleryDecorationOperation Operation{get;}public double WidthMm{get;}public double DepthMm{get;}public int Count{get;}
    public bool Milgrain=>Operation is JewelleryDecorationOperation.IndependentMilgrain or JewelleryDecorationOperation.JoinedMilgrain;
    public bool Recessed=>Operation is JewelleryDecorationOperation.RoundGroove or JewelleryDecorationOperation.RecessedPlanarRelief;
    public static IReadOnlyList<double> MilgrainFractions(int count,bool closed)
    {if(count is <1 or >64)throw new DomainValidationException("Bead count 1–64 required.");return Enumerable.Range(0,count).Select(i=>JewelleryPatternEngine.Fraction(i,count,closed)).ToArray();}
    public static bool SpheresOverlap(double centreDistance,double diameter,double tolerance)
    {if(!Guard.IsFiniteValue(centreDistance)||centreDistance<0||!Guard.IsFiniteValue(diameter)||diameter<=0||!Guard.IsFiniteValue(tolerance)||tolerance<0||tolerance>=diameter)throw new DomainValidationException("Finite distance/diameter/tolerance required.");return centreDistance<diameter-tolerance;}
}
