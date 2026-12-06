using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;

namespace JJ.JewelCad.RhinoPlugin.Commands;

public sealed class JJProngCommand : Command
{
    public override string EnglishName => "JJPRONGSETTING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateProngSetting);
}

public sealed class JJBezelCommand : Command
{
    public override string EnglishName => "JJBEZELSETTING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateFullBezel);
}
