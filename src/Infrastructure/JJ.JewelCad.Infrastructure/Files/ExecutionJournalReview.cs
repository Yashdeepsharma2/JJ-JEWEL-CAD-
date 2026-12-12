using System.Text.Json;
using JJ.JewelCad.Application.Execution;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record ExecutionHistoryReview(string PlanId, int EventCount, PlanExecutionState? RecordedState,
    int CompletedSteps, int TotalSteps, DateTimeOffset ReservedAt, DateTimeOffset? LastObservedAt)
{
    // A recorded success is not trusted CAD verification, nor permission to resume or mutate.
    public bool RequiresReconciliation => RecordedState is not PlanExecutionState.Succeeded;
    public string Notice => "Local journal metadata only; not authenticated geometry evidence. Never resume/retry from this report. Reconcile against the host and prepare a fresh reviewed plan.";
}

/// <summary>Bounded read-only review for existing attempt files; never removes markers or restores CAD.</summary>
public static class ExecutionJournalReview
{
    public static ExecutionHistoryReview Read(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        const int maximumBytes = 2 * 1024 * 1024 + 16384;
        using var buffer = new MemoryStream();
        var block = new byte[8192];
        int count;
        while ((count = input.Read(block, 0, block.Length)) != 0)
        {
            if (buffer.Length + count > maximumBytes) throw new InvalidDataException("Execution history exceeds read budget.");
            buffer.Write(block, 0, count);
        }
        var bytes = buffer.ToArray();
        if (bytes.Length == 0 || bytes[^1] != 10) throw new InvalidDataException("Truncated history: reconcile manually; no replay.");
        var lines = System.Text.Encoding.UTF8.GetString(bytes).Split('\n');
        if (lines.Length > 2008) throw new InvalidDataException("Execution history exceeds event budget.");
        using var header = Parse(lines[0]);
        var root = header.RootElement;
        RequireKeys(root, new[] { "schemaVersion", "planId", "documentId", "expectedRevision", "approvalSha256", "planSha256", "reservedAt", "authoring", "notice" });
        var plan = root.GetProperty("planId").GetString();
        if (root.GetProperty("schemaVersion").GetInt32() != 1 || string.IsNullOrWhiteSpace(plan) || plan.Length > 160)
            throw new InvalidDataException("Unsupported history identity/schema.");
        var reserved = root.GetProperty("reservedAt").GetDateTimeOffset();
        DateTimeOffset? observed = null;
        PlanExecutionState? state = null;
        var completed = 0; var total = 0; var events = 0;
        for (var index = 1; index < lines.Length - 1; index++)
        {
            using var item = Parse(lines[index]);
            var p = item.RootElement;
            RequireKeys(p, new[] { "SchemaVersion", "PlanId", "State", "StepId", "CompletedSteps", "TotalSteps", "DocumentRevision", "ObservedAt", "Notice" });
            var next = p.GetProperty("State").GetInt32();
            var done = p.GetProperty("CompletedSteps").GetInt32();
            var size = p.GetProperty("TotalSteps").GetInt32();
            var time = p.GetProperty("ObservedAt").GetDateTimeOffset();
            if (p.GetProperty("SchemaVersion").GetInt32() != 1 || p.GetProperty("PlanId").GetString() != plan ||
                time < reserved || (observed.HasValue && time < observed.Value) ||
                !Enum.IsDefined(typeof(PlanExecutionState), next) || done < completed || size is < 1 or > 500 || done > size ||
                (events > 0 && total != size) ||
                ((state is PlanExecutionState.Succeeded or PlanExecutionState.Failed or PlanExecutionState.Cancelled or PlanExecutionState.OutcomeUnknown) &&
                 (PlanExecutionState)next != state && (PlanExecutionState)next != PlanExecutionState.OutcomeUnknown))
                throw new InvalidDataException("Inconsistent execution history; manual reconciliation required.");
            state = (PlanExecutionState)next;
            if (state == PlanExecutionState.Succeeded && done != size) throw new InvalidDataException("Incomplete steps labelled success.");
            completed = done; total = size; observed = time; events++;
        }
        return new ExecutionHistoryReview(plan, events, state, completed, total, reserved, observed);
    }

    private static void RequireKeys(JsonElement value, string[] allowed)
    {
        foreach (var property in value.EnumerateObject())
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Unknown execution history field; reconcile against the current host.");
    }

    private static JsonDocument Parse(string line)
    {
        if (line.Length is < 2 or > 16384) throw new InvalidDataException("Invalid history record size.");
        var document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 8 });
        if (document.RootElement.ValueKind != JsonValueKind.Object || document.RootElement.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != document.RootElement.EnumerateObject().Count())
        { document.Dispose(); throw new InvalidDataException("Ambiguous history record."); }
        return document;
    }
}
