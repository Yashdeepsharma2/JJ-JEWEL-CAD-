namespace JJ.JewelCad.Domain;

public enum JewelleryPatternKind { Linear, Circular, CurveLength, CurveParameter, SurfaceUv, MirrorYZ }
public sealed record JewelleryPatternPlacement(int Index,double X,double Y,double Z,double RotationRadians,double Scale);
/// <summary>Versioned bounded distribution; not a setting, live component assembly or production guarantee.</summary>
public sealed class JewelleryPatternDefinition
{
    public JewelleryPatternDefinition(JewelleryPatternKind kind,int count,double pitch,double radius,double startDegrees,double sweepDegrees,
        double rotationStepDegrees,double scaleStep,int columns,IEnumerable<int> excluded)
    {
        if(!Enum.IsDefined(typeof(JewelleryPatternKind),kind)||count is <1 or >128||columns is <1 or >128)throw new DomainValidationException("Supported pattern, count/columns 1–128 required.");
        if(new[]{pitch,radius,startDegrees,sweepDegrees,rotationStepDegrees,scaleStep}.Any(v=>!Guard.IsFiniteValue(v))||pitch<=0||pitch>500||radius<=0||radius>500||Math.Abs(startDegrees)>360||Math.Abs(sweepDegrees)>360||sweepDegrees==0||Math.Abs(rotationStepDegrees)>360||Math.Abs(scaleStep)>1)throw new DomainValidationException("Finite bounded spacing/radius, angles and scale step required.");
        if(Enumerable.Range(0,count).Any(i=>1+i*scaleStep<.05||1+i*scaleStep>10))throw new DomainValidationException("Every instance scale must stay within [0.05,10]; no clamping.");
        var skip=excluded.Take(129).ToArray();if(skip.Length>count||skip.Any(i=>i<0||i>=count)||skip.Distinct().Count()!=skip.Length||skip.Length==count)throw new DomainValidationException("Unique exclusion indexes within count; at least one active placement.");
        if(kind==JewelleryPatternKind.MirrorYZ&&(count!=1||scaleStep!=0||rotationStepDegrees!=0))throw new DomainValidationException("Mirror creates exactly one reflected independent copy without extra scale/rotation.");
        Kind=kind;Count=count;Pitch=pitch;Radius=radius;StartDegrees=startDegrees;SweepDegrees=sweepDegrees;RotationStepDegrees=rotationStepDegrees;ScaleStep=scaleStep;Columns=columns;Excluded=Array.AsReadOnly(skip);
    }
    public int SchemaVersion=>1;public JewelleryPatternKind Kind{get;}public int Count{get;}public double Pitch{get;}public double Radius{get;}public double StartDegrees{get;}public double SweepDegrees{get;}public double RotationStepDegrees{get;}public double ScaleStep{get;}public int Columns{get;}public IReadOnlyList<int> Excluded{get;}
}
public static class JewelleryPatternEngine
{
    /// <summary>Reuses original ornament repetition for baseline linear/full circle placement; no duplicated geometry engine.</summary>
    public static IReadOnlyList<JewelleryPatternPlacement> Calculate(JewelleryPatternDefinition d)
    {
        if(d.Kind is not (JewelleryPatternKind.Linear or JewelleryPatternKind.Circular))throw new DomainValidationException("This pattern needs actual Rhino guide geometry, not a simulated guide.");
        var original=d.Kind==JewelleryPatternKind.Linear?OrnamentRepetition.Linear("pattern",d.Count,d.Pitch):OrnamentRepetition.Circular("pattern",d.Count,d.Radius,d.StartDegrees*Math.PI/180);
        var result=new List<JewelleryPatternPlacement>();
        for(var i=0;i<d.Count;i++)
        {
            if(d.Excluded.Contains(i))continue;var p=original[i];var angle=p.RotationRadians;
            if(d.Kind==JewelleryPatternKind.Circular&&Math.Abs(d.SweepDegrees)!=360)
                angle=(d.StartDegrees+(d.Count==1?0:i*d.SweepDegrees/(d.Count-1)))*Math.PI/180;
            else if(d.Kind==JewelleryPatternKind.Circular&&d.SweepDegrees<0)
                angle=(d.StartDegrees-i*360d/d.Count)*Math.PI/180;
            result.Add(new(i,d.Kind==JewelleryPatternKind.Linear?p.XMillimeters:d.Radius*Math.Cos(angle),d.Kind==JewelleryPatternKind.Linear?0:d.Radius*Math.Sin(angle),0,angle+i*d.RotationStepDegrees*Math.PI/180,1+i*d.ScaleStep));
        }
        return result.AsReadOnly();
    }
    /// <summary>Open interval includes endpoints; closed avoids a duplicate seam instance.</summary>
    public static double Fraction(int index,int count,bool closed)
    {if(count<1||count>128||index<0||index>=count)throw new DomainValidationException("Invalid distribution index/count.");return count==1?0:(double)index/(closed?count:count-1);}
}
