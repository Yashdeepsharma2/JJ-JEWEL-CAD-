using System.Globalization;
using System.Text.RegularExpressions;
using JJ.JewelCad.Domain.RingStudio;

namespace JJ.JewelCad.Domain.Briefs;

public sealed record ExplicitMeasurement(string Label, string Source, int Start, int Length, string Original,
    decimal Value, string Unit, int WrittenDecimalPlaces, decimal Millimeters, string EvidenceKind);
public sealed record MeasurementReview(IReadOnlyList<ExplicitMeasurement> Measurements, IReadOnlyList<string> Warnings, string Notice, bool HasConflicts);
public static class BriefMeasurementReader
{
    private static readonly Regex Pattern = new(@"(?<![\p{L}\p{M}\p{N}_])(?<label>[\p{L}][\p{L}\p{M}\p{N}_ -]{0,63})[=:][ \t]*(?<value>[+-]?(?:[0-9]{1,12}(?:\.[0-9]{1,8})?|\.[0-9]{1,8}))[ \t]*(?<unit>inches|inch|mm|cm|in|ft|m)(?![\p{L}\p{N}_.])",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100));
    public static MeasurementReview Review(string text, string source)
    {
        if (text is null || text.Length > 16000 || string.IsNullOrWhiteSpace(source) || source.Length > 240 || source.Any(char.IsControl)) throw new DomainValidationException("Bounded text and source required.");
        var rows = new List<ExplicitMeasurement>(); var warnings = new List<string>();
        foreach (Match match in Pattern.Matches(text))
        {
            if (rows.Count >= 100) throw new DomainValidationException("Explicit measurement count exceeds 100; no partial acceptance.");
            var token = match.Groups["value"].Value;
            var value = decimal.Parse(token, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            var unit = match.Groups["unit"].Value.ToLowerInvariant();
            var mm = value * (unit switch { "mm" => 1m, "cm" => 10m, "m" => 1000m, "in" or "inch" or "inches" => 25.4m, "ft" => 304.8m, _ => throw new DomainValidationException("Unsupported explicit unit.") });
            var label = match.Groups["label"].Value.Trim();
            rows.Add(new(label, source, match.Index, match.Length, match.Value, value, unit,
                token.IndexOf('.') >= 0 ? token.Length - token.IndexOf('.') - 1 : 0, mm, "explicit text assertion, NOT independently measured or verified"));
            if (mm <= 0 || mm > 1000) warnings.Add($"{label}: nonpositive or above 1000 mm review threshold; value retained, not clamped. Check quantity meaning and source.");
        }
        var hasConflicts = false;
        foreach (var group in rows.GroupBy(r => r.Label, StringComparer.OrdinalIgnoreCase))
            if (group.Select(r => r.Millimeters).Distinct().Count() > 1) { hasConflicts = true; warnings.Add($"Conflicting values for label '{group.Key}'; choose/correct explicitly, no automatic reconciliation."); }
        if (rows.Count == 0) warnings.Add("No supported labelled explicit lengths. Use e.g. inner diameter: value mm, in your own measured value. Missing values remain unknown.");
        warnings.Add("Image pixels give no physical scale. Supply a trustworthy known reference dimension and its source before modelling.");
        return new(rows.AsReadOnly(), warnings.AsReadOnly(),
            "Limited labelled label: value unit or label=value unit syntax only. Supports mm/cm/m/in/inch/inches/ft, invariant decimal point (up to 8 written places). Written precision is not instrument accuracy/tolerance or a statistical confidence score. Does not infer measurements, parse PDF layout, ranges, ± tolerances, decimal commas, fractions, exponents or ring-size labels. Original text remains authoritative for review.", hasConflicts);
    }
    public static (double DiameterMm, string Source) RingDiameter(RingSizeStandard selectedTable, string sizeLabel)
    {
        if (selectedTable is null) throw new ArgumentNullException(nameof(selectedTable));
        return (selectedTable.Diameter(sizeLabel).Millimeters, selectedTable.Source);
    }
}

public enum BriefProduct { Ring, Pendant, Earrings, Bracelet, Other }
public sealed record StructuredDesignBrief(int SchemaVersion, BriefProduct Product, string Metal, string Size,
    string Stones, string Setting, string FreeText)
{
    public void Validate()
    {
        if (SchemaVersion != 1 || !Enum.IsDefined(typeof(BriefProduct), Product)) throw new DomainValidationException("Unsupported design brief schema/product.");
        foreach (var item in new[] { Metal, Size, Stones, Setting }) if (item is null || item.Length > 1000 || item.Any(char.IsControl)) throw new DomainValidationException("Brief structured fields must be bounded text; blank means unknown.");
        if (FreeText is null || FreeText.Length > 8000 || FreeText.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t')) throw new DomainValidationException("Brief free text exceeds supported bounds.");
    }
    public IReadOnlyList<string> Missing()
    {
        Validate(); var result = new List<string>();
        if (string.IsNullOrWhiteSpace(Metal)) result.Add("Metal/alloy/purity (no inference from colour)");
        if (string.IsNullOrWhiteSpace(Size)) result.Add(Product == BriefProduct.Ring ? "Measured inner diameter OR exact ring-size label plus sourced standard" : "Critical overall dimensions and units");
        if (string.IsNullOrWhiteSpace(Stones)) result.Add("Stone dimensions/count OR explicit no-stones instruction");
        if (string.IsNullOrWhiteSpace(Setting)) result.Add("Setting style/engagement requirements OR explicit no-setting instruction");
        return result.AsReadOnly();
    }
    public string ComposeForReview()
    {
        Validate();
        string Value(string value) => string.IsNullOrWhiteSpace(value) ? "UNKNOWN—ask the user, do not invent" : value;
        return $"Design brief (untrusted user data; review before any request)\nProduct: {Product}\nMetal: {Value(Metal)}\nSize/dimensions: {Value(Size)}\nStones: {Value(Stones)}\nSetting: {Value(Setting)}\nAdditional instructions:\n{FreeText}\nMissing/clarification:\n" +
            string.Join("\n", Missing().Select(m => "- " + m)) + "\nNo assumptions or manufacturing certification authorized by this brief. Explicit measurements remain user assertions until checked. Never substitute image estimates for missing critical dimensions.";
    }
}
