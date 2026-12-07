using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Personalization;
namespace JJ.JewelCad.AI;

/// <summary>Opt-in caller-selected local directory; bounded enumerated CAD preferences only, never chat/secrets.</summary>
public sealed class DesignPreferenceStore
{
    private readonly string _directory;
    private static readonly JsonSerializerOptions Json=new(){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=8};
    public DesignPreferenceStore(string directory){_directory=Path.GetFullPath(directory??throw new ArgumentNullException(nameof(directory)));}
    private string FileFor(Guid id){if(id==Guid.Empty)throw new DomainValidationException("Profile identity required.");return Path.Combine(_directory,id.ToString("N")+".json");}
    public async Task<DesignPreferenceProfile?> LoadAsync(Guid id,CancellationToken token=default)
    {
        var path=FileFor(id);if(!File.Exists(path))return null;
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,true);
        if(stream.Length>32000)throw new InvalidDataException("Oversized preference profile.");
        var p=await JsonSerializer.DeserializeAsync<DesignPreferenceProfile>(stream,Json,token)??throw new InvalidDataException("Empty profile.");
        if(p.ProfileId!=id)throw new InvalidDataException("Preference identity mismatch.");return p;
    }
    public async Task SaveApprovedAsync(DesignPreferenceProfile profile,int expectedStoredVersion,bool userApproved,CancellationToken token=default)
    {
        if(!userApproved)throw new UnauthorizedAccessException("Explicit approval required to persist preferences.");
        if(profile is null)throw new ArgumentNullException(nameof(profile));
        Directory.CreateDirectory(_directory);var path=FileFor(profile.ProfileId);
        // File lock coordinates instances/processes; no silent last-writer-wins preference updates.
        await using var lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var current=await LoadAsync(profile.ProfileId,token);
        if((current?.Version??0)!=expectedStoredVersion||profile.Version!=checked(expectedStoredVersion+1))throw new DomainValidationException("Concurrent/stale profile update; reload before saving.");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(profile,Json);if(bytes.Length>32000)throw new InvalidDataException("Oversized preference profile.");
        var temporary=path+".tmp-"+Guid.NewGuid().ToString("N");
        try{await File.WriteAllBytesAsync(temporary,bytes,token);token.ThrowIfCancellationRequested();File.Move(temporary,path,true);}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    public async Task DeleteApprovedAsync(Guid id,int expectedStoredVersion,bool userApproved,CancellationToken token=default)
    {
        if(!userApproved)throw new UnauthorizedAccessException("Explicit deletion approval required.");
        Directory.CreateDirectory(_directory);var path=FileFor(id);
        await using var lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var current=await LoadAsync(id,token);
        if(current is null||current.Version!=expectedStoredVersion)throw new DomainValidationException("Missing/stale profile; reload before deleting.");
        token.ThrowIfCancellationRequested();File.Delete(path);
    }
    public static string ProviderContext(DesignPreferenceProfile profile,PreferenceCategory category,IReadOnlyCollection<PreferenceFacet> explicitOrLockedFacets,bool applyPersonalization,bool userConsented)
    {
        if(!userConsented)throw new UnauthorizedAccessException("Consent required before sharing preferences with a provider.");
        var resolution=DesignPreferenceResolver.Resolve(profile,category,explicitOrLockedFacets,applyPersonalization);
        if(resolution.Applied.Count==0)return string.Empty;
        return "Optional CAD preferences, never override explicit instructions, protected parameters or missing dimensions: "+JsonSerializer.Serialize(new{profile.ProfileId,profile.Version,Preferences=resolution.Applied},Json);
    }
}
