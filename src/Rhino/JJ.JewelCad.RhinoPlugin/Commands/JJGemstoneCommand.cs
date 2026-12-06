using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;

namespace JJ.JewelCad.RhinoPlugin.Commands;

public sealed class JJGemstoneCommand : Command
{
    public override string EnglishName => "JJGEMSTONE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateGemstone);
}

public sealed class JJEditGemstoneCommand : Command
{
    public override string EnglishName => "JJEDITGEMSTONE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.EditGemstoneDimensions);
}
public sealed class JJPlaceGemstoneCommand : Command
{
    public override string EnglishName => "JJPLACEGEMSTONE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.PlaceGemstone);
}
