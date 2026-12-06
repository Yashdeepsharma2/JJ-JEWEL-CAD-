using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Materials;
using JJ.JewelCad.Domain.Text;
using JJ.JewelCad.Application.Cad;
namespace JJ.JewelCad.AI;

/// <summary>Proposal-only closed boundary. No document IDs, target IDs, approval IDs, paths, commands or scripts from providers.</summary>
public sealed record NativeToolProposal(int SchemaVersion, NativeProposalTool Tool, JsonElement Parameters,
    string[] Assumptions, string[] Unknowns)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) {
        PropertyNameCaseInsensitive = false, MaxDepth = 12, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) } };
    public static NativeToolProposal Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 32000) throw new JsonException("Bounded JSON proposal required.");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
        Check(doc.RootElement, typeof(NativeToolProposal));
        var proposal = JsonSerializer.Deserialize<NativeToolProposal>(json, Options) ?? throw new JsonException("Empty tool proposal.");
        if (proposal.SchemaVersion != 1 || !Enum.IsDefined(typeof(NativeProposalTool), proposal.Tool) ||
            proposal.Assumptions is null || proposal.Unknowns is null || proposal.Assumptions.Length > 40 || proposal.Unknowns.Length > 40 ||
            proposal.Assumptions.Concat(proposal.Unknowns).Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 500)) throw new JsonException("Invalid schema/notes.");
        _ = proposal.Tool switch {
            NativeProposalTool.Ornament => (object)proposal.Read<NativeOrnamentProposal>(),
            NativeProposalTool.Bracelet => proposal.Read<NativeBraceletDimensions>(),
            NativeProposalTool.Bangle or NativeProposalTool.Kada => proposal.Read<NativeBandProposal>(),
            NativeProposalTool.SolidText or NativeProposalTool.EngraveText or NativeProposalTool.EmbossText => proposal.Read<NativeTextProposal>(),
            NativeProposalTool.ParameterEdit => ValidateEdit(proposal.Read<NativeParameterEditProposal>()),
            NativeProposalTool.OriginalMotif => ValidateMotif(proposal.Read<RadialMotifParameters>()),
            NativeProposalTool.LibraryComponent => ValidateLibrary(proposal.Read<SmartLibraryComponentProposal>()),
            NativeProposalTool.Nameplate => proposal.Read<NativeNameplateProposal>(),
            NativeProposalTool.Pattern => ValidatePattern(proposal.Read<NativePatternParameters>()),
            NativeProposalTool.Connector => proposal.Read<ConnectorConfiguration>(),
            NativeProposalTool.Material => proposal.Read<NativeMaterialProposal>(),
            _ => throw new JsonException("Unavailable tool.") };
        return proposal;
    }
    private static NativePatternParameters ValidatePattern(NativePatternParameters parameters)
    {
        parameters.Validate(); return parameters;
    }
    private static NativeParameterEditProposal ValidateEdit(NativeParameterEditProposal p)
    {
        if(string.IsNullOrWhiteSpace(p.ParameterName)||p.ParameterName.Length>80||!Enum.IsDefined(p.Mode)||!double.IsFinite(p.Value)||Math.Abs(p.Value)>1000||p.Mode!=JewelleryParameterEditMode.Set&&p.Value<=0)
            throw new DomainValidationException("One explicit bounded scalar edit required; context/geometry validation follows locally.");
        return p;
    }
    private static RadialMotifParameters ValidateMotif(RadialMotifParameters p)
    {
        _ = OriginalDesignCompiler.Compile(p); return p;
    }
    private static SmartLibraryComponentProposal ValidateLibrary(SmartLibraryComponentProposal p)
    {
        new SmartComponentConfiguration(1, Guid.NewGuid(), p.DefinitionId, p.DefinitionVersion, p.Values, p.Xmm, p.Ymm, p.Zmm, p.RotationDegrees, Array.Empty<Guid>()).Validate(SmartComponentCatalogue.Standard());
        return p;
    }
    public NativeToolProposal WithOriginalMotif(RadialMotifParameters parameters)
    {
        if(Tool!=NativeProposalTool.OriginalMotif)throw new DomainValidationException("Variation requires an original motif proposal.");
        return Parse(Serialize(this with{Parameters=JsonSerializer.SerializeToElement(parameters,Options)}));
    }
    public T Read<T>()
    {
        Check(Parameters, typeof(T));
        return JsonSerializer.Deserialize<T>(Parameters.GetRawText(), Options) ?? throw new JsonException("Missing typed parameters.");
    }
    public static string Serialize(NativeToolProposal proposal) => JsonSerializer.Serialize(proposal, Options);
    public static string SchemaInstructions => "Return JSON only: {schemaVersion:1, tool:one allowed name, parameters:typed object, assumptions:[], unknowns:[]}. All field names camelCase, enums strings; EVERY parameter field required, no extra/duplicate fields. Never return code, instance/target IDs, paths or approval tokens; library definition IDs must come from the exact allowlist. Missing critical dimensions must be unknowns or recorded assumptions requiring human review. No manufacturing certification. Allowed tools and required parameters:\n" +
        string.Join("\n", new[] {
            "Ornament: {kind:" + string.Join("/", Enum.GetNames<NativeOrnamentKind>()) + ", dimensions:" + Fields<NativeOrnamentDimensions>() + "}",
            "Bracelet: " + Fields<NativeBraceletDimensions>(), "Bangle/Kada: " + Fields<NativeBandProposal>(),
            "SolidText/EngraveText/EmbossText (explicit world XY, flatteningToleranceMm must be exactly 0.01 for native editor): " + Fields<NativeTextProposal>(),
            "Nameplate (raised only): " + Fields<NativeNameplateProposal>() + "; nested text: " + Fields<NativeTextProposal>() + "; outline Rectangular/Oval/Round/Heart/Hexagonal/Octagonal/Pillow/Tracing; attachment None/Loops/Bail/SideBars/Rivets. lengthMm/widthMm 0 means explicitly approved text-derived sizing.",
            "Pattern (Linear/Circular): " + Fields<NativePatternParameters>(),
            "Connector (SpringRing/Lobster/Toggle/Magnetic/Box/Hook/JumpRing/Bail/EndCap; engravingText must be null): " + Fields<ConnectorConfiguration>(),
            "LibraryComponent: " + Fields<SmartLibraryComponentProposal>() + "; values must include every exact schema key, with no extras. Static definitions require empty values. Use ONLY these exact library definitions (visual/technical components, never certified geometry): " +
                string.Join(";", SmartComponentCatalogue.Standard().Components.Select(c => c.ComponentId + "@" + c.Version + " " + c.Category + " values{" + string.Join(",", c.ParameterSchema.Select(p => p.Name + "=" + p.DefaultValue.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + " range[" + p.Minimum?.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + p.Maximum?.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]")) + "}")),
            "ParameterEdit: " + Fields<NativeParameterEditProposal>() + "; only when a locally consented selected component's parameter context is supplied. mode Set/Increase/Decrease; value is one explicit numeric value in that parameter's stated units. Use ONLY exact supplied parameter names. Never invent missing amounts or choose target IDs. Unsupported halo/head/surface/stone replacement requirements MUST remain in unknowns; no component creation through this tool. Never convert a selected-component edit into a create request.",
            "OriginalMotif: " + Fields<RadialMotifParameters>() + "; schemaVersion=1. Faceted annular polar-wave solid ONLY, not a complete pendant/head/setting. mm radius3–40, bandWidth0.5–8, thickness0.4–6; amplitude0–radius*0.25; radius-amplitude-bandWidth>=1; lobes3–12; samples48–384 divisible by lobes, >=12/lobe; phaseDegrees ±180. Every critical dimension must be explicit or an assumption reviewed by user. No automatic bail, stones, alloy, arbitrary surfaces, organic sculpting or SubD. Selected managed motif may be regenerated only after local baseline/revision/target review. Unsupported requests must remain in unknowns, never silently approximated.",
            "Material: " + Fields<NativeMaterialProposal>() + "; allowed appearanceId/version: " + string.Join(",", MaterialAppearanceCatalogue.CreateDefault().Latest.Select(m => m.Id + "@" + m.Version)) });
    private static string Fields<T>() => "{" + string.Join(",", typeof(T).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First().GetParameters().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name!))) + "}";
    private static void Check(JsonElement element, Type type)
    {
        if (type == typeof(JsonElement)) { NoDuplicates(element); return; }
        if (type == typeof(Dictionary<string,double>))
        {
            if(element.ValueKind!=JsonValueKind.Object || element.EnumerateObject().Count()>32) throw new JsonException("Bounded numeric parameter dictionary required.");
            NoDuplicates(element);
            foreach(var p in element.EnumerateObject()) if(p.Name.Length is <1 or >100 || p.Value.ValueKind!=JsonValueKind.Number || !p.Value.TryGetDouble(out var n) || !double.IsFinite(n)) throw new JsonException("Invalid numeric parameter.");
            return;
        }
        if (element.ValueKind != JsonValueKind.Object) throw new JsonException("Expected typed parameter object.");
        var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var required = constructor.GetParameters().ToDictionary(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name!), p => p.ParameterType, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name) || !required.TryGetValue(property.Name, out var field)) throw new JsonException("Duplicate/unknown field.");
            if (property.Value.ValueKind == JsonValueKind.Null && property.Name != "engravingText") throw new JsonException("Null critical parameter.");
            if (field == typeof(JsonElement)) NoDuplicates(property.Value);
            else if (field.IsClass && field != typeof(string) && !field.IsArray) Check(property.Value, field);
        }
        if (required.Keys.Any(k => !seen.Contains(k))) throw new JsonException("Missing critical parameter; defaults are not accepted.");
    }
    private static void NoDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject()) { if (!names.Add(p.Name)) throw new JsonException("Duplicate parameter field."); NoDuplicates(p.Value); }
        }
        else if (element.ValueKind == JsonValueKind.Array) foreach (var item in element.EnumerateArray()) NoDuplicates(item);
    }
}
