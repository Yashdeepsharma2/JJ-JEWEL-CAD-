using Eto.Forms;
using JJ.JewelCad.AI;
using JJ.JewelCad.Domain.Personalization;
using JJ.JewelCad.Domain.DesignExploration;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Explicit local profile controls. Never collect CAD activity or share without per-request consent.</summary>
internal sealed class DesignPreferenceControls
{
    private readonly DesignPreferenceStore _store=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JJ-JEWEL-CAD","DesignPreferences"));
    private readonly TextBox _id=new(){Text=Guid.NewGuid().ToString("D")},_name=new(){Text="My CAD preferences"};
    private readonly DropDown _style=new(),_weight=new(),_category=new();
    private readonly CheckBox _enabled=new(){Text="Enable saved profile",Checked=true},_apply=new(){Text="Apply preferences to next typed proposal",Checked=false},_share=new(){Text="Consent: send only resolved preference values and profile ID/version to the selected provider",Checked=false},_protected=new(){Text="Current request explicitly specifies/protects style — ignore saved style",Checked=true};
    private readonly Label _status=new(){Text="No active profile. Local plaintext preference files only; no chat/history stored."};
    private DesignPreferenceProfile? _active;private bool _busy;
    internal DesignPreferenceControls(DynamicLayout layout)
    {
        foreach(var v in Enum.GetNames<DesignStyleDescriptor>())_style.Items.Add(v);_style.SelectedIndex=0;
        foreach(var v in Enum.GetNames<PreferenceWeight>())_weight.Items.Add(v);_weight.SelectedIndex=(int)PreferenceWeight.Normal;
        foreach(var v in Enum.GetNames<PreferenceCategory>())_category.Items.Add(v);_category.SelectedIndex=(int)PreferenceCategory.Ring;
        layout.AddRow(new Label{Text="Explicit design preferences — optional, not geometric constraints"});
        layout.AddRow(new Label{Text="Profile GUID (retain to reload/switch)"},_id);layout.AddRow(_name);layout.AddRow(_enabled);
        layout.AddRow(new Label{Text="Global style / weight"},_style,_weight);layout.AddRow(new Label{Text="Request category"},_category);
        var save=new Button{Text="Approve save/update profile"};var load=new Button{Text="Load profile by GUID"};var delete=new Button{Text="Approve delete active profile"};
        save.Click+=async(_,_)=>await Change("save");load.Click+=async(_,_)=>await Change("load");delete.Click+=async(_,_)=>await Change("delete");
        _id.TextChanged+=(_,_)=>{_active=null;_share.Checked=false;};_style.SelectedIndexChanged+=(_,_)=>_share.Checked=false;_weight.SelectedIndexChanged+=(_,_)=>_share.Checked=false;
        _category.SelectedIndexChanged+=(_,_)=>_share.Checked=false;_apply.CheckedChanged+=(_,_)=>_share.Checked=false;_protected.CheckedChanged+=(_,_)=>_share.Checked=false;
        layout.AddRow(load,save);layout.AddRow(delete);layout.AddRow(_apply);layout.AddRow(_protected);layout.AddRow(_share);layout.AddRow(_status);
    }
    private async Task Change(string operation)
    {
        if(_busy)return;_busy=true;_share.Checked=false;
        try
        {
            if(!Guid.TryParse(_id.Text,out var id)||id==Guid.Empty)throw new ArgumentException("Valid profile GUID required.");
            if(operation=="load")
            {
                var loaded=await _store.LoadAsync(id)??throw new ArgumentException("Profile not found.");
                if(!Guid.TryParse(_id.Text,out var currentId)||currentId!=id)throw new ArgumentException("Profile selection changed during load.");
                _active=loaded;
                _name.Text=_active.Name;_enabled.Checked=_active.Enabled;
                var style=_active.Preferences.FirstOrDefault(p=>p.Category==PreferenceCategory.Global&&p.Facet==PreferenceFacet.Style);
                _style.SelectedIndex=style is null?0:(int)Enum.Parse<DesignStyleDescriptor>(style.Value);_weight.SelectedIndex=(int)(style?.Weight??PreferenceWeight.None);
                _status.Text="Loaded local profile "+id+" version "+_active.Version+". No provider connection or geometry change.";
            }
            else if(operation=="delete")
            {
                var active=_active??throw new ArgumentException("Load active profile before deleting.");
                if(active.ProfileId!=id)throw new ArgumentException("Profile selection changed; load before deleting.");
                await _store.DeleteApprovedAsync(id,active.Version,true);_active=null;_apply.Checked=false;_status.Text="Profile deleted; no CAD geometry or other profiles changed.";
            }
            else
            {
                var values=(_active?.Preferences??Array.Empty<DesignPreference>()).Where(p=>p.Category!=PreferenceCategory.Global||p.Facet!=PreferenceFacet.Style).ToList();
                values.Add(new(PreferenceCategory.Global,PreferenceFacet.Style,((DesignStyleDescriptor)_style.SelectedIndex).ToString(),(PreferenceWeight)_weight.SelectedIndex));
                var version=_active?.Version??0;
                var next=new DesignPreferenceProfile(1,id,checked(version+1),_name.Text??string.Empty,_enabled.Checked==true,values);
                if(_active is not null&&_active.ProfileId!=id)throw new ArgumentException("Profile identity changed; load before update.");
                await _store.SaveApprovedAsync(next,version,true);
                if(!Guid.TryParse(_id.Text,out var savedId)||savedId!=id){_active=null;throw new ArgumentException("Saved profile but selection changed; load current GUID before use.");}
                _active=next;
                _status.Text="Saved approved profile "+id+" version "+next.Version+". Latest version only; no automatic learning.";
            }
        }
        catch(Exception ex)when(ex is ArgumentException or InvalidOperationException or IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {_status.Text="Preference operation refused/failed: "+ex.GetType().Name+". Reload before retry; geometry unchanged.";}
        finally{_busy=false;}
    }
    internal string RequestContext()
    {
        if(_apply.Checked!=true)return string.Empty;
        if(_busy||_active is null)throw new ArgumentException("Save/load a profile before personalization.");
        // Currently this editor applies STYLE ONLY. Never leak loaded unreviewed dimensions/shape preferences.
        var subset=new DesignPreferenceProfile(1,_active.ProfileId,_active.Version,_active.Name,_active.Enabled,
            _active.Preferences.Where(p=>p.Facet==PreferenceFacet.Style).ToArray());
        var protectedFacets=_protected.Checked==true?new[]{PreferenceFacet.Style}:Array.Empty<PreferenceFacet>();
        var context=DesignPreferenceStore.ProviderContext(subset,(PreferenceCategory)_category.SelectedIndex,protectedFacets,true,_share.Checked==true);
        _share.Checked=false; // One request only, never blanket future-sharing consent.
        _status.Text=context.Length==0?"No style context applied (disabled/protected/no preference).":"Approved style context attached; explicit prompt/geometry locks still take priority. Profile "+_active.ProfileId+" v"+_active.Version;
        return context;
    }
}
