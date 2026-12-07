using System.Globalization;
namespace JJ.JewelCad.Domain;

/// <summary>Bounded culture-independent Workshop input. No auto-filled ranges, unknown dimensions or silent truncation.</summary>
public static class OptimizationAxisInput
{
    public static IReadOnlyList<OptimizationAxis> Parse(string text)
    {
        if((text is null || string.IsNullOrWhiteSpace(text))||text.Length>4096)throw new DomainValidationException("Explicit axis input is required, at most 4096 characters.");
        var lines=text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
        if(lines.Length is <1 or >6)throw new DomainValidationException("One to six explicit axes required.");
        var axes=new List<OptimizationAxis>();
        foreach(var line in lines)
        {
            var pair=line.Split('=');
            if(pair.Length!=2)throw new DomainValidationException("Axis format: field=value,value (decimal point, explicit samples).");
            var samples=pair[1].Split(',');
            if(samples.Length is <1 or >17)throw new DomainValidationException("One to seventeen samples per axis; no silent truncation.");
            var values=samples.Select(sample=>double.TryParse(sample.Trim(),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var value)&&Guard.IsFiniteValue(value)?value:throw new DomainValidationException("Each sample must be an explicit finite decimal number; no empty samples, grouping or inferred values.")).ToArray();
            axes.Add(new OptimizationAxis(pair[0].Trim(),values));
        }
        if(axes.Select(a=>a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=axes.Count)throw new DomainValidationException("Duplicate search axis.");
        return Array.AsReadOnly(axes.ToArray());
    }
}
