using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Planning;

public sealed record ConstructionReviewStage(string Id, IReadOnlyList<string> DependsOn, string ExpectedOutput, string Validation, bool Destructive);
public sealed record RingConstructionReview(RingBandParameters Parameters, string DimensionSource, IReadOnlyList<ConstructionReviewStage> Stages,
    IReadOnlyList<string> Blockers, string Strategy);
/// <summary>Explicit parametric shank review. Never pretends point/sphere plans are complete rings or disconnected heads are joined metal.</summary>
public static class RingConstructionPlanner
{
    public static RingConstructionReview Review(RingBandParameters parameters, ModellingPrecision precision, string dimensionSource,
        bool dimensionsReviewed, bool requestShouldersOrHead, bool requestGeneratedMesh)
    {
        if (parameters is null || precision is null) throw new ArgumentNullException(nameof(parameters));
        if (string.IsNullOrWhiteSpace(dimensionSource) || dimensionSource.Length > 1000 || dimensionSource.Any(char.IsControl)) throw new DomainValidationException("Ring dimensions require a bounded explicit source, not image-derived certainty.");
        var validation = parameters.Validate(precision); var blockers = validation.Errors.Select(e => e.Message).ToList();
        if (!dimensionsReviewed) blockers.Add("User must review exact ring dimensions/profile and active document units/tolerance; no default-size authorization.");
        if (requestShouldersOrHead) blockers.Add("This plan reviews shank only. Head/basket/shoulders, metal connectivity and seats require separately reviewed native construction; never fabricate attachment points.");
        if (requestGeneratedMesh) blockers.Add("Generated mesh is an unapproved reference, not an editable parametric ring replacement. Explicit mesh strategy/conversion/import required separately.");
        var stages = new[] {
            new ConstructionReviewStage("dimensions", Array.Empty<string>(), "Explicit diameter, width, thickness, profile, unit/tolerance and dimension provenance", "Reject unknown/invalid values or incompatible round/square cross-section dimensions; no auto-clamping.", false),
            new ConstructionReviewStage("native-shank", Array.AsReadOnly(new[] { "dimensions" }), "Existing typed CreateRingBand request only after fresh host-bound approval", "Host must validate closure, dimensions, stable design/component identities and unrelated-object preservation.", false),
            new ConstructionReviewStage("inspect", Array.AsReadOnly(new[] { "native-shank" }), "Persisted editable parameters and actual host geometry references", "Read back dimensions/closure/layer/name metadata; no solidness/fit/strength or rollback claim from this review.", false)
        };
        return new(parameters, dimensionSource, Array.AsReadOnly(stages), blockers.AsReadOnly(), "Native parametric shank recommended for explicit ring inputs; no automatic mesh/model/provider fallback. Review only, not execution authority.");
    }
}
