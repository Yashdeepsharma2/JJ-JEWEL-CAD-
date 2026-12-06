using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Commands;

public sealed class JJWorkspaceCommand : Command
{
    public override string EnglishName => "JJWORKSPACE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(AiWorkshopPanel).GUID);
        Panels.OpenPanel(typeof(JewelleryPropertiesPanel).GUID);
        RhinoApp.WriteLine("JJ workspace panels opened. Dock AI Workshop to the left and Jewellery Properties to the right using Rhino docking. The center remains Rhino's actual viewport. Typed AI proposals require separate local geometry approval.");
        return Result.Success;
    }
}
public sealed class JJAiWorkshopCommand : Command
{
    public override string EnglishName => "JJAIWORKSHOP";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(AiWorkshopPanel).GUID);
        return Result.Success;
    }
}
public sealed class JJPropertiesCommand : Command
{
    public override string EnglishName => "JJPROPERTIES";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(JewelleryPropertiesPanel).GUID);
        return Result.Success;
    }
}

public sealed class JJSmartLibraryCommand : Command
{
    public override string EnglishName => "JJSMARTLIBRARY";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(SmartComponentLibraryPanel).GUID);
        return Result.Success;
    }
}
