using JJ.JewelCad.Domain;
namespace JJ.JewelCad.Application.Cad;

public enum NativePatternKind { Linear, Circular }
public sealed record NativePatternParameters(NativePatternKind Kind, int Copies, double PitchOrRadiusMm,
    double CentreXmm, double CentreYmm, double CentreZmm, double StartAngleDegrees)
{
    public void Validate()
    {
        if (!Enum.IsDefined(typeof(NativePatternKind), Kind) || Copies < 1 || Copies > 200)
            throw new DomainValidationException("Choose a supported pattern with 1–200 new copies.");
        if (Kind == NativePatternKind.Linear && (CentreXmm != 0 || CentreYmm != 0 || CentreZmm != 0 || StartAngleDegrees != 0))
            throw new DomainValidationException("Linear mode is +X relative to the retained source; circle centre/angle must be zero rather than silently ignored.");
        var numbers = new[] { PitchOrRadiusMm, CentreXmm, CentreYmm, CentreZmm, StartAngleDegrees };
        if (numbers.Any(v => double.IsNaN(v) || double.IsInfinity(v)) || PitchOrRadiusMm <= 0 || PitchOrRadiusMm > 500 ||
            Math.Abs(CentreXmm) > 1000 || Math.Abs(CentreYmm) > 1000 || Math.Abs(CentreZmm) > 1000 || Math.Abs(StartAngleDegrees) > 360)
            throw new DomainValidationException("Pattern requires finite pitch/radius (0,500], centre ±1000 mm, angle ±360 degrees.");
    }
}
public sealed class NativeMutationApproval
{
    public NativeMutationApproval(string documentId, string revision, string token, DateTimeOffset deadline)
    {
        if ((documentId is null || string.IsNullOrWhiteSpace(documentId)) || documentId.Length > 100 || string.IsNullOrWhiteSpace(revision) || revision.Length > 256 ||
            token is null || token.Length != 64 || !token.All(Uri.IsHexDigit) || deadline <= DateTimeOffset.UtcNow || deadline > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new DomainValidationException("Mutation requires document/revision, one-time 64-hex approval and a deadline within five minutes.");
        DocumentId = documentId; Revision = revision; Token = token; Deadline = deadline;
    }
    public string DocumentId { get; }
    public string Revision { get; }
    public string Token { get; }
    public DateTimeOffset Deadline { get; }
}
