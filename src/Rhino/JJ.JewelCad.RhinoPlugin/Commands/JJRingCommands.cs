using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts.Cad;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;

namespace JJ.JewelCad.RhinoPlugin.Commands;

public sealed class JJFlatShankCommand : Command
{
    public override string EnglishName => "JJFLATSHANK";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateFlatShank);
}
public sealed class JJRoundedShankCommand : Command
{
    public override string EnglishName => "JJROUNDEDSHANK";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateRoundedShank);
}
public sealed class JJTaperedProfileCommand : Command
{
    // Existing band engine tapers its cross-section, not its width around the ring circumference.
    public override string EnglishName => "JJTAPEREDPROFILE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateTaperedProfileBand);
}
public sealed class JJEditRingCommand : Command
{
    public override string EnglishName => "JJEDITRING";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.EditRingDimensions);
}
