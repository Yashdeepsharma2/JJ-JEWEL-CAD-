using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
namespace JJ.JewelCad.RhinoPlugin.Commands;
public sealed class JJConnectedRingCommand : Command
{
    public override string EnglishName => "JJCONNECTEDRING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateConnectedRing);
}
public sealed class JJEditAssemblyCommand : Command
{
    public override string EnglishName => "JJEDITASSEMBLY";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.EditRingAssembly);
}
