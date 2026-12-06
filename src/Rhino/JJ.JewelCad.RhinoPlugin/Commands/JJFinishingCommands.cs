using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.RhinoPlugin.Workspace;
using Rhino;
using Rhino.Commands;
namespace JJ.JewelCad.RhinoPlugin.Commands;
public sealed class JJSolidTextCommand : Command
{
    public override string EnglishName => "JJSOLIDTEXT";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateSolidText);
}
public sealed class JJEngraveCommand : Command
{
    public override string EnglishName => "JJENGRAVE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.EngravePlanarText);
}
public sealed class JJPatternCommand : Command
{
    public override string EnglishName => "JJPATTERN";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreatePattern);
}
public sealed class JJConnectorCommand : Command
{
    public override string EnglishName => "JJCONNECTOR";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateConnector);
}
public sealed class JJMaterialCommand : Command
{
    public override string EnglishName => "JJASSIGNMATERIAL";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.AssignMaterial);
}

public sealed class JJHoopCommand : Command
{
    public override string EnglishName => "JJHOOP";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateHoop);
}
public sealed class JJDangleCommand : Command
{
    public override string EnglishName => "JJDANGLE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateDangle);
}

public sealed class JJEmbossCommand : Command
{
    public override string EnglishName => "JJEMBOSS";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.EmbossPlanarText);
}
public sealed class JJNameplateCommand : Command
{
    public override string EnglishName => "JJNAMEPLATE";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateNameplate);
}

public sealed class JJVariantCommand : Command
{
    public override string EnglishName => "JJJEWELLERYVARIANT";
    protected override Result RunCommand(RhinoDoc doc, RunMode mode) => NativeCadCommandDispatcher.Run(doc, NativeCadCommandId.CreateJewelleryVariant);
}
