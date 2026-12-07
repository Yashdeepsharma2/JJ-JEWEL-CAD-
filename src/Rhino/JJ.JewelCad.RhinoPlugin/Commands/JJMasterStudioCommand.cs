using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Commands;

public sealed class JJMasterStudioCommand:Command
{
    public override string EnglishName=>"JJMASTERSTUDIO";
    protected override Result RunCommand(RhinoDoc doc,RunMode mode)
    {
        Panels.OpenPanel(typeof(MasterDesignStudioPanel).GUID);
        Panels.OpenPanel(typeof(AiWorkshopPanel).GUID);
        Panels.OpenPanel(typeof(JewelleryPropertiesPanel).GUID);
        RhinoApp.WriteLine("JJ Studio integration panels opened. Use Rhino docking to arrange them; permanent top ribbon/layout presets are not installed by this command. The center remains genuine Rhino. Source integrations are not runtime-certified.");
        return Result.Success;
    }
}
