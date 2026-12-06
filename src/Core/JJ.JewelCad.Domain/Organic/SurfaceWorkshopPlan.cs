using System.Globalization;
namespace JJ.JewelCad.Domain;

public enum SurfaceWorkshopOperation { Polyline, ControlPointCurve, InterpolatedCurve, JoinCurves, SplitCurve, TrimCurve, Loft, SweepOneRail, SweepTwoRails, EdgeSurface, Extrude, Revolve, LeafOutline, SubdBox, RefineSubd, SubdToNurbs }
/// <summary>Bounded original modelling specification; dimensions are explicit user input, not manufacturing defaults.</summary>
public sealed class SurfaceWorkshopPlan
{
    public SurfaceWorkshopPlan(SurfaceWorkshopOperation operation,IEnumerable<SurfacePoint3> points,IEnumerable<Guid> orderedTargets,int degree,double amount,double start,double end)
    {
        if(!Enum.IsDefined(typeof(SurfaceWorkshopOperation),operation))throw new DomainValidationException("Unsupported surface operation.");
        var p=points.Take(129).ToArray();var ids=orderedTargets.Take(17).ToArray();
        if(p.Length>128||ids.Length>16||ids.Any(id=>id==Guid.Empty)||ids.Distinct().Count()!=ids.Length)throw new DomainValidationException("At most 128 points and 16 distinct ordered actual targets.");
        if(degree is <1 or >5||!Guard.IsFiniteValue(amount)||Math.Abs(amount)>1000||!Guard.IsFiniteValue(start)||!Guard.IsFiniteValue(end)||start<0||end>1||start>=end)throw new DomainValidationException("Degree 1–5, finite bounded amount and normalized interval 0≤start<end≤1 required.");
        var creating=operation is SurfaceWorkshopOperation.Polyline or SurfaceWorkshopOperation.ControlPointCurve or SurfaceWorkshopOperation.InterpolatedCurve or SurfaceWorkshopOperation.LeafOutline or SurfaceWorkshopOperation.SubdBox;
        if(creating&&ids.Length!=0)throw new DomainValidationException("Creation does not consume targets; clear target IDs.");
        var required=operation switch{SurfaceWorkshopOperation.JoinCurves or SurfaceWorkshopOperation.Loft or SurfaceWorkshopOperation.EdgeSurface=>2,SurfaceWorkshopOperation.SweepOneRail=>2,SurfaceWorkshopOperation.SweepTwoRails=>3,_=>1};
        if(!creating&&(ids.Length<required||(operation is not (SurfaceWorkshopOperation.JoinCurves or SurfaceWorkshopOperation.Loft or SurfaceWorkshopOperation.EdgeSurface)&&ids.Length!=required)))throw new DomainValidationException("Wrong ordered target count.");
        if(operation==SurfaceWorkshopOperation.EdgeSurface&&ids.Length>4)throw new DomainValidationException("Edge surface requires 2–4 ordered boundary curves.");
        if(operation==SurfaceWorkshopOperation.Polyline&&p.Length<2||operation is SurfaceWorkshopOperation.ControlPointCurve or SurfaceWorkshopOperation.InterpolatedCurve&&p.Length<degree+1)throw new DomainValidationException("Insufficient explicit curve points for degree.");
        if(operation is SurfaceWorkshopOperation.LeafOutline or SurfaceWorkshopOperation.SubdBox or SurfaceWorkshopOperation.Extrude&&amount<=0)throw new DomainValidationException("Positive explicit size/extrusion required.");
        if(operation==SurfaceWorkshopOperation.SplitCurve&&start<=0)throw new DomainValidationException("Split fraction must be strictly inside the curve domain.");
        Operation=operation;Points=Array.AsReadOnly(p);OrderedTargets=Array.AsReadOnly(ids);Degree=degree;Amount=amount;Start=start;End=end;
    }
    public SurfaceWorkshopOperation Operation{get;}public IReadOnlyList<SurfacePoint3> Points{get;}public IReadOnlyList<Guid> OrderedTargets{get;}public int Degree{get;}public double Amount{get;}public double Start{get;}public double End{get;}
    public static IReadOnlyList<SurfacePoint3> ParsePoints(string text)
    {
        if(text is null||text.Length>16000)throw new DomainValidationException("Bounded point text required.");
        var rows=text.Split(new[]{'\n',';'},StringSplitOptions.RemoveEmptyEntries);if(rows.Length>128)throw new DomainValidationException("Point budget exceeded.");
        return rows.Select(row=>{var xyz=row.Trim().Split(new[]{',',' ','\t','\r'},StringSplitOptions.RemoveEmptyEntries);if(xyz.Length!=3)throw new DomainValidationException("Each point must have exactly X,Y,Z in mm.");return new SurfacePoint3(double.Parse(xyz[0],CultureInfo.InvariantCulture),double.Parse(xyz[1],CultureInfo.InvariantCulture),double.Parse(xyz[2],CultureInfo.InvariantCulture));}).ToArray();
    }
}
