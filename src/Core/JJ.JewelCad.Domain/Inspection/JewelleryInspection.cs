namespace JJ.JewelCad.Domain;
public enum JewelleryInspectionEvidence { GeometryCheck, Measurement, Metadata, UserPreference, NotEvaluated }
public sealed class JewelleryInspectionFinding
{
    public JewelleryInspectionFinding(string code,GeometryValidationSeverity severity,JewelleryInspectionEvidence evidence,IEnumerable<Guid> objects,string message,string method)
    {
        Code=Guard.Required(code,nameof(code),100);Message=Guard.Required(message,nameof(message),1500);Method=Guard.Required(method,nameof(method),300);
        if(!Enum.IsDefined(typeof(GeometryValidationSeverity),severity)||!Enum.IsDefined(typeof(JewelleryInspectionEvidence),evidence))throw new DomainValidationException("Unsupported finding classification.");
        var ids=objects?.Distinct().OrderBy(g=>g).ToArray()??throw new DomainValidationException("Object boundary required.");
        if(ids.Length>64||ids.Any(g=>g==Guid.Empty))throw new DomainValidationException("Invalid finding target.");
        Severity=severity;Evidence=evidence;ObjectIds=Array.AsReadOnly(ids);
    }
    public string Code{get;}public GeometryValidationSeverity Severity{get;}public JewelleryInspectionEvidence Evidence{get;}public IReadOnlyList<Guid> ObjectIds{get;}public string Message{get;}public string Method{get;}
    public string StableKey=>Code+"/"+string.Join("/",ObjectIds);
}
public sealed class JewelleryInspectionSnapshot
{
    public JewelleryInspectionSnapshot(string document,string revision,IEnumerable<Guid> objects,IEnumerable<JewelleryInspectionFinding> findings)
    {
        Document=Guard.Required(document,nameof(document),80);Revision=Guard.Required(revision,nameof(revision),256);
        var ids=objects?.ToArray()??throw new DomainValidationException("Inspection scope required.");
        if(ids.Length is <1 or >64||ids.Any(i=>i==Guid.Empty)||ids.Distinct().Count()!=ids.Length)throw new DomainValidationException("Inspection requires1–64 unique actual targets.");
        var rows=findings?.Take(4097).ToArray()??throw new DomainValidationException("Findings required.");
        if(rows.Length>4096||rows.Any(f=>f is null||f.ObjectIds.Any(id=>!ids.Contains(id))))throw new DomainValidationException("Finding lies outside inspection boundary.");
        ObjectIds=Array.AsReadOnly(ids);Findings=Array.AsReadOnly(rows);CapturedUtc=DateTimeOffset.UtcNow;
    }
    public string Document{get;}public string Revision{get;}public DateTimeOffset CapturedUtc{get;}public IReadOnlyList<Guid> ObjectIds{get;}public IReadOnlyList<JewelleryInspectionFinding> Findings{get;}
    public bool HasGeometryErrors=>Findings.Any(f=>f.Evidence==JewelleryInspectionEvidence.GeometryCheck&&f.Severity==GeometryValidationSeverity.Error);
    public string Summary=>ObjectIds.Count+" objects; "+Findings.Count(f=>f.Severity==GeometryValidationSeverity.Error)+" errors; "+Findings.Count(f=>f.Severity==GeometryValidationSeverity.Warning)+" warnings; "+Findings.Count(f=>f.Evidence==JewelleryInspectionEvidence.NotEvaluated)+" coverage limitations. No manufacturing or setting-security certification.";
}
public sealed record JewelleryProportionPreference(string Numerator,string Denominator,double Minimum,double Maximum)
{
    /// <summary>Only already measured quantities are accepted. Preference violations are NEVER manufacturing errors.</summary>
    public JewelleryInspectionFinding Evaluate(Guid target,IReadOnlyDictionary<string,double> measured)
    {
        if((Numerator is null || string.IsNullOrWhiteSpace(Numerator))||(Denominator is null || string.IsNullOrWhiteSpace(Denominator))||!Guard.IsFiniteValue(Minimum)||!Guard.IsFiniteValue(Maximum)||Minimum<0||Maximum<Minimum)throw new DomainValidationException("Invalid preferred ratio.");
        if(!measured.TryGetValue(Numerator,out var n)||!measured.TryGetValue(Denominator,out var d)||!Guard.IsFiniteValue(n)||!Guard.IsFiniteValue(d)||n<0||d<=0)
            return new("preference.ratio.unavailable",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,new[]{target},"Required measured ratio inputs unavailable; no preferred proportion assessed.","User-configured measured ratio, no substituted dimensions");
        var ratio=n/d;
        if(!Guard.IsFiniteValue(ratio))return new("preference.ratio.unavailable",GeometryValidationSeverity.Information,JewelleryInspectionEvidence.NotEvaluated,new[]{target},"Measured ratio overflowed; no proportion assessment was made.","Finite ratio required");
        var outside=ratio<Minimum||ratio>Maximum;
        return new("preference.ratio",outside?GeometryValidationSeverity.Warning:GeometryValidationSeverity.Information,JewelleryInspectionEvidence.UserPreference,new[]{target},
            Numerator+" / "+Denominator+" = "+ratio.ToString("G6",System.Globalization.CultureInfo.InvariantCulture)+"; preferred range ["+Minimum+", "+Maximum+"]. "+(outside?"Outside your preference, not a manufacturing defect.":"Within your preference; not proof of manufacturing quality."),"User preference applied to measured quantities only");
    }
}

