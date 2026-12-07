using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;

namespace JJ.JewelCad.Application.Cad;

/// <summary>Closed approved native composite request. No scripts, paths, arbitrary object IDs or generic commands.</summary>
public sealed class NativeRingAssemblyCommand
{
    public NativeRingAssemblyCommand(string documentId, string revision, string approvalId,
        DateTimeOffset deadline, JewelleryDesignSpecification specification, ProngLayout layout,
        bool assumptionsApproved, JewelleryEditTarget? editTarget = null, IReadOnlyList<NativeAssemblySupport>? supports = null)
    {
        if ((documentId is null || string.IsNullOrWhiteSpace(documentId)) || documentId.Length > 100 ||
            (revision is null || string.IsNullOrWhiteSpace(revision)) || revision.Length > 100 ||
            approvalId is null || approvalId.Length != 64 || !approvalId.All(Uri.IsHexDigit))
            throw new DomainValidationException("Assembly requires document/revision and a 64-hex one-time approval.");
        if (deadline <= DateTimeOffset.UtcNow || deadline > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new DomainValidationException("Assembly approval has expired or exceeds five minutes.");
        if (specification is null) throw new ArgumentNullException(nameof(specification));
        _ = JewellerySpecificationCompiler.Compile(specification, assumptionsApproved);
        if (!Enum.IsDefined(typeof(ProngLayout), layout) ||
            (layout == ProngLayout.SixSidePairs && specification.ProngCount != 6))
            throw new DomainValidationException("Unsupported assembly prong layout/count.");
        if (editTarget.HasValue && !Enum.IsDefined(typeof(JewelleryEditTarget), editTarget.Value))
            throw new DomainValidationException("Unknown scoped edit target.");
        var supplied = supports?.ToArray() ?? Array.Empty<NativeAssemblySupport>();
        if (supplied.Length > 8 || supplied.Any(s => s is null)) throw new DomainValidationException("At most eight explicit supports are accepted.");
        foreach (var support in supplied) support.Validate();
        Supports = Array.AsReadOnly(supplied);
        DocumentId = documentId; Revision = revision; ApprovalId = approvalId; Deadline = deadline;
        Specification = specification; Layout = layout; AssumptionsApproved = assumptionsApproved; EditTarget = editTarget;
    }
    public IReadOnlyList<NativeAssemblySupport> Supports { get; }
    public string DocumentId { get; }
    public string Revision { get; }
    public string ApprovalId { get; }
    public DateTimeOffset Deadline { get; }
    public JewelleryDesignSpecification Specification { get; }
    public ProngLayout Layout { get; }
    public bool AssumptionsApproved { get; }
    public JewelleryEditTarget? EditTarget { get; }
}
