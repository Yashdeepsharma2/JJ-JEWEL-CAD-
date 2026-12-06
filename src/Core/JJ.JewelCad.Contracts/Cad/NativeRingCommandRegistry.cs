namespace JJ.JewelCad.Contracts.Cad;

public enum NativeRingCommandId { CreateFlatShank, CreateRoundedShank, CreateTaperedProfileBand, EditRingDimensions }

public sealed class NativeRingCommandDefinition
{
    internal NativeRingCommandDefinition(NativeRingCommandId id, string name, RhinoJewelleryProfileKind? profile)
    { Id = id; Name = name; Profile = profile; }
    public NativeRingCommandId Id { get; }
    public string Name { get; }
    public RhinoJewelleryProfileKind? Profile { get; }
    public bool RequiresSelection => Id == NativeRingCommandId.EditRingDimensions;
}

/// <summary>Closed executable subset. Unsupported tools are NOT registered with a fake handler.</summary>
public static class NativeRingCommandRegistry
{
    public static IReadOnlyList<NativeRingCommandDefinition> Commands { get; } = Array.AsReadOnly(new[] {
        new NativeRingCommandDefinition(NativeRingCommandId.CreateFlatShank, "Create Flat Shank", RhinoJewelleryProfileKind.Flat),
        new NativeRingCommandDefinition(NativeRingCommandId.CreateRoundedShank, "Create Rounded Shank", RhinoJewelleryProfileKind.Rounded),
        new NativeRingCommandDefinition(NativeRingCommandId.CreateTaperedProfileBand, "Create Tapered-Profile Band", RhinoJewelleryProfileKind.Tapered),
        new NativeRingCommandDefinition(NativeRingCommandId.EditRingDimensions, "Edit Ring Dimensions", null)
    });
    public static NativeRingCommandDefinition Get(NativeRingCommandId id) =>
        Commands.SingleOrDefault(c => c.Id == id) ?? throw new ArgumentException("Unsupported native ring command.", nameof(id));

    /// <summary>Input schema is RhinoRingBandParameters: explicit units, profile, dimensions, taper and version.
    /// This validates and compiles only; possession of a request is not proof of user approval.</summary>
    public static RhinoJewelleryRequest Compile(NativeRingCommandId id, string documentId, string designId,
        string componentId, string approvalId, RhinoRingBandParameters parameters)
    {
        var definition = Get(id);
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));
        if (parameters.ProfileKind is not (RhinoJewelleryProfileKind.Flat or RhinoJewelleryProfileKind.Rounded or RhinoJewelleryProfileKind.Tapered))
            throw new ArgumentException("The native editor supports Flat, Rounded and Tapered profiles only.", nameof(parameters));
        var error = parameters.Validate();
        if (error is not null) throw new ArgumentException(error, nameof(parameters));
        if (definition.Profile is not null && definition.Profile != parameters.ProfileKind)
            throw new ArgumentException("Parameters do not match the registered command profile.", nameof(parameters));
        var request = new RhinoJewelleryRequest(definition.RequiresSelection ? RhinoJewelleryOperationKind.RegenerateRingBand :
            RhinoJewelleryOperationKind.CreateRingBand, documentId, designId, componentId, approvalId, parameters);
        error = request.Validate();
        if (error is not null) throw new ArgumentException(error, nameof(parameters));
        return request;
    }
}
