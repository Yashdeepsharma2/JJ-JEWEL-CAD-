using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Contracts.Cad;
using Rhino;
using Rhino.Commands;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class NativeCadCommandDispatcher
{
    private static readonly IReadOnlyDictionary<NativeCadCommandId, Func<RhinoDoc, Result>> Handlers =
        new Dictionary<NativeCadCommandId, Func<RhinoDoc, Result>> {
            [NativeCadCommandId.CreateJewelleryVariant] = doc => NativeOrnamentTool.ChooseVariant(doc),
            [NativeCadCommandId.EmbossPlanarText] = doc => NativeTextTool.Run(doc, false, emboss: true),
            [NativeCadCommandId.CreateNameplate] = doc => NativeTextTool.Run(doc, false, nameplate: true),
            [NativeCadCommandId.CreateHoop] = doc => NativeOrnamentTool.Run(doc, NativeOrnamentKind.Hoop),
            [NativeCadCommandId.CreateDangle] = doc => NativeOrnamentTool.Run(doc, NativeOrnamentKind.Dangle),
            [NativeCadCommandId.CreateSolidText] = doc => NativeTextTool.Run(doc, false),
            [NativeCadCommandId.EngravePlanarText] = doc => NativeTextTool.Run(doc, true),
            [NativeCadCommandId.CreatePattern] = doc => NativePatternConnectorTools.Pattern(doc),
            [NativeCadCommandId.CreateConnector] = doc => NativePatternConnectorTools.Connector(doc),
            [NativeCadCommandId.AssignMaterial] = doc => NativeMaterialTool.Run(doc),
            [NativeCadCommandId.CreateFlatShank] = doc => NativeRingTool.Run(doc, NativeRingCommandId.CreateFlatShank),
            [NativeCadCommandId.CreateRoundedShank] = doc => NativeRingTool.Run(doc, NativeRingCommandId.CreateRoundedShank),
            [NativeCadCommandId.CreateTaperedProfileBand] = doc => NativeRingTool.Run(doc, NativeRingCommandId.CreateTaperedProfileBand),
            [NativeCadCommandId.EditRingDimensions] = doc => NativeRingTool.Run(doc, NativeRingCommandId.EditRingDimensions),
            [NativeCadCommandId.EditGemstoneDimensions] = doc => NativeGemstoneEditTool.Run(doc, placement: false),
            [NativeCadCommandId.PlaceGemstone] = doc => NativeGemstoneEditTool.Run(doc, placement: true),
            [NativeCadCommandId.CreateGemstone] = doc => NativeGemstoneTool.Run(doc),
            [NativeCadCommandId.CreateProngSetting] = doc => NativeProngTool.Run(doc),
            [NativeCadCommandId.CreateLinkBracelet] = doc => NativeBraceletTool.Run(doc),
            [NativeCadCommandId.CreateStud] = doc => NativeOrnamentTool.Run(doc, NativeOrnamentKind.Stud),
            [NativeCadCommandId.CreateDropEarring] = doc => NativeOrnamentTool.Run(doc, NativeOrnamentKind.Drop),
            [NativeCadCommandId.CreateGeometricPendant] = doc => NativeOrnamentTool.Run(doc, NativeOrnamentKind.GeometricPendant),
            [NativeCadCommandId.CreateCableNecklace] = doc => NativeOrnamentTool.Run(doc, NativeOrnamentKind.CableNecklace),
            [NativeCadCommandId.CreateConnectedRing] = doc => NativeRingAssemblyTool.Run(doc, false),
            [NativeCadCommandId.EditRingAssembly] = doc => NativeRingAssemblyTool.Run(doc, true),
            [NativeCadCommandId.CreateBangle] = doc => NativeWristwearTool.Run(doc, false),
            [NativeCadCommandId.CreateSolidKada] = doc => NativeWristwearTool.Run(doc, true),
            [NativeCadCommandId.CreateFullBezel] = doc => NativeProngTool.Run(doc, bezel: true)
        };
    internal static Result Run(RhinoDoc document, NativeCadCommandId id)
    {
        if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || !Handlers.TryGetValue(id, out var handler))
        { RhinoApp.WriteLine("Native command is unknown or its document is no longer active."); return Result.Failure; }
        var selected = document.Objects.GetSelectedObjects(false, false).Take(2).ToArray();
        var category = selected.Length == 1 && selected[0].Attributes.GetUserString("JJ.JewelCad.Managed") == "1" ?
            selected[0].Attributes.GetUserString("JJ.JewelCad.Category") : null;
        var unavailable = NativeCadCommandCatalog.UnavailableReason(id, true, category, document.ModelUnitSystem == UnitSystem.Millimeters);
        if (unavailable is not null) { RhinoApp.WriteLine(unavailable); return Result.Failure; }
        // Every registered handler opens its validated parameter/review workflow; none returns placeholder success.
        return handler(document);
    }
}
