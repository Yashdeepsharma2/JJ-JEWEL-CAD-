using System.Globalization;
using System.Text.RegularExpressions;
namespace JJ.JewelCad.Domain;

public enum MotifEditField { Radius, BandWidth, Thickness, WaveAmplitude }
public enum MotifEditMode { Set, Increase, Decrease }
public sealed record RadialMotifChange(MotifEditField Field,MotifEditMode Mode,double Millimeters);

/// <summary>Explicit one-field edit grammar, not unrestricted NLP. Ambiguous magnitudes/units are refused.</summary>
public static class RadialMotifEdit
{
    private const string Field="(radius|band width|thickness|wave amplitude)";
    private const string Number="([0-9]+(?:\\.[0-9]+)?)";
    private static Match Match(string text,string pattern)=>Regex.Match(text,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    public static RadialMotifChange Parse(string text)
    {
        if((text is null || string.IsNullOrWhiteSpace(text))||text.Length>500)throw new DomainValidationException("Supply one explicit motif edit, up to500 characters.");
        text=text.Trim();
        var match=Match(text,"^set "+Field+" to "+Number+" mm[.!]?$" );
        if(match.Success)return Change(match.Groups[1].Value,MotifEditMode.Set,match.Groups[2].Value);
        match=Match(text,"^(increase|decrease) "+Field+" by "+Number+" mm[.!]?$" );
        if(match.Success)return Change(match.Groups[2].Value,match.Groups[1].Value.Equals("increase",StringComparison.OrdinalIgnoreCase)?MotifEditMode.Increase:MotifEditMode.Decrease,match.Groups[3].Value);
        match=Match(text,"^make (?:the )?(?:motif )?thinner by "+Number+" mm[.!]?$" );
        if(match.Success)return Change("thickness",MotifEditMode.Decrease,match.Groups[1].Value);
        match=Match(text,"^"+Field+" "+Number+" mm (kam|zyada) karo[.!]?$" );
        if(match.Success)return Change(match.Groups[1].Value,match.Groups[3].Value.Equals("kam",StringComparison.OrdinalIgnoreCase)?MotifEditMode.Decrease:MotifEditMode.Increase,match.Groups[2].Value);
        throw new DomainValidationException("Clarification required. Use one explicit field and mm amount: 'decrease thickness by 0.2 mm', 'set radius to 12 mm', or 'thickness 0.2 mm kam karo'. 'Slightly' is not a dimension; unsupported or multiple changes are refused.");
    }
    private static RadialMotifChange Change(string field,MotifEditMode mode,string value)
    {
        if(!double.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)||double.IsNaN(n)||double.IsInfinity(n)||n<0||n>40||(mode!=MotifEditMode.Set&&n==0))
            throw new DomainValidationException("Explicit edit amount must be finite in [0,40] mm (nonzero for relative edits).");
        return new(field.ToLowerInvariant() switch{"radius"=>MotifEditField.Radius,"band width"=>MotifEditField.BandWidth,"thickness"=>MotifEditField.Thickness,"wave amplitude"=>MotifEditField.WaveAmplitude,_=>throw new DomainValidationException("Unsupported motif field.")},mode,n);
    }
    public static RadialMotifParameters Apply(RadialMotifParameters baseline,RadialMotifChange change)
    {
        if(baseline is null||change is null)throw new DomainValidationException("Baseline and typed change required.");
        baseline.Validate();
        if(!Enum.IsDefined(typeof(MotifEditField),change.Field)||!Enum.IsDefined(typeof(MotifEditMode),change.Mode)||
            double.IsNaN(change.Millimeters)||double.IsInfinity(change.Millimeters)||change.Millimeters<0||change.Millimeters>40||
            (change.Mode!=MotifEditMode.Set&&change.Millimeters==0))throw new DomainValidationException("Invalid bounded motif change.");
        var current=change.Field switch{MotifEditField.Radius=>baseline.RadiusMm,MotifEditField.BandWidth=>baseline.BandWidthMm,MotifEditField.Thickness=>baseline.ThicknessMm,_=>baseline.WaveAmplitudeMm};
        var value=change.Mode switch{MotifEditMode.Set=>change.Millimeters,MotifEditMode.Increase=>current+change.Millimeters,_=>current-change.Millimeters};
        var proposed=change.Field switch{MotifEditField.Radius=>baseline with{RadiusMm=value},MotifEditField.BandWidth=>baseline with{BandWidthMm=value},MotifEditField.Thickness=>baseline with{ThicknessMm=value},_=>baseline with{WaveAmplitudeMm=value}};
        proposed.Validate();
        if(proposed==baseline)throw new DomainValidationException("No effective parameter change; nothing to commit.");
        return proposed;
    }
}
