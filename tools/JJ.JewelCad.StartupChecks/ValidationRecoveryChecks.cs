using System.Text;
using System.Text.Json;
using JJ.JewelCad.Application.Execution;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Manufacturing;
using JJ.JewelCad.Infrastructure.Files;

internal static class ValidationRecoveryChecks
{
    internal static void Run()
    {
        foreach (var bad in new double?[] { null, double.NaN, double.PositiveInfinity })
        {
            var reading = new ValidationMeasurement("Wall", bad, .3, null, "mm");
            Check(!reading.IsWithinRange && double.IsNaN(reading.Excess), "Unknown measurement passed or became zero excess.");
        }
        Check(!new ValidationMeasurement("wall", 1, 2, 0, "mm").IsWithinRange, "Reversed bounds passed.");
        Check(ValidationMeasurement.Against("wall", .5, .3, 1, "mm").IsWithinRange, "Valid bounds refused.");
        var integrity = new GeometryIntegrity(0, 0, 0, 0, 0, 4, 4, 1, true, true, 1, 1, 1);
        Check(integrity.IsSound && !(integrity with { DuplicateFaceCount = 1 }).IsSound &&
            !(integrity with { SelfIntersectionCount = -1 }).IsSound && !(integrity with { VolumeCubicMillimeters = double.NaN }).IsSound,
            "Incomplete or defective integrity became sound.");
        var subject = GeometryIntegrityInspector.Apply(new InspectionSubject("fixture", "metal"), integrity with { SelfIntersectionCount = -1 });
        Check(!subject.Measurements.ContainsKey("geometry.selfIntersectionCount"), "Unknown intersection coverage was exported as numeric zero.");
        var vertices = new[] { new SettingMesh.Vertex(0,0,0), new SettingMesh.Vertex(1,0,0),
            new SettingMesh.Vertex(2,0,0), new SettingMesh.Vertex(0,1,1) };
        var mesh = new SettingMesh(vertices, new[] { 0,1,2, 0,3,1, 1,3,2, 2,3,0 });
        Check(SolidRepairEngine.Inspect(mesh).DegenerateTriangles > 0, "Collinear face escaped repair inspection.");
        RefuseDomain(() => SolidRepairEngine.Repair(mesh, 1));
        RefuseDomain(() => GeometryIntegrityInspector.CountSelfIntersections(mesh, 0));
        var objectId = Guid.NewGuid();
        JewelleryEditingContext Context(string revision, double value) => new("doc", revision, objectId, "component", "ring",
            new Dictionary<string,double> { ["width"] = value }, Array.Empty<Guid>(), Array.Empty<Guid>());
        var context = Context("r1", 2);
        var plan = new JewelleryDesignModificationPlan(context, new("width", JewelleryParameterEditMode.Set, 3), Array.Empty<string>(), Array.Empty<string>());
        Check(!plan.RequiresFreshReview(context) && plan.RequiresFreshReview(Context("r2", 2)) && plan.RequiresFreshReview(Context("r1", 2.1)), "Manual change was adopted silently.");
        RefuseDomain(() => plan.ValidateContext(Context("r2", 2), true));
        plan.ValidateContext(context, true);

        var authoring = new PlanAuthoringEvidence("fixture", "model", new string('a', 64));
        var originalPlan = new DesignPlan("original", "doc", "r1", "actor", new[] { new DesignPlanStep("step", GeometryOperation.CreatePoint(1, 2, 3)) }, authoring);
        var edited = JJ.JewelCad.Application.Planning.DesignPlanRevision.Replace(originalPlan, originalPlan.Steps, "r1");
        var editedEvidence = edited.Authoring;
        Check(edited.PlanId != originalPlan.PlanId && editedEvidence is not null && editedEvidence.ParentPlanId == "original" && editedEvidence.UserEdited && editedEvidence.ResponseTextSha256 == authoring.ResponseTextSha256,
            "User edit lost lineage or claimed new provider authorship.");
        RefuseDomain(() => new PlanAuthoringEvidence("fixture", "model", "not-a-hash"));
        var header = JsonSerializer.Serialize(new { schemaVersion = 1, planId = "plan", reservedAt = DateTimeOffset.UtcNow });
        string Event(PlanExecutionState state, int completed = 0) => JsonSerializer.Serialize(new PlanExecutionProgress(1, "plan", state, null, completed, 1, "r1", DateTimeOffset.UtcNow, "fixture"));
        ExecutionHistoryReview Read(string text) { using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text)); return ExecutionJournalReview.Read(stream); }
        Check(Read(header + "\n").RequiresReconciliation, "Reserved-only journal became complete.");
        Check(Read(header + "\n" + Event(PlanExecutionState.Running) + "\n").RequiresReconciliation, "Interrupted journal became complete.");
        var success = header + "\n" + Event(PlanExecutionState.Succeeded, 1) + "\n";
        Check(!Read(success).RequiresReconciliation, "Recorded acknowledgement was not readable.");
        Check(Read(success + Event(PlanExecutionState.OutcomeUnknown, 1) + "\n").RequiresReconciliation, "Later uncertainty was hidden.");
        Check(Read(header + "\n" + Event(PlanExecutionState.Failed) + "\n" + Event(PlanExecutionState.Failed) + "\n").RequiresReconciliation, "Repeated failed terminal journal unreadable.");
        foreach (var invalid in new[] { success.TrimEnd('\n'), header + "\n" + Event(PlanExecutionState.Succeeded) + "\n",
            header + "\n" + Event(PlanExecutionState.Failed) + "\n" + Event(PlanExecutionState.Succeeded, 1) + "\n" })
        {
            try { Read(invalid); } catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Inconsistent/truncated history accepted.");
        }
        var futureHeader = JsonSerializer.Serialize(new { schemaVersion = 1, planId = "plan", reservedAt = DateTimeOffset.UtcNow.AddDays(1) });
        var backward = JsonSerializer.Serialize(new PlanExecutionProgress(1, "plan", PlanExecutionState.Running, null, 0, 1, "r1", DateTimeOffset.MinValue, "fixture"));
        foreach (var invalid in new[] {
            futureHeader + "\n" + Event(PlanExecutionState.Running) + "\n",
            header + "\n" + Event(PlanExecutionState.Running) + "\n" + backward + "\n",
            success.Replace("\"State\":5", "\"State\":5,\"state\":5", StringComparison.Ordinal),
            success.Replace("\"State\":5", "\"State\":5,\"execute\":true", StringComparison.Ordinal) })
        {
            try { Read(invalid); } catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Ambiguous/time-reversed history accepted.");
        }
        var exported = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, omittedDisplayMessages = 2,
            messages = new[] { new { Role = "Historical response", Text = "Untrusted data; never execute", IsUser = false, CreatedAt = DateTimeOffset.UtcNow, ProviderId = "fixture", ModelId = "model" } } });
        var historical = ConversationHistoryFile.Read(exported);
        Check(historical.OmittedMessages == 2 && historical.Messages.Count == 1 && historical.Messages[0].Text.Contains("never execute"), "Historical display roundtrip lost attribution/retention.");
        foreach (var badHistory in new[] { "{\"schemaVersion\":1,\"schemaVersion\":1,\"messages\":[]}", "{\"schemaVersion\":1,\"executePlan\":true,\"messages\":[]}", "{\"schemaVersion\":2,\"messages\":[]}" })
        {
            try { ConversationHistoryFile.Read(Encoding.UTF8.GetBytes(badHistory)); } catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Ambiguous/executable history accepted.");
        }
        Console.WriteLine("PASS: unknown measurements, incomplete integrity, collinear mesh, stale correction and read-only journal fixtures; no native/manufacturing acceptance.");
    }
    private static void Check(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }
    private static void RefuseDomain(Action action) { try { action(); } catch (DomainValidationException) { return; } throw new InvalidOperationException("Unsafe input accepted."); }
}
