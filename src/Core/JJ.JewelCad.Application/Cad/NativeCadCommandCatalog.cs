using JJ.JewelCad.Contracts.Cad;

namespace JJ.JewelCad.Application.Cad;

public enum NativeCadCommandId { CreateFlatShank, CreateRoundedShank, CreateTaperedProfileBand, EditRingDimensions, CreateGemstone, CreateProngSetting, CreateFullBezel, EditGemstoneDimensions, PlaceGemstone, CreateBangle, CreateSolidKada, CreateConnectedRing, EditRingAssembly, CreateStud, CreateDropEarring, CreateGeometricPendant, CreateCableNecklace, CreateLinkBracelet, CreateSolidText, EngravePlanarText, CreatePattern, CreateConnector, AssignMaterial, CreateHoop, CreateDangle, EmbossPlanarText, CreateNameplate, CreateJewelleryVariant }
public sealed class NativeCadCommandDefinition
{
    internal NativeCadCommandDefinition(NativeCadCommandId id, string category, string name, string schema, string? selectedCategory = null, bool millimetresOnly = false)
    { Id = id; Category = category; Name = name; InputSchema = schema; SelectedCategory = selectedCategory; MillimetresOnly = millimetresOnly; }
    public NativeCadCommandId Id { get; }
    public string Category { get; }
    public string Name { get; }
    public string InputSchema { get; }
    public string? SelectedCategory { get; }
    public bool MillimetresOnly { get; }
}

/// <summary>Executable subset only. Every entry has a native dispatcher handler; unsupported tools stay outside this registry.</summary>
public static class NativeCadCommandCatalog
{
    public static IReadOnlyList<NativeCadCommandDefinition> Commands { get; } = Array.AsReadOnly(new[] {
        new NativeCadCommandDefinition(NativeCadCommandId.CreateJewelleryVariant, "Jewellery Variants", "Choose Jewellery Variant", "NativeOrnamentDimensions/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.EmbossPlanarText, "Text / Decoration", "Emboss Selected Solid (planar)", "RhinoTextRequest/native-v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateNameplate, "Text / Decoration", "Create Reviewed Nameplate", "NameplateSpecification/native-v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateHoop, "Earrings", "Create Single Hoop", "NativeOrnamentDimensions/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateDangle, "Earrings", "Create Single Dangle", "NativeOrnamentDimensions/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateSolidText, "Text / Decoration", "Create Solid Lettering", "RhinoTextRequest/native-v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.EngravePlanarText, "Text / Decoration", "Engrave Selected Solid (planar)", "RhinoTextRequest/native-v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreatePattern, "Text / Decoration", "Pattern Selected Solid", "NativePatternParameters/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateConnector, "Connectors", "Create Connector / Finding", "ConnectorConfiguration/native-v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.AssignMaterial, "Materials", "Assign Actual Rhino Material", "MaterialAppearance/native-v1"),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateFlatShank, "Ring / Shank", "Create Flat Shank", "RhinoRingBandParameters/v1"),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateRoundedShank, "Ring / Shank", "Create Rounded Shank", "RhinoRingBandParameters/v1"),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateTaperedProfileBand, "Ring / Shank", "Create Tapered-Profile Band", "RhinoRingBandParameters/v1"),
        new NativeCadCommandDefinition(NativeCadCommandId.EditRingDimensions, "Ring / Shank", "Edit Ring Dimensions", "RhinoRingBandParameters/v1", "RingBand"),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateGemstone, "Gemstone", "Create Gemstone", NativeGemstoneCommandCompiler.CommandId),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateProngSetting, "Setting / Prongs", "Create Prong Setting for Selected Stone", NativeProngCommandCompiler.CommandId, "AdvancedGemstone", true),
        new NativeCadCommandDefinition(NativeCadCommandId.EditGemstoneDimensions, "Gemstone", "Edit Gemstone Dimensions", "jj.gemstone.dimensions.v1", "AdvancedGemstone"),
        new NativeCadCommandDefinition(NativeCadCommandId.PlaceGemstone, "Gemstone", "Place / Orient Gemstone", "RhinoGemstonePose/v1", "AdvancedGemstone", true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateFullBezel, "Setting / Bezels", "Create Full Bezel for Selected Stone", NativeBezelCommandCompiler.CommandId, "AdvancedGemstone", true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateBangle, "Wristwear", "Create Closed Bangle", "RhinoWristwearParameters/bounded-band-v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateSolidKada, "Wristwear", "Create Solid Kada", "RhinoWristwearParameters/bounded-band-v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateConnectedRing, "Ring / Assembly", "Create Connected Ring (strict spec)", "NativeRingAssemblyCommand/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.EditRingAssembly, "Ring / Assembly", "Scoped Edit Connected Ring", "NativeRingAssemblyCommand/v1", "ConnectedRingAssembly", true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateStud, "Earrings", "Create Single Stud", "NativeOrnamentDimensions/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateDropEarring, "Earrings", "Create Single Drop Earring", "NativeOrnamentDimensions/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateGeometricPendant, "Pendants", "Create Geometric Pendant", "NativeOrnamentDimensions/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateCableNecklace, "Necklace", "Create Cable Necklace (no clasp)", "NativeOrnamentDimensions/v1", millimetresOnly: true),
        new NativeCadCommandDefinition(NativeCadCommandId.CreateLinkBracelet, "Wristwear", "Create Link Bracelet (no clasp)", "NativeBraceletDimensions/v1", millimetresOnly: true)
    });
    public static NativeCadCommandDefinition Get(NativeCadCommandId id) => Commands.SingleOrDefault(c => c.Id == id) ??
        throw new ArgumentException("Unknown or unsupported native CAD command.", nameof(id));
    public static string? UnavailableReason(NativeCadCommandId id, bool hasDocument, string? selectedCategory, bool millimetreDocument)
    {
        var command = Get(id);
        if (!hasDocument) return "Open a Rhino document first.";
        if (command.MillimetresOnly && !millimetreDocument) return "This native tool requires a millimetre document.";
        if (command.SelectedCategory is not null && !string.Equals(command.SelectedCategory, selectedCategory, StringComparison.Ordinal))
            return "Select exactly one managed " + command.SelectedCategory + " component first.";
        return null;
    }
}
