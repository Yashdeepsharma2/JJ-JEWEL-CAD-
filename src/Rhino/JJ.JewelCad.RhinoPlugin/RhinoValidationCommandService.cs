using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Manufacturing;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Runs a manufacturing validation against the live Rhino document and returns it in wire form.
///
/// This is the only place where the domain engine, the Rhino inspector and the wire contracts meet. Keeping the mapping here
/// rather than in the dispatcher means the rules can still be tested without Rhino, and the wire format can change without
/// touching the engine.
///
/// The service is read-only. It never modifies, adds or deletes geometry, needs no approval, and records the document revision
/// it inspected on the result so a report can be matched to the document state it describes.
/// </summary>
internal sealed class RhinoValidationCommandService
{
    private const string InspectionMethod = "RhinoCommon + triangle-mesh ray cast (rhino-manufacturing/1.0.0)";

    private readonly ILogger<RhinoValidationCommandService> _logger;
    private readonly Func<IEnumerable<ManufacturingProfile>>? _additionalProfiles;

    /// <param name="additionalProfiles">
    /// Profiles beyond the shipped ones - a workshop's own rule sets, loaded from files. Supplied as a delegate rather than as
    /// a reference to the store, so this project keeps depending only on the domain and a plugin build cannot drag the
    /// application's persistence layer into Rhino. Left null, only the shipped profiles exist.
    /// </param>
    public RhinoValidationCommandService(
        ILogger<RhinoValidationCommandService> logger,
        Func<IEnumerable<ManufacturingProfile>>? additionalProfiles = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _additionalProfiles = additionalProfiles;
    }

    /// <summary>
    /// Executes a validation request and returns the result, or an error describing why it could not be produced.
    ///
    /// A failure here is a failure to inspect, never a pass. A caller that gets an error has learned nothing about the
    /// design, and the error text says so rather than leaving the absence of findings to be read as one.
    /// </summary>
    public (RhinoValidationResult? Result, string? Error) Execute(
        RhinoDoc document,
        RhinoValidationRequest request)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        // An explicit target list is checked for existence before anything is inspected. Reporting on the objects that
        // happened to still exist would produce a partial result that reads as a complete one.
        if (request.TargetObjectIds.Count > 0)
        {
            foreach (var id in request.TargetObjectIds)
            {
                if (!Guid.TryParse(id, out var objectId))
                    return (null, $"'{id}' is not a Rhino object id.");

                if (document.Objects.FindId(objectId) is null)
                    return (null,
                        $"Object {id} was not found in this document. Nothing was validated, because a result covering " +
                        "only the objects that still exist would be read as a result covering all of them.");
            }
        }

        // Respect the authorized scope. An empty selection must never silently inspect the whole document.
        RhinoObject[]? scopedObjects = null;
        if (request.TargetObjectIds.Count > 0)
            scopedObjects = request.TargetObjectIds.Select(id => document.Objects.FindId(Guid.Parse(id))!).ToArray();
        else if (request.Scope == RhinoValidationScope.Selection)
            scopedObjects = document.Objects.GetSelectedObjects(false, false).ToArray();
        else if (request.Scope == RhinoValidationScope.Component)
            return (null, "Component validation requires explicit target IDs; no document-wide fallback.");
        if (scopedObjects is { Length: 0 }) return (null, "Nothing selected. No geometry was inspected.");
        var subject = RhinoManufacturingInspector.InspectDocument(
            document, request.ThinWallThresholdMillimeters, out var evidence, request.CategoryHint, scopedObjects);

        var profile = ResolveProfile(request, out var profileError);
        if (profileError is not null) return (null, profileError);

        // Evidence gathered during inspection (an open Brep, an object Rhino says is invalid) has to reach the report, or a
        // body the inspector rejected would still produce a clean rule run. It is added to the subject before validation so
        // the engine sees it as invalid and returns NotManufacturable rather than a pass.
        foreach (var finding in evidence)
            if (finding.Severity == ValidationSeverity.Error) subject.MarkInvalid(finding);

