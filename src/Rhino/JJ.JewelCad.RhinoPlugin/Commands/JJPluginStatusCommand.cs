using JJ.JewelCad.RhinoPlugin;
using Rhino;
using Rhino.Commands;

namespace JJ.JewelCad.RhinoPlugin.Commands;

public sealed class JJPluginStatusCommand : Command
{
    public override string EnglishName => "JJCADDESKSTATUS";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var plugin = JJJewelCadPlugin.Instance;
        RhinoApp.WriteLine(
            "JJ-JEWEL-CAD Rhino plugin is loaded for Rhino {0}; local IPC {1}.",
            RhinoApp.Version,
            plugin?.IsIpcRunning == true ? "listening" : "not listening");
        return Result.Success;
    }
}
