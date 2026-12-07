namespace JJ.JewelCad.Domain.Export;

/// <summary>
/// The typed operations an AI export plan may contain.
///
/// <para><b>Why this is a closed enum.</b> The brief forbids the AI executing unrestricted scripts. A closed set of operations, each validated by the
/// applier and none of them a string that reaches a command interpreter, is what makes that structural rather than a promise. An operation outside
/// this set cannot be represented, so it cannot be applied.</para>
/// </summary>
public enum ExportPlanOperation
{
    /// <summary>Choose the format and the output name for the export.</summary>
    SetFormat = 0,

    /// <summary>Choose what the export covers: whole document, selection, named objects.</summary>
    SetScope = 1,

    /// <summary>Set the mesh density before a mesh export.</summary>
    SetMeshDensity = 2,

    /// <summary>Run the manufacturing validation before exporting, and record its result.</summary>
    RunValidation = 3,

    /// <summary>Export one file.</summary>
    ExportFile = 4,

    /// <summary>Export a set of files as one production package, with a manifest.</summary>
    BuildPackage = 5,

    /// <summary>Select a manufacturing profile to validate against.</summary>
    SelectProfile = 6,

    /// <summary>Place the model on a build platform and check it fits.</summary>
    CheckBuildFit = 7
}

/// <summary>One step of an export plan.</summary>
public sealed record ExportPlanStep
{
    public int Order { get; }
    public ExportPlanOperation Operation { get; }
    public string Description { get; }

    /// <summary>The format this step names, resolved to a catalogue id.</summary>
    public string? FormatId { get; }

    public ExportScope? Scope { get; }
    public MeshDensityPreset? Density { get; }
    public string? ProfileId { get; }
    public IReadOnlyList<string> TargetObjectIds { get; }

    /// <summary>The file a step will write, when the step writes one. Resolved by the applier, never supplied by the model.</summary>
    public string? OutputFileName { get; }

    public ExportPlanStep(
        int order,
        ExportPlanOperation operation,
        string description,
        string? formatId = null,
        ExportScope? scope = null,
        MeshDensityPreset? density = null,
        string? profileId = null,
        IEnumerable<string>? targetObjectIds = null,
        string? outputFileName = null)
    {
        if (!Enum.IsDefined(typeof(ExportPlanOperation), operation))
            throw new DomainValidationException("The export plan operation is not one this build supports.", nameof(operation));

        if (order < 0 || order > 64)
            throw new DomainValidationException("An export plan step's order is within [0, 64].", nameof(order));

        if (formatId is not null && ExportFormats.ById(formatId) is null)
            throw new DomainValidationException(
                $"The export plan names the format '{formatId}', which this build does not know. A plan may only reference formats that exist.",
                nameof(formatId));

        Order = order;
        Operation = operation;
        Description = (description is null || string.IsNullOrWhiteSpace(description)) ? operation.ToString() : description.Trim();
        FormatId = formatId;
        Scope = scope;
        Density = density;
        ProfileId = profileId;
        TargetObjectIds = Array.AsReadOnly((targetObjectIds ?? Array.Empty<string>()).ToArray());

        // A file name, not a path: the applier combines it with the directory the user chose. A model that supplied a path could write anywhere.
        OutputFileName = (outputFileName is null || string.IsNullOrWhiteSpace(outputFileName)) ? null : ValidateFileName(outputFileName);
    }

    /// <summary>
    /// Every reference in this step that does not resolve to a shipped catalogue entry.
    ///
    /// A plan is checked before it is shown, not after it is approved, so a proposal referencing a format that does not exist is reported rather
    /// than half-applied.
    /// </summary>
    public IReadOnlyList<string> UnresolvedReferences()
    {
        var unresolved = new List<string>();

        if (FormatId is not null && ExportFormats.ById(FormatId) is null)
            unresolved.Add($"format '{FormatId}'");

        return unresolved;
    }

    private static string ValidateFileName(string fileName)
    {
        var cleaned = fileName.Trim();

        if (cleaned.Contains('/') || cleaned.Contains('\\') || cleaned.Contains(':'))
            throw new DomainValidationException(
                "A plan step names a file, not a path. The folder is chosen by the user, so a plan cannot direct output anywhere.",
                nameof(fileName));

        if (cleaned.IndexOfAny(ExportRequest.InvalidFileNameCharacters) >= 0)
            throw new DomainValidationException(
                $"The file name '{cleaned}' contains a character Windows does not allow.", nameof(fileName));

        return cleaned;
    }
}

/// <summary>
/// What an AI assistant proposes to do about an export, before it does any of it.
///
/// <para><b>The approval contract.</b> A plan describes; it never executes. <see cref="ExportPlanApplier"/> is the only thing that acts on one, and it
/// acts only when a caller has explicitly approved. A plan that reaches a display without application is the normal case, not an error.</para>
///
/// <para><b>The refusal that travels with it.</b> An export proposal invites a claim about manufacturability. <see cref="ManufacturingRefusal"/> is on
/// every plan so no screen can present one as an approval.</para>
/// </summary>
public sealed record ExportPlan
{
    public const int MaximumSteps = 24;

    public const string ManufacturingRefusal =
        "A proposed export is not a manufacturing approval. This plan describes files to write and checks to run; it does not certify that a " +
        "design can be cast, printed, set or worn, and its recommendations are not verified process specifications.";

