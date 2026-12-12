using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Planning;

public sealed record TypedPlanTool(string Id, GeometryOperationKind Kind, bool AiPlanSchemaEnabled,
    IReadOnlyList<string> RequiredParameters, string Preconditions, string ExpectedResult, string Limitations);
/// <summary>Closed typed catalogue; no command strings, paths, code, reflection or invented target IDs.</summary>
public static class TypedPlanToolCatalogue
{
    public const int SchemaVersion = 1;
    public static IReadOnlyList<TypedPlanTool> All { get; } = Array.AsReadOnly(new[] {
        new TypedPlanTool("CreatePoint", GeometryOperationKind.CreatePoint, true, Array.AsReadOnly(new[] { "x", "y", "z" }),
            "Explicit document units, identity/revision, scoped user approval and finite bounded coordinates.", "Acknowledged new document revision; geometry IDs require separate native inspection.", "Creates one point only, not a ring, stone or manufacturing feature. Undo/rollback must be verified on host."),
        new TypedPlanTool("CreateSphere", GeometryOperationKind.CreateSphere, true, Array.AsReadOnly(new[] { "x", "y", "z", "radius" }),
            "Same guards; explicitly sourced positive finite radius <=1000000 in document units.", "Acknowledged new revision; host geometry validation still required.", "One sphere only; not a gemstone cut, setting or ring. No material/strength inference."),
        new TypedPlanTool("CreateLine", GeometryOperationKind.CreateLine, false, Array.AsReadOnly(new[] { "x", "y", "z", "endX", "endY", "endZ" }),
            "Typed manual route only, explicit distinct finite endpoints and host guards.", "Acknowledged new revision; no arbitrary curve/script.", "Not enabled in provider AiPlanJson schema1; no inferred endpoints.")
    });
    public static TypedPlanTool Require(GeometryOperation operation, int schemaVersion, bool providerSchema)
    {
        if (operation is null || schemaVersion != SchemaVersion) throw new DomainValidationException("Unknown tool/schema; no execution mapping.");
        var tool = All.SingleOrDefault(t => t.Kind == operation.Kind) ?? throw new DomainValidationException("No typed execution mapping.");
        if (providerSchema && !tool.AiPlanSchemaEnabled) throw new DomainValidationException("Tool is not enabled in this provider schema.");
        return tool;
    }
}

public static class DesignPlanRevision
{
    /// <summary>Replacement receives a new plan identity and must pass fresh review/approval. No mutation/execution here.</summary>
    public static DesignPlan Replace(DesignPlan original, IEnumerable<DesignPlanStep> replacement, string currentDocumentRevision)
    {
        if (original is null) throw new ArgumentNullException(nameof(original));
        if (currentDocumentRevision != original.DocumentRevision) throw new DomainValidationException("Document changed; regenerate/review against fresh context rather than rebind stale edits.");
        var ordered = new JJ.JewelCad.Application.Services.DesignPlanValidationService().GetExecutionOrder(replacement);
        return new DesignPlan(Guid.NewGuid().ToString("N"), original.DocumentId, original.DocumentRevision, original.CreatedBy, ordered, original.Authoring?.ForUserEdit(original.PlanId));
    }
}
