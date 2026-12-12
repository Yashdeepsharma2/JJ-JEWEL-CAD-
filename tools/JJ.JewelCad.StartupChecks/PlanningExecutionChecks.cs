using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Execution;
using JJ.JewelCad.Application.Planning;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Files;

internal static class PlanningExecutionChecks
{
    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "jj-plan-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var guard = new FilePlanExecutionGuard(root); var geometry = new Geometry();
            var linkedTarget = Path.Combine(root, "linked-target"); Directory.CreateDirectory(linkedTarget);
            var linkedRoot = Path.Combine(root, "observed-link");
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    var start = new System.Diagnostics.ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    foreach (var argument in new[] { "/c", "mklink", "/J", linkedRoot, linkedTarget }) start.ArgumentList.Add(argument);
                    using var process = System.Diagnostics.Process.Start(start) ?? throw new IOException("Cannot create isolated junction fixture.");
                    if (!process.WaitForExit(5000)) { process.Kill(true); throw new IOException("Junction fixture timeout."); }
                    if (process.ExitCode != 0) throw new IOException("Isolated junction fixture creation failed.");
                }
                else Directory.CreateSymbolicLink(linkedRoot, linkedTarget);
                Refuse(() =>
                {
                    using var unexpectedLease = new FilePlanExecutionGuard(Path.Combine(linkedRoot, "journal")).Acquire(
                        new DesignPlan("linked-attempt", "linked-doc", "r1", "fixture", new[] { new DesignPlanStep("a", GeometryOperation.CreatePoint(0, 0, 0)) }), "fixture-approval");
                });
                if (Directory.Exists(Path.Combine(linkedTarget, "journal"))) throw new IOException("Linked journal ancestor was followed before refusal.");
            }
            finally { if (Directory.Exists(linkedRoot)) Directory.Delete(linkedRoot); }

            var service = new DesignPlanService(geometry, new DesignPlanValidationService(), new Audit(), guard);
            DesignPlan Plan(string id, string doc = "doc-a") => new(id, doc, "revision-0", "synthetic-actor", new[] {
                new DesignPlanStep("second", GeometryOperation.CreateSphere(1, 2, 3, 1), new[] { "first" }),
                new DesignPlanStep("first", GeometryOperation.CreatePoint(1, 2, 3)) });
            var plan = Plan("success"); var progress = new ProgressCapture();
            var result = await service.ExecuteApprovedAsync(plan, "fixture-approval", "revision-0", CancellationToken.None, progress);
            if (result.Count != 2 || geometry.Calls != 2 || progress.Rows.Last().State != PlanExecutionState.Succeeded ||
                progress.Rows.First(p => p.State == PlanExecutionState.Running).StepId != "first") throw new Exception("Dependency execution/progress failed.");
            await RefuseAsync(() => service.ExecuteApprovedAsync(plan, "different-approval", "revision-0", CancellationToken.None));
            var recreated = new DesignPlanService(geometry, new DesignPlanValidationService(), new Audit(), new FilePlanExecutionGuard(root));
            await RefuseAsync(() => recreated.ExecuteApprovedAsync(plan, "after-restart", "revision-0", CancellationToken.None));
            var originalHash = FilePlanExecutionGuard.Fingerprint(plan);
            var edited = DesignPlanRevision.Replace(plan, plan.Steps.Reverse(), "revision-0");
            if (edited.PlanId == plan.PlanId || FilePlanExecutionGuard.Fingerprint(edited) == originalHash) throw new Exception("Edited plan reused consumed identity.");
            Refuse(() => DesignPlanRevision.Replace(plan, plan.Steps, "stale"));
            var cycle = new DesignPlan("cycle", "doc-cycle", "revision-0", "actor", new[] { new DesignPlanStep("a", GeometryOperation.CreatePoint(0, 0, 0), new[] { "b" }), new DesignPlanStep("b", GeometryOperation.CreatePoint(1, 0, 0), new[] { "a" }) });
            await RefuseAsync(() => service.ExecuteApprovedAsync(cycle, "fixture", "revision-0", CancellationToken.None));
            var control = new PlanExecutionControl(); control.RequestPause(); var pausedProgress = new ProgressCapture();
            var before = geometry.Calls; var paused = service.ExecuteApprovedAsync(Plan("paused", "doc-pause"), "fixture", "revision-0", CancellationToken.None, pausedProgress, control);
            await pausedProgress.Paused.Task.WaitAsync(TimeSpan.FromSeconds(3));
            if (geometry.Calls != before) throw new Exception("Pause dispatched a step.");
            control.Resume(); await paused;
            var blocking = new Geometry { Block = true }; var busyService = new DesignPlanService(blocking, new DesignPlanValidationService(), new Audit(), guard);
            using var cancel = new CancellationTokenSource(); var cancelProgress = new ProgressCapture();
            var pending = busyService.ExecuteApprovedAsync(Plan("inflight", "doc-busy"), "fixture", "revision-0", cancel.Token, cancelProgress);
            await blocking.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await RefuseAsync(() => recreated.ExecuteApprovedAsync(Plan("concurrent", "doc-busy"), "fixture", "revision-0", CancellationToken.None));
            cancel.Cancel(); await RefuseAsync(() => pending);
            if (cancelProgress.Rows.Last().State != PlanExecutionState.OutcomeUnknown || blocking.Calls != 1) throw new Exception("In-flight cancellation falsely certified no mutation.");
            var failed = new Geometry { Fail = true }; var failedService = new DesignPlanService(failed, new DesignPlanValidationService(), new Audit(), guard);
            var failedResult = await failedService.ExecuteApprovedAsync(Plan("failed", "doc-failed"), "fixture", "revision-0", CancellationToken.None);
            if (failedResult.Count != 1 || failed.Calls != 1) throw new Exception("Dependency failure scheduled later steps.");
            var malformed = new Geometry { StaleRevision = true }; var malformedService = new DesignPlanService(malformed, new DesignPlanValidationService(), new Audit(), guard);
            await RefuseAsync(() => malformedService.ExecuteApprovedAsync(Plan("badrevision", "doc-bad"), "fixture", "revision-0", CancellationToken.None));
            foreach (var kind in new[] { "RunScript", "eval", "Process.Start", "DeleteAll", "System.Reflection", "RhinoApp.RunScript" })
                Refuse(() => AiPlanJson.Parse("{\"steps\":[{\"stepId\":\"x\",\"kind\":\"" + kind + "\",\"x\":0,\"y\":0,\"z\":0,\"dependsOn\":[]}]}"));
            Refuse(() => AiPlanJson.Parse("{\"steps\":[{\"stepId\":\"x\",\"kind\":\"CreatePoint\",\"x\":0,\"y\":0,\"z\":0,\"dependsOn\":[],\"script\":\"open('private').read()\"}]}"));
            Refuse(() => TypedPlanToolCatalogue.Require(GeometryOperation.CreateLine(0, 0, 0, 1, 0, 0), 1, true));
            Refuse(() => TypedPlanToolCatalogue.Require(GeometryOperation.CreatePoint(0, 0, 0), 2, false));
            var band = new RingBandParameters(Length.From(18, LengthUnit.Millimeters), Length.From(3, LengthUnit.Millimeters), Length.From(1.5, LengthUnit.Millimeters), new JewelleryProfileDefinition("fixture", JewelleryProfileKind.Oval));
            var ring = RingConstructionPlanner.Review(band, ModellingPrecision.DefaultFor(LengthUnit.Millimeters), "synthetic measured fixture, not customer evidence", true, false, false);
            if (ring.Blockers.Count != 0 || ring.Stages.Count != 3 || RingConstructionPlanner.Review(band, ModellingPrecision.DefaultFor(LengthUnit.Millimeters), "fixture", false, true, true).Blockers.Count != 3)
                throw new Exception("Ring stage/unknown/mesh/head strategy gates failed.");
            if (Directory.GetFiles(root, "attempt-*.jsonl").Length < 5) throw new Exception("Durable execution markers absent.");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("Synthetic planning/scheduler/replay/pause/cancel/schema/ring-review checks passed; no actual Rhino mutation or script sandbox claimed.");
    }
    private static void Refuse(Action action)
    {
        try { action(); } catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException or InvalidOperationException) { return; }
        throw new Exception("Unsafe planning fixture accepted.");
    }
    private static async Task RefuseAsync(Func<Task> action)
    {
        try { await action(); } catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException or InvalidOperationException or OperationCanceledException) { return; }
        throw new Exception("Unsafe scheduling fixture accepted.");
    }
    private sealed class Geometry : IGeometryOperationService
    {
        public bool Block { get; init; } public bool Fail { get; init; } public bool StaleRevision { get; init; }
        public int Calls { get; private set; }
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ServiceResult<string>> ExecuteAsync(GeometryOperation operation, string expectedDocumentId, string expectedDocumentRevision, string approvalId, CancellationToken token)
        {
            Calls++; Entered.TrySetResult(true);
            if (Block) await new TaskCompletionSource<bool>().Task.WaitAsync(token);
            if (Fail) return ServiceResult<string>.Failure(new ServiceError("fixture.failed", "Synthetic refusal."));
            return ServiceResult<string>.Success(StaleRevision ? expectedDocumentRevision : expectedDocumentRevision + "+");
        }
    }
    private sealed class Audit : IAuditLog
    {
        public Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken) { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
    }
    private sealed class ProgressCapture : IProgress<PlanExecutionProgress>
    {
        public List<PlanExecutionProgress> Rows { get; } = new();
        public TaskCompletionSource<bool> Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Report(PlanExecutionProgress value) { Rows.Add(value); if (value.State == PlanExecutionState.Paused) Paused.TrySetResult(true); }
    }
}
