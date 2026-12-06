using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
namespace JJ.JewelCad.RhinoPlugin.Commands;
public sealed class JJStudCommand : Command
{
    public override string EnglishName => "JJSTUD";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateStud);
}
public sealed class JJDropCommand : Command
{
    public override string EnglishName => "JJDROPEARRING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateDropEarring);
}
public sealed class JJPendantCommand : Command
{
    public override string EnglishName => "JJGEOMETRICPENDANT";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateGeometricPendant);
}
public sealed class JJCableCommand : Command
{
    public override string EnglishName => "JJCABLENECKLACE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateCableNecklace);
}