        // The engine computes the verdict from the findings; it is never taken from the request or stored beside them.
        var report = ManufacturingValidationEngine.Validate(
            subject, profile, DateTimeOffset.UtcNow, InspectionMethod);

        var inspected = subject.Value("assembly.inspectedObjectCount");
        if (inspected is null || inspected.Value == 0d)
            return (null,
                "Nothing was inspected. The request matched no bodies that could be analysed as solids, so no result is " +
                "reported rather than an empty pass.");

        var skipped = subject.Value("assembly.skippedObjectCount") ?? 0d;
        if (skipped > 0d)
            _logger.LogInformation(
                new EventId(4201, "ValidationSkippedBodies"),
                "Validation inspected {Inspected} bodies and skipped {Skipped} that were not solids, curves or surfaces.",
                inspected.Value, skipped);

        return (ToWire(report, request), null);
    }

    /// <summary>
    /// Finds the profile a request names.
    ///
    /// A request naming a profile that does not exist is an error, not a fallback to the default. Quietly validating against
    /// different rules than the client asked for would produce a report labelled with a profile that was never applied.
    /// </summary>
    private ManufacturingProfile? ResolveProfile(RhinoValidationRequest request, out string? error)
    {
        error = null;
        if (request.ProfileId is null) return null;

        // Shipped profiles are searched first, so an imported profile cannot shadow one by reusing its id. The registry
        // refuses such an import, but the ordering here means the shipped rule set still wins if one reaches this point.
        var candidates = StandardProfiles.All.Concat(_additionalProfiles?.Invoke() ?? Enumerable.Empty<ManufacturingProfile>());

        var match = candidates.FirstOrDefault(profile =>
            string.Equals(profile.Id, request.ProfileId, StringComparison.OrdinalIgnoreCase));

        if (match is not null) return match;

        // The client's picker may label a profile by its name rather than its id. Only an exact, case-insensitive match is
        // accepted; there is deliberately no fuzzy fallback.
        var byName = candidates.FirstOrDefault(profile =>
            string.Equals(profile.Name, request.ProfileId, StringComparison.OrdinalIgnoreCase));
        if (byName is not null) return byName;

        error =
            $"The profile '{request.ProfileId}' was not found. Nothing was validated rather than falling back to a " +
            "different rule set, because a report must record the rules that were actually applied.";
        return null;
    }

    /// <summary>Maps the domain report onto the wire result.</summary>
    private static RhinoValidationResult ToWire(ManufacturingReport report, RhinoValidationRequest request)
    {
        var findings = new List<RhinoValidationFindingDto>(report.Findings.Count);
        foreach (var finding in report.Findings)
        {
            findings.Add(new RhinoValidationFindingDto(
                finding.RuleId,
                finding.RuleVersion,
                finding.Severity.ToString(),
                finding.Category.ToString(),
                finding.Title,
                finding.Message,
                finding.CorrectiveGuidance,
                finding.Measurement?.Measured,
                finding.Measurement?.Minimum,
                finding.Measurement?.Maximum,
                finding.Measurement?.Unit,
                finding.Target?.RhinoObjectId,
                finding.Target?.ComponentId,
                finding.Target?.LocationX,
                finding.Target?.LocationY,
                finding.Target?.LocationZ,
                finding.RuleSource));
        }

        return new RhinoValidationResult(
            report.ReportId,
            report.Verdict.ToString(),
            report.VerdictExplanation,
            findings,
            report.ErrorCount,
            report.WarningCount,
            report.InformationCount,
            report.PassedCount,
            report.CoverageGapCount,
            report.GeometryIsValid,
            request.Scope.ToString(),
            report.Profile?.Id,
            report.Profile?.Version,
            report.ReproducibilityDigest,
            report.InspectionMethod,
            new Dictionary<string, string>(report.Parameters),
            ManufacturingReport.Disclaimer,
            report.GeneratedAt);
    }
}
