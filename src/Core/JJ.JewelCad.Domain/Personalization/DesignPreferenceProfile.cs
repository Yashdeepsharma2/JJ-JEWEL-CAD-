using JJ.JewelCad.Domain.DesignExploration;
namespace JJ.JewelCad.Domain.Personalization;
public enum PreferenceCategory { Global, Ring, Earring, Pendant, Necklace, Bracelet, Bangle, Kada, Gemstone, Setting, Decoration }
public enum PreferenceFacet { Style, GemstoneShape, Symmetry, Complexity }
public enum PreferenceWeight { None, Optional, Normal, Strong, Avoid }
public sealed record DesignPreference(PreferenceCategory Category,PreferenceFacet Facet,string Value,PreferenceWeight Weight);
public sealed class DesignPreferenceProfile
{
    public DesignPreferenceProfile(int schemaVersion,Guid profileId,int version,string name,bool enabled,IReadOnlyList<DesignPreference> preferences)
    {
        if(schemaVersion!=1||profileId==Guid.Empty||version<1||(name is null || string.IsNullOrWhiteSpace(name))||name.Length>100||name.Any(char.IsControl))throw new DomainValidationException("Invalid preference profile schema, identity, version or name.");
        if(preferences is null||preferences.Count>64)throw new DomainValidationException("At most 64 explicit preferences supported.");
        foreach(var p in preferences)Validate(p);
        if(preferences.Select(p=>(p.Category,p.Facet)).Distinct().Count()!=preferences.Count)throw new DomainValidationException("Only one preference per category/facet; explicit override required.");
        SchemaVersion=schemaVersion;ProfileId=profileId;Version=version;Name=name;Enabled=enabled;Preferences=Array.AsReadOnly(preferences.ToArray());
    }
    public int SchemaVersion{get;}public Guid ProfileId{get;}public int Version{get;}public string Name{get;}public bool Enabled{get;}public IReadOnlyList<DesignPreference> Preferences{get;}
    public DesignPreferenceProfile Revise(IReadOnlyList<DesignPreference> preferences,bool enabled,int expectedVersion)
    {
        if(expectedVersion!=Version)throw new DomainValidationException("Stale preference version.");
        return new(1,ProfileId,checked(Version+1),Name,enabled,preferences);
    }
    public static void Validate(DesignPreference p)
    {
        if(p is null||!Enum.IsDefined(typeof(PreferenceCategory),p.Category)||!Enum.IsDefined(typeof(PreferenceFacet),p.Facet)||!Enum.IsDefined(typeof(PreferenceWeight),p.Weight))throw new DomainValidationException("Invalid preference scope, facet or weight.");
        var valid=p.Facet switch{
            PreferenceFacet.Style=>Enum.GetNames(typeof(DesignStyleDescriptor)),
            PreferenceFacet.GemstoneShape=>new[]{"Round","Oval","Princess","Emerald","Cushion","Pear","Marquise","Heart","Radiant","Asscher","Baguette","Trillion"},
            PreferenceFacet.Symmetry=>new[]{"Symmetrical","Asymmetrical"},
            _=>new[]{"Simple","Moderate","Detailed"}};
        if(!valid.Contains(p.Value,StringComparer.Ordinal))throw new DomainValidationException("Unsupported preference value; free-text instructions are not allowed in preference data.");
    }
}
public sealed record PreferenceResolution(IReadOnlyList<DesignPreference> Applied,IReadOnlyList<string> Explanations);
public static class DesignPreferenceResolver
{
    public static PreferenceResolution Resolve(DesignPreferenceProfile profile,PreferenceCategory category,IReadOnlyCollection<PreferenceFacet> explicitOrLockedFacets,bool applyPersonalization)
    {
        if(profile is null||explicitOrLockedFacets is null||!Enum.IsDefined(typeof(PreferenceCategory),category)||explicitOrLockedFacets.Any(f=>!Enum.IsDefined(typeof(PreferenceFacet),f)))throw new DomainValidationException("Valid profile, category and explicit/locked facets required.");
        var applied=new List<DesignPreference>();var notes=new List<string>();
        if(!applyPersonalization||!profile.Enabled)return new(applied.AsReadOnly(),Array.AsReadOnly(new[]{"Personalization disabled; no preferences applied."}));
        foreach(var group in profile.Preferences.Where(p=>p.Category==PreferenceCategory.Global||p.Category==category).GroupBy(p=>p.Facet))
        {
            var selected=group.FirstOrDefault(p=>p.Category==category)??group.First();
            if(explicitOrLockedFacets.Contains(selected.Facet)){notes.Add(selected.Facet+": ignored because explicit instruction or protected parameter takes priority.");continue;}
            if(selected.Weight==PreferenceWeight.None){notes.Add(selected.Facet+": no preference (category override preserved).");continue;}
            applied.Add(selected);notes.Add(selected.Facet+": "+selected.Weight+" "+selected.Value+"; suggestion only, not a CAD constraint.");
        }
        return new(applied.AsReadOnly(),notes.AsReadOnly());
    }
    /// <summary>No implicit monitoring: caller supplies explicit in-application feedback. Never changes a profile.</summary>
    public static DesignPreference? Suggest(IReadOnlyList<DesignPreference> consentedChoices)
    {
        if(consentedChoices is null||consentedChoices.Count>100)throw new DomainValidationException("At most 100 consented design choices supported.");
        foreach(var choice in consentedChoices)DesignPreferenceProfile.Validate(choice);
        if(consentedChoices.Count<3||consentedChoices.Distinct().Count()!=1)return null;
        return consentedChoices[0]; // A review suggestion only; approval/versioned save is still required.
    }
}