    public string Id { get; }

    /// <summary>The user's request, kept verbatim so the plan can be judged against what was asked.</summary>
    public string Request { get; }

    public string Summary { get; }
    public IReadOnlyList<ExportPlanStep> Steps { get; }

    /// <summary>Warnings shown before approval: format limitations, unevaluated checks, missing profile limits.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Operations the plan asked for that this build does not implement. Empty for every plan the assistant produces.</summary>
    public IReadOnlyList<ExportPlanOperation> Unimplemented { get; }

    private ExportPlan(
        string id,
        string request,
        string summary,
        IReadOnlyList<ExportPlanStep> steps,
        IReadOnlyList<string> warnings,
        IReadOnlyList<ExportPlanOperation> unimplemented)
    {
        Id = id;
        Request = request;
        Summary = summary;
        Steps = steps;
        Warnings = warnings;
        Unimplemented = unimplemented;
    }

    public static ExportPlan Create(
        string id,
        string request,
        string summary,
        IEnumerable<ExportPlanStep>? steps = null,
        IEnumerable<string>? warnings = null,
        IEnumerable<ExportPlanOperation>? unimplemented = null)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("An export plan needs an id.", nameof(id));

        var cleanSteps = (steps ?? Array.Empty<ExportPlanStep>()).Where(step => step is not null).ToArray();

        if (cleanSteps.Length > MaximumSteps)
            throw new DomainValidationException(
                $"An export plan holds at most {MaximumSteps} steps. Ask for a smaller change, or approve this one and adjust it.",
                nameof(steps));

        return new ExportPlan(
            id.Trim(),
            (request is null || string.IsNullOrWhiteSpace(request)) ? string.Empty : request.Trim(),
            (summary is null || string.IsNullOrWhiteSpace(summary)) ? "No change proposed." : summary.Trim(),
            Array.AsReadOnly(cleanSteps),
            Array.AsReadOnly((warnings ?? Array.Empty<string>()).ToArray()),
            Array.AsReadOnly((unimplemented ?? Array.Empty<ExportPlanOperation>()).ToArray()));
    }

    /// <summary>Whether the plan does anything.</summary>
    public bool HasWork => Steps.Count > 0;

    /// <summary>Whether every reference in the plan resolves to something that exists.</summary>
    public bool IsResolvable => Steps.Count > 0 && Steps.All(step => step.UnresolvedReferences().Count == 0);

    /// <summary>Every object the plan touches, so a user can see what it would affect.</summary>
    public IReadOnlyList<string> AffectedObjectIds =>
        Steps.SelectMany(step => step.TargetObjectIds).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>The formats the plan would write, which is what a summary line should name.</summary>
    public IReadOnlyList<string> Formats =>
        Steps.Where(step => step.FormatId is not null)
             .Select(step => step.FormatId!)
             .Distinct(StringComparer.Ordinal)
             .ToArray();

    public string RequiredRefusal => ManufacturingRefusal;

    /// <summary>Whether the plan would produce a file a user could edit afterwards, or only meshes. A question worth surfacing.</summary>
    public bool ProducesOnlyMeshes =>
        Steps.Any(step => step.Operation is ExportPlanOperation.ExportFile or ExportPlanOperation.BuildPackage) &&
        Formats.Count > 0 &&
        Formats.All(formatId => ExportFormats.ById(formatId)?.IsEditableModel == false);
}

/// <summary>What applying a plan produced.</summary>
public sealed record ExportPlanOutcome
{
    public string PlanId { get; }

    /// <summary>What each step did, in order, in the user's words.</summary>
    public IReadOnlyList<string> Applied { get; }

    /// <summary>Steps that did not run, and why. A plan can be partially applied; it is never reported as fully applied when it is not.</summary>
    public IReadOnlyList<string> Refusals { get; }

    /// <summary>Every file actually written, each read back from disk.</summary>
    public IReadOnlyList<ExportedFile> Files { get; }

    /// <summary>The validation report, when the plan asked for one.</summary>
    public ManufacturingValidationReport? Validation { get; }

    /// <summary>The package manifest, when the plan built one.</summary>
    public ProductionPackage? Package { get; }

    public ExportPlanOutcome(
        string planId,
        IEnumerable<string>? applied = null,
        IEnumerable<string>? refusals = null,
        IEnumerable<ExportedFile>? files = null,
        ManufacturingValidationReport? validation = null,
        ProductionPackage? package = null)
    {
        PlanId = planId ?? string.Empty;
        Applied = Array.AsReadOnly((applied ?? Array.Empty<string>()).ToArray());
        Refusals = Array.AsReadOnly((refusals ?? Array.Empty<string>()).ToArray());
        Files = Array.AsReadOnly((files ?? Array.Empty<ExportedFile>()).ToArray());
        Validation = validation;
        Package = package;
    }

    public bool Succeeded => Refusals.Count == 0 && Applied.Count > 0;

    /// <summary>Whether the plan ran some steps and refused others.</summary>
    public bool IsPartial => Applied.Count > 0 && Refusals.Count > 0;

    public static ExportPlanOutcome Refused(string planId, string reason) =>
        new(planId, refusals: new[] { reason });
}
