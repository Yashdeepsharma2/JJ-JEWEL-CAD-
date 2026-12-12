using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using JJ.JewelCad.Application.Execution;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Infrastructure.Files;

/// <summary>Per-user local replay guard/journal, not server authorization, distributed locking or an OS sandbox.</summary>
public sealed class FilePlanExecutionGuard : IPlanExecutionGuard
{
    private readonly string _root;
    public FilePlanExecutionGuard(string root) => _root = Path.GetFullPath(root);
    public IPlanExecutionLease Acquire(DesignPlan plan, string approvalId)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (string.IsNullOrWhiteSpace(approvalId) || approvalId.Length > 160 || approvalId.Any(char.IsControl)) throw new DomainValidationException("Bounded approval identity required.");
        RejectLinkedAncestors(_root);
        Directory.CreateDirectory(_root);
        RejectLinkedAncestors(_root);
        if (Directory.EnumerateFiles(_root).Take(4097).Count() > 4096) throw new IOException("Execution journal capacity reached. Reconcile/archive history explicitly; no marker eviction/retry.");
        FileStream documentLock;
        try
        {
            var lockPath = Path.Combine(_root, "document-" + Hash(plan.DocumentId) + ".lock");
            if (new FileInfo(lockPath).LinkTarget is not null || (File.Exists(lockPath) && (File.GetAttributes(lockPath) & FileAttributes.ReparsePoint) != 0)) throw new IOException("Linked execution lock refused.");
            documentLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) { throw new InvalidOperationException("Document execution lock unavailable; no request queued or submitted."); }
        try
        {
            // Identity marker never removed by normal completion or cancellation. New approval cannot replay same plan ID.
            var path = Path.Combine(_root, "attempt-" + Hash(plan.DocumentId + "\n" + plan.PlanId) + ".jsonl");
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            try
            {
                var header = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, planId = plan.PlanId, documentId = plan.DocumentId,
                    expectedRevision = plan.DocumentRevision, approvalSha256 = Hash(approvalId), planSha256 = Fingerprint(plan),
                    reservedAt = DateTimeOffset.UtcNow, authoring = plan.Authoring, notice = "Attempt consumed before dispatch. Truncated or nonterminal history requires manual reconciliation; NEVER auto-resume/retry after restart. Local metadata is not trusted execution authority." });
                stream.Write(header); stream.WriteByte(10); stream.Flush(true);
                return new Lease(documentLock, stream, plan.PlanId);
            }
            catch { stream.Dispose(); throw; }
        }
        catch { documentLock.Dispose(); throw; }
    }
    public static string Fingerprint(DesignPlan plan)
    {
        var builder = new StringBuilder();
        void Part(string value) => builder.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
        Part(plan.PlanId); Part(plan.DocumentId); Part(plan.DocumentRevision);
        Part(plan.Authoring is null ? "unknown authoring" : "recorded authoring");
        if (plan.Authoring is not null)
        {
            Part(plan.Authoring.ProviderId); Part(plan.Authoring.ModelId); Part(plan.Authoring.ResponseTextSha256);
            Part(plan.Authoring.ParentPlanId ?? string.Empty);
        }
        foreach (var step in plan.Steps)
        {
            Part(step.StepId); Part(step.Operation.Kind.ToString());
            foreach (var value in new[] { step.Operation.X, step.Operation.Y, step.Operation.Z, step.Operation.Radius, step.Operation.EndX, step.Operation.EndY, step.Operation.EndZ }) Part(value.ToString("R", CultureInfo.InvariantCulture));
            Part(step.DependsOn.Count.ToString(CultureInfo.InvariantCulture)); foreach (var dependency in step.DependsOn) Part(dependency);
        }
        return Hash(builder.ToString());
    }
    private static void RejectLinkedAncestors(string path)
    {
        for (DirectoryInfo? directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
            if (directory.LinkTarget is not null || (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0))
                throw new IOException("Execution journal directory/ancestor must not be a reparse point.");
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private sealed class Lease(FileStream documentLock, FileStream stream, string planId) : IPlanExecutionLease
    {
        private int _events;
        public void Record(PlanExecutionProgress progress)
        {
            if (progress.SchemaVersion != 1 || progress.PlanId != planId || !Enum.IsDefined(progress.State) || progress.TotalSteps is < 1 or > 500 ||
                progress.CompletedSteps < 0 || progress.CompletedSteps > progress.TotalSteps || progress.StepId is { Length: > 120 } ||
                string.IsNullOrWhiteSpace(progress.DocumentRevision) || progress.DocumentRevision.Length > 160 || progress.Notice.Length > 1000 || ++_events > 2005 || stream.Length > 2 * 1024 * 1024)
                throw new InvalidDataException("Execution journal event outside supported bounds; stop and reconcile.");
            var data = JsonSerializer.SerializeToUtf8Bytes(progress); stream.Write(data); stream.WriteByte(10); stream.Flush(true);
        }
        public void Dispose() { try { stream.Dispose(); } finally { documentLock.Dispose(); } }
    }
}
