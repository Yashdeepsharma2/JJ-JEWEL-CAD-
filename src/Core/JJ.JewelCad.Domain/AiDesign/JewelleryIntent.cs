using System.Text.RegularExpressions;
namespace JJ.JewelCad.Domain.AiDesign;

public sealed record JewelleryIntentFact(string Field,string Value,string Evidence);
public sealed record JewelleryIntent(int SchemaVersion,JewelleryIntentFact[] ExplicitFacts,string[] Unknowns,string[] Warnings);
/// <summary>Conservative English triage, not a general language model. Ambiguity is retained, not resolved by defaults.</summary>
public static class JewelleryIntentReader
{
    private static readonly Dictionary<string,string[]> Vocabulary=new(StringComparer.Ordinal)
    {
        ["category"]=new[]{"ring","earring","pendant","necklace","bracelet","bangle","kada"},
        ["style"]=new[]{"solitaire","halo","cluster","three-stone","vintage","minimalist","classic","modern","minimal","floral","geometric","royal","contemporary","art deco","nature-inspired"},
        ["metal"]=new[]{"yellow gold","white gold","rose gold","silver","platinum"},
        ["shankProfile"]=new[]{"flat","comfort fit","tapered","split","cathedral"},
        ["stoneShape"]=new[]{"round","oval","pear","emerald","princess","cushion","marquise","radiant","heart"},
        ["setting"]=new[]{"bezel","channel","pave","pavé","shared prong"},
        ["finish"]=new[]{"polished","matte","satin","brushed","hammered"},
        ["symmetry"]=new[]{"symmetrical","asymmetrical","symmetric","asymmetric"},
        ["layering"]=new[]{"layered","interlaced","stacked"}
    };
    public static JewelleryIntent Read(string text)
    {
        if((text is null || string.IsNullOrWhiteSpace(text))||text.Length>8000)throw new DomainValidationException("Intent text must contain 1–8000 characters.");
        var facts=new List<JewelleryIntentFact>();var unknowns=new List<string>();
        foreach(var entry in Vocabulary)
        {
            var matches=entry.Value.SelectMany(word=>Regex.Matches(text,@"\b"+Regex.Escape(word)+@"\b",RegexOptions.IgnoreCase).Cast<Match>()).ToArray();
            if(matches.Length==1)facts.Add(new(entry.Key,matches[0].Value,matches[0].Value));
            else unknowns.Add(entry.Key+(matches.Length==0?": not explicitly identified.":": multiple mentions; clarify roles and negation."));
        }
        foreach(var field in new[]{"inner diameter","shank width","shank thickness","stone length","stone width","stone height","head height","clearance"})
        {
            var matches=Regex.Matches(text,@"\b"+Regex.Escape(field)+@"\s*[:=]?\s*(\d+(?:\.\d+)?)\s*mm\b",RegexOptions.IgnoreCase).Cast<Match>().ToArray();
            if(matches.Length==1)facts.Add(new(field,matches[0].Groups[1].Value+" mm",matches[0].Value));
            else unknowns.Add(field+": explicit, unambiguous millimetre measurement required.");
        }
        var prongs=Regex.Matches(text,@"\b(4|6|8)[ -]prongs?\b",RegexOptions.IgnoreCase).Cast<Match>().ToArray();
        if(prongs.Length==1)facts.Add(new("prongCount",prongs[0].Groups[1].Value,prongs[0].Value));else unknowns.Add("prongCount: not unambiguously specified.");
        unknowns.Add("Centre/side-stone roles, attachments, placement, material purity, decorative requirements and all explicit constraints need structured provider interpretation and human confirmation.");
        return new(1,facts.ToArray(),unknowns.ToArray(),new[]{"Local lexical triage only; quoted, negated or role-specific phrases may be misidentified. Facts are mentions pending user confirmation, not manufacturing inputs. Original prompt must remain authoritative.","No critical dimensions are inferred; no assumptions are auto-approved."});
    }
}
