using JJ.JewelCad.AI;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Personalization;
using Xunit;
namespace JJ.JewelCad.Customer.Tests;
public sealed class DesignPreferenceStoreTests
{
    private static DesignPreferenceProfile Profile()=>new(1,Guid.NewGuid(),1,"Test",true,new[]{new DesignPreference(PreferenceCategory.Global,PreferenceFacet.GemstoneShape,"Oval",PreferenceWeight.Normal)});
    [Fact]public async Task SaveReloadDelete()
    {
        var directory=Path.Combine(Path.GetTempPath(),"jj-preference-test-"+Guid.NewGuid().ToString("N"));
        try{var store=new DesignPreferenceStore(directory);var p=Profile();await store.SaveApprovedAsync(p,0,true);var loaded=await store.LoadAsync(p.ProfileId);Assert.NotNull(loaded);Assert.Equal(p.Preferences,loaded!.Preferences);Assert.Equal(p.ProfileId,loaded.ProfileId);await store.DeleteApprovedAsync(p.ProfileId,1,true);Assert.Null(await store.LoadAsync(p.ProfileId));}
        finally{if(Directory.Exists(directory))Directory.Delete(directory,true);}
    }
    [Fact]public async Task NoApprovalNoWrite(){var s=new DesignPreferenceStore(Path.GetTempPath());await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>s.SaveApprovedAsync(Profile(),0,false));}
    [Fact]public async Task StaleSaveDoesNotOverwrite()
    {
        var directory=Path.Combine(Path.GetTempPath(),"jj-preference-test-"+Guid.NewGuid().ToString("N"));
        try{var s=new DesignPreferenceStore(directory);var p=Profile();await s.SaveApprovedAsync(p,0,true);await Assert.ThrowsAsync<DomainValidationException>(()=>s.SaveApprovedAsync(p,0,true));Assert.Equal(1,(await s.LoadAsync(p.ProfileId))!.Version);}
        finally{if(Directory.Exists(directory))Directory.Delete(directory,true);}
    }
    [Fact]public void NoConsentNoProviderContext()=>Assert.Throws<UnauthorizedAccessException>(()=>DesignPreferenceStore.ProviderContext(Profile(),PreferenceCategory.Ring,Array.Empty<PreferenceFacet>(),true,false));
    [Fact]public void DisabledRequestNoContext()=>Assert.Empty(DesignPreferenceStore.ProviderContext(Profile(),PreferenceCategory.Ring,Array.Empty<PreferenceFacet>(),false,true));
    [Fact]public void ExplicitInstructionExcludedFromContext()=>Assert.Empty(DesignPreferenceStore.ProviderContext(Profile(),PreferenceCategory.Ring,new[]{PreferenceFacet.GemstoneShape},true,true));
}
