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
        Panels.OpenPanel(typeof(ViewportLayersPanel).GUID);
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

public sealed class JJRenderingWorkspaceCommand : Command
{
    public override string EnglishName => "JJRENDERING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(JewelleryRenderingPanel).GUID);
        RhinoApp.WriteLine("Dock JJ Rendering & Visualization on the right. Same active Rhino document and selection retained. Viewport capture is not a final render-engine job.");
        return Result.Success;
    }
}

public sealed class JJAnimationStudioCommand : Command
{
    public override string EnglishName => "JJANIMATION";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(JewelleryAnimationPanel).GUID);
        RhinoApp.WriteLine("Dock Animation Studio right/bottom with Rhino docking. Preview/image sequence is camera-only viewport output, not final-render animation or video.");
        return Result.Success;
    }
}

public sealed class JJManufacturingPreparationCommand : Command
{
    public override string EnglishName => "JJMANUFACTURING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(JewelleryManufacturingPanel).GUID);
        RhinoApp.WriteLine("Dock manufacturing controls on the right. Validation/export never certifies printability or casting.");
        return Result.Success;
    }
}

public sealed class JJCadFileWorkspaceCommand : Command
{
    public override string EnglishName => "JJCADFILES";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    { Panels.OpenPanel(typeof(CadFileWorkspacePanel).GUID); return Result.Success; }
}

public sealed class JJSurfaceWorkshopCommand : Command
{
    public override string EnglishName => "JJSURFACEWORKSHOP";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    { Panels.OpenPanel(typeof(SurfaceWorkshopPanel).GUID); return Result.Success; }
}

public sealed class JJPatternDesignerCommand : Command
{
    public override string EnglishName => "JJPATTERNDESIGNER";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    { Panels.OpenPanel(typeof(PatternDesignerPanel).GUID); return Result.Success; }
}

public sealed class JJDecorationDesignerCommand : Command
{
    public override string EnglishName => "JJDECORATION";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    { Panels.OpenPanel(typeof(DecorationDesignerPanel).GUID); return Result.Success; }
}

public sealed class JJIntelligentSettingCommand : Command
{
    public override string EnglishName => "JJINTELLIGENTSETTING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    { Panels.OpenPanel(typeof(IntelligentSettingPanel).GUID); return Result.Success; }
}

/// <summary>Opens real Rhino document/view controls without mutating geometry.</summary>
public sealed class JJViewportLayersCommand : Command
{
    public override string EnglishName => "JJVIEWPORTLAYERS";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(ViewportLayersPanel).GUID);
        return Result.Success;
    }
}
