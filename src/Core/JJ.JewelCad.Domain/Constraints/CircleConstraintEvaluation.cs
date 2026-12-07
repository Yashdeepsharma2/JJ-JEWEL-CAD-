namespace JJ.JewelCad.Domain.Constraints;
public enum CircleConstraintKind { Concentric,EqualRadius,CenterDistance }
public enum CircleConstraintStatus { Satisfied,Violated,Conflicting }
/// <summary>Circle descriptor in canonical mm; axis need not be normalized. Actual recognition is host responsibility.</summary>
public sealed record MeasuredCircle(Guid ObjectId,double X,double Y,double Z,double Radius,double AxisX,double AxisY,double AxisZ);
public sealed record CircleConstraint(Guid Id,CircleConstraintKind Kind,Length Target,Length LinearTolerance,double AngularToleranceRadians);
public sealed record CircleConstraintResult(Guid ConstraintId,CircleConstraintStatus Status,double LinearResidualMm,double AxisAngleRadians,string Method);

/// <summary>Analytic evaluation, NOT an iterative geometry solver or design-intent discovery.</summary>
public static class CircleConstraintEvaluation
{
    public static IReadOnlyList<CircleConstraintResult> Evaluate(MeasuredCircle first,MeasuredCircle second,IReadOnlyList<CircleConstraint> constraints,CancellationToken token=default)
    {
        static void Circle(MeasuredCircle c)
        {
            if(c is null||c.ObjectId==Guid.Empty||new[]{c.X,c.Y,c.Z,c.Radius,c.AxisX,c.AxisY,c.AxisZ}.Any(v=>double.IsNaN(v)||double.IsInfinity(v)||Math.Abs(v)>1e9)||c.Radius<=0||c.AxisX*c.AxisX+c.AxisY*c.AxisY+c.AxisZ*c.AxisZ<1e-24)
                throw new DomainValidationException("Finite bounded circle center/radius and nonzero axis required.");
        }
        token.ThrowIfCancellationRequested();
        Circle(first);Circle(second);if(first.ObjectId==second.ObjectId)throw new DomainValidationException("Two distinct actual object references required.");
        if(constraints is null||constraints.Count<1||constraints.Count>64||constraints.Any(c=>c is null||c.Id==Guid.Empty||!Enum.IsDefined(typeof(CircleConstraintKind),c.Kind)||!c.Target.IsFinite||c.Target.Millimeters<0||!c.LinearTolerance.IsFinite||c.LinearTolerance.Millimeters<=0||double.IsNaN(c.AngularToleranceRadians)||double.IsInfinity(c.AngularToleranceRadians)||c.AngularToleranceRadians<=0||c.AngularToleranceRadians>Math.PI/2||c.Kind!=CircleConstraintKind.CenterDistance&&c.Target.Millimeters!=0)||constraints.Select(c=>c.Id).Distinct().Count()!=constraints.Count)
            throw new DomainValidationException("Bounded unique constraints, explicit positive tolerances and applicable target required.");
        var dx=first.X-second.X;var dy=first.Y-second.Y;var dz=first.Z-second.Z;var distance=Math.Sqrt(dx*dx+dy*dy+dz*dz);
        var a=Math.Sqrt(first.AxisX*first.AxisX+first.AxisY*first.AxisY+first.AxisZ*first.AxisZ);var b=Math.Sqrt(second.AxisX*second.AxisX+second.AxisY*second.AxisY+second.AxisZ*second.AxisZ);
        var ax=first.AxisX/a;var ay=first.AxisY/a;var az=first.AxisZ/a;var bx=second.AxisX/b;var by=second.AxisY/b;var bz=second.AxisZ/b;
        var cx=ay*bz-az*by;var cy=az*bx-ax*bz;var cz=ax*by-ay*bx;
        var angle=Math.Atan2(Math.Sqrt(cx*cx+cy*cy+cz*cz),Math.Abs(ax*bx+ay*by+az*bz)); // Opposite normals represent the same circle axis.
        var distanceRules=constraints.Where(c=>c.Kind!=CircleConstraintKind.EqualRadius).ToArray();
        var lower=distanceRules.Select(c=>(c.Kind==CircleConstraintKind.Concentric?0:c.Target.Millimeters)-c.LinearTolerance.Millimeters).DefaultIfEmpty(0).Max();
        var upper=distanceRules.Select(c=>(c.Kind==CircleConstraintKind.Concentric?0:c.Target.Millimeters)+c.LinearTolerance.Millimeters).DefaultIfEmpty(double.PositiveInfinity).Min();
        var results=new List<CircleConstraintResult>();
        foreach(var c in constraints)
        {
            token.ThrowIfCancellationRequested();
            var residual=c.Kind==CircleConstraintKind.EqualRadius?Math.Abs(first.Radius-second.Radius):Math.Abs(distance-(c.Kind==CircleConstraintKind.Concentric?0:c.Target.Millimeters));
            var status=residual<=c.LinearTolerance.Millimeters&&(c.Kind!=CircleConstraintKind.Concentric||angle<=c.AngularToleranceRadians)?CircleConstraintStatus.Satisfied:CircleConstraintStatus.Violated;
            if(c.Kind!=CircleConstraintKind.EqualRadius&&lower>upper)status=CircleConstraintStatus.Conflicting;
            results.Add(new(c.Id,status,residual,angle,"Recognized circles: analytic center distance/radius difference; concentric additionally requires unoriented axes parallel. Canonical mm/radians. This is a read-only predicate, not persistent constraint maintenance or full DOF/solvability evidence."));
        }
        return Array.AsReadOnly(results.ToArray());
    }
}
