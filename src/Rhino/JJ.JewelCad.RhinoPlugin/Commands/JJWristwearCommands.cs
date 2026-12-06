using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
namespace JJ.JewelCad.RhinoPlugin.Commands;
public sealed class JJBangleCommand : Command
{
    public override string EnglishName => "JJBANGLE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateBangle);
}
public sealed class JJSolidKadaCommand : Command
{
    public override string EnglishName => "JJSOLIDKADA";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateSolidKada);
}

public sealed class JJLinkBraceletCommand : Command
{
    public override string EnglishName => "JJLINKBRACELET";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateLinkBracelet);
}