public sealed class JewelleryInspectionComparison
{
    private JewelleryInspectionComparison(string[] resolved,string[] remain,string[] unconfirmed)
    {ResolvedByRepeatedCheck=Array.AsReadOnly(resolved);StillReported=Array.AsReadOnly(remain);NoLongerReportedUnconfirmed=Array.AsReadOnly(unconfirmed);}
    public IReadOnlyList<string> ResolvedByRepeatedCheck{get;}public IReadOnlyList<string> StillReported{get;}public IReadOnlyList<string> NoLongerReportedUnconfirmed{get;}
    public static JewelleryInspectionComparison Compare(JewelleryInspectionSnapshot before,JewelleryInspectionSnapshot after)
    {
        if(before is null||after is null||before.Document!=after.Document||!before.ObjectIds.OrderBy(g=>g).SequenceEqual(after.ObjectIds.OrderBy(g=>g)))throw new DomainValidationException("Reinspection must cover the exact same document/object boundary.");
        var prior=before.Findings.Where(f=>f.Evidence==JewelleryInspectionEvidence.GeometryCheck&&f.Severity!=GeometryValidationSeverity.Information).Select(f=>f.StableKey).Distinct().ToArray();
        var warnings=after.Findings.Where(f=>f.Evidence==JewelleryInspectionEvidence.GeometryCheck&&f.Severity!=GeometryValidationSeverity.Information).Select(f=>f.StableKey).ToArray();
        // A changed probe/method/tolerance or a failed repeated check cannot prove repair.
        var incomplete=after.Findings.Where(f=>f.Evidence==JewelleryInspectionEvidence.NotEvaluated).Select(f=>f.StableKey).ToArray();
        var completed=after.Findings.Where(f=>f.Evidence==JewelleryInspectionEvidence.GeometryCheck&&f.Severity==GeometryValidationSeverity.Information&&
            before.Findings.Any(p=>p.StableKey==f.StableKey&&p.Evidence==JewelleryInspectionEvidence.GeometryCheck&&p.Method==f.Method))
            .Select(f=>f.StableKey).Except(warnings).Except(incomplete).ToArray();
        return new(prior.Intersect(completed).ToArray(),prior.Intersect(warnings).ToArray(),prior.Except(completed).Except(warnings).ToArray());
    }
}
