using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_application_shutdown_pipeline_regression : LifecycleTestSceneTree
{
    private enum FailurePoint
    {
        None = 0,
        Quiesce,
        Runtime,
        Scene,
        Content,
        Barrier,
    }

    private sealed class FakeShutdownHooks : IApplicationShutdownHooks
    {
        private readonly FailurePoint _failurePoint;

        internal FakeShutdownHooks(FailurePoint failurePoint = FailurePoint.None)
        {
            _failurePoint = failurePoint;
        }

        internal List<string> Calls { get; } = new();
        internal bool ReleaseGatePasses { get; set; } = true;
        internal bool BarrierAuditPasses { get; set; } = true;
        internal bool ContentCalled { get; private set; }
        internal bool BarrierCalled { get; private set; }

        public ValueTask QuiesceAsync(ShutdownReport report)
        {
            Calls.Add("quiesce");
            ThrowIf(FailurePoint.Quiesce);
            return ValueTask.CompletedTask;
        }

        public ValueTask DrainRuntimeAsync(ShutdownReport report)
        {
            Calls.Add("runtime");
            ThrowIf(FailurePoint.Runtime);
            return ValueTask.CompletedTask;
        }

        public ValueTask DrainSceneAsync(ShutdownReport report)
        {
            Calls.Add("scene");
            ThrowIf(FailurePoint.Scene);
            return ValueTask.CompletedTask;
        }

        public bool CanReleaseProcessContent(ShutdownReport report, out string failure)
        {
            Calls.Add("release-gate");
            failure = ReleaseGatePasses ? string.Empty : "content borrowers are still active";
            return ReleaseGatePasses;
        }

        public ValueTask ReleaseContentAsync(ShutdownReport report)
        {
            Calls.Add("content");
            ContentCalled = true;
            ThrowIf(FailurePoint.Content);
            return ValueTask.CompletedTask;
        }

        public bool AuditBeforeFinalizerBarrier(ShutdownReport report, out string failure)
        {
            Calls.Add("barrier-audit");
            failure = BarrierAuditPasses ? string.Empty : "content owners are still active";
            return BarrierAuditPasses;
        }

        public void RunFinalizerBarrier(ShutdownReport report)
        {
            Calls.Add("barrier");
            BarrierCalled = true;
            ThrowIf(FailurePoint.Barrier);
        }

        private void ThrowIf(FailurePoint failurePoint)
        {
            if (_failurePoint == failurePoint)
                throw new InvalidOperationException($"{failurePoint} hook failed");
        }
    }

    private readonly TestHarness _test = new();

    public override async void _Initialize()
    {
        try
        {
            await RunAsync();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected shutdown pipeline regression exception: {exception}");
        }

        RequestTestExit(_test.Finish("Application shutdown pipeline regression"));
    }

    private async Task RunAsync()
    {
        await TestSuccessfulOrderAndPhases();
        await TestPreContentHookFailuresStillRunBarrier();
        await TestFalseReleaseGateKeepsContentOwners();
        await TestActiveAuditOwnerKeepsContentOwners();
        await TestContentReleaseFailureStillRunsBarrier();
        await TestFalseFinalizerAuditStillRunsBarrier();
        await TestCanonicalRootAuditStillRunsBarrier();
        await TestFinalizerBarrierFailureDoesNotClaimDrain();
    }

    private async Task TestSuccessfulOrderAndPhases()
    {
        var fake = new FakeShutdownHooks();
        var audit = new LifecycleAuditRegistry();
        ShutdownReport report = CreateReport("success");
        var pipeline = new ApplicationShutdownPipeline(fake, audit);

        ShutdownReport result = await pipeline.RunAsync(report);

        _test.True(ReferenceEquals(result, report), "pipeline returns the supplied report");
        _test.Eq(
            string.Join(",", fake.Calls),
            "quiesce,runtime,scene,release-gate,content,barrier-audit,barrier",
            "successful hooks run in shutdown order"
        );
        _test.True(fake.ContentCalled, "successful shutdown releases content");
        _test.True(fake.BarrierCalled, "successful shutdown runs finalizer barrier");
        _test.False(report.FinalizerBarrierSkipped, "successful barrier is not skipped");
        _test.Eq(report.FinalPhase, ApplicationShutdownPhase.QuitRequested, "success reaches quit");
        _test.Eq(report.EffectiveExitCode, 0, "successful shutdown preserves zero exit");
        _test.Eq(report.Failures.Count, 0, "successful shutdown records no failures");
        _test.Eq(
            string.Join(",", report.PhaseHistory),
            "Running,Quiescing,RuntimeDrained,SceneDrained,ContentReleased,FinalizersDrained,QuitRequested",
            "successful shutdown records only completed phases"
        );

        LifecycleAuditSnapshot snapshot = audit.CaptureSnapshot();
        _test.Eq(snapshot.ShutdownPhases.Count, 5, "successful hooks record five phase audits");
        _test.False(
            snapshot.ShutdownPhases.Any(phase => !string.IsNullOrEmpty(phase.Failure)),
            "successful phase audits contain no exceptions"
        );
    }

    private async Task TestPreContentHookFailuresStillRunBarrier()
    {
        await AssertPreContentHookFailure(
            FailurePoint.Quiesce,
            "quiesce",
            "quiesce failure"
        );
        await AssertPreContentHookFailure(
            FailurePoint.Runtime,
            "runtime-drain",
            "runtime failure"
        );
        await AssertPreContentHookFailure(
            FailurePoint.Scene,
            "scene-drain",
            "scene failure"
        );
    }

    private async Task AssertPreContentHookFailure(
        FailurePoint failurePoint,
        string failureStage,
        string label
    )
    {
        var fake = new FakeShutdownHooks(failurePoint);
        ShutdownReport report = await RunPipeline(fake, new LifecycleAuditRegistry(), label);

        _test.Eq(
            string.Join(",", fake.Calls),
            "quiesce,runtime,scene,release-gate,barrier-audit,barrier",
            $"{label} still attempts safe drains, keeps content and runs the barrier"
        );
        _test.False(fake.ContentCalled, $"{label} leaves content untouched");
        _test.False(
            report.PhaseHistory.Contains(ApplicationShutdownPhase.ContentReleased),
            $"{label} does not claim content release"
        );
        _test.True(
            report.Failures.Any(failure => failure.Stage == failureStage),
            $"{label} records the failing hook"
        );
        AssertBarrierRanWithFailure(fake, report, label);
    }

    private async Task TestFalseReleaseGateKeepsContentOwners()
    {
        var fake = new FakeShutdownHooks { ReleaseGatePasses = false };
        ShutdownReport report = await RunPipeline(
            fake,
            new LifecycleAuditRegistry(),
            "false release gate"
        );

        _test.False(fake.ContentCalled, "content owners remain while borrowers may be live");
        _test.Eq(
            string.Join(",", fake.Calls),
            "quiesce,runtime,scene,release-gate,barrier-audit,barrier",
            "false release gate skips content release only"
        );
        _test.True(
            report.Failures.Any(failure => failure.Stage == "content-release-gate"),
            "false release gate records its reason"
        );
        AssertBarrierRanWithFailure(fake, report, "false release gate");
    }

    private async Task TestActiveAuditOwnerKeepsContentOwners()
    {
        var fake = new FakeShutdownHooks();
        var audit = new LifecycleAuditRegistry();
        var owner = new object();
        audit.RegisterActive(LifecycleAuditActiveKind.Owner, "active-owner", "Session", owner);

        ShutdownReport report = await RunPipeline(fake, audit, "active audit owner");

        _test.False(fake.ContentCalled, "active audit owner blocks content release");
        _test.True(
            report.Failures.Any(failure => failure.Stage == "content-release-gate"),
            "active audit owner records release gate failure"
        );
        _test.True(
            report.Failures.Any(failure => failure.Stage == "finalizer-barrier-audit"),
            "active audit owner is reported again at the barrier"
        );
        AssertBarrierRanWithFailure(fake, report, "active audit owner");

        audit.UnregisterActive(LifecycleAuditActiveKind.Owner, "active-owner", "Session");
    }

    private async Task TestContentReleaseFailureStillRunsBarrier()
    {
        var fake = new FakeShutdownHooks(FailurePoint.Content);
        ShutdownReport report = await RunPipeline(
            fake,
            new LifecycleAuditRegistry(),
            "content release failure"
        );

        _test.True(fake.ContentCalled, "content release failure records the attempted release");
        _test.False(
            report.PhaseHistory.Contains(ApplicationShutdownPhase.ContentReleased),
            "failed content release is not recorded as completed"
        );
        _test.True(
            report.Failures.Any(failure => failure.Stage == "content-release"),
            "content release exception is recorded"
        );
        AssertBarrierRanWithFailure(fake, report, "content release failure");
    }

    private async Task TestFalseFinalizerAuditStillRunsBarrier()
    {
        var fake = new FakeShutdownHooks { BarrierAuditPasses = false };
        ShutdownReport report = await RunPipeline(
            fake,
            new LifecycleAuditRegistry(),
            "false finalizer audit"
        );

        _test.True(fake.ContentCalled, "finalizer audit runs after content release");
        _test.True(
            report.PhaseHistory.Contains(ApplicationShutdownPhase.ContentReleased),
            "successful content release is recorded before the audit"
        );
        _test.True(
            report.Failures.Any(failure => failure.Stage == "finalizer-barrier-audit"),
            "false finalizer audit records its reason"
        );
        AssertBarrierRanWithFailure(fake, report, "false finalizer audit");
    }

    private async Task TestCanonicalRootAuditStillRunsBarrier()
    {
        var fake = new FakeShutdownHooks();
        var audit = new LifecycleAuditRegistry();
        var contentRoot = new object();
        const string path = "res://data/configs/lifecycle_pipeline_probe.tres";
        audit.RegisterEngineAssetRoot(path, typeof(object), contentRoot);

        ShutdownReport report = await RunPipeline(fake, audit, "canonical root remains");

        _test.True(fake.ContentCalled, "canonical root audit runs after content release hook");
        _test.True(
            report.Failures.Any(failure => failure.Stage == "finalizer-barrier-audit"),
            "canonical root audit records a barrier audit failure"
        );
        AssertBarrierRanWithFailure(fake, report, "canonical root remains");

        audit.ReleaseEngineAssetRoot(path);
    }

    private async Task TestFinalizerBarrierFailureDoesNotClaimDrain()
    {
        var fake = new FakeShutdownHooks(FailurePoint.Barrier);
        ShutdownReport report = await RunPipeline(
            fake,
            new LifecycleAuditRegistry(),
            "barrier failure"
        );

        _test.True(fake.ContentCalled, "barrier failure occurs after content release");
        _test.True(fake.BarrierCalled, "barrier failure records the attempted barrier");
        _test.False(
            report.PhaseHistory.Contains(ApplicationShutdownPhase.FinalizersDrained),
            "failed barrier is not recorded as completed"
        );
        _test.True(
            report.Failures.Any(failure => failure.Stage == "finalizer-barrier"),
            "barrier exception is recorded"
        );
        _test.True(report.FinalizerBarrierSkipped, "barrier exception marks barrier skipped");
        _test.Eq(
            report.FinalPhase,
            ApplicationShutdownPhase.QuitRequested,
            "barrier failure still reaches quit"
        );
        _test.Eq(report.EffectiveExitCode, 1, "barrier failure forces nonzero exit");
    }

    private static async ValueTask<ShutdownReport> RunPipeline(
        FakeShutdownHooks fake,
        LifecycleAuditRegistry audit,
        string label
    )
    {
        var pipeline = new ApplicationShutdownPipeline(fake, audit);
        return await pipeline.RunAsync(CreateReport(label));
    }

    private void AssertBarrierRanWithFailure(
        FakeShutdownHooks fake,
        ShutdownReport report,
        string label
    )
    {
        _test.True(fake.BarrierCalled, $"{label} still runs the finalizer barrier");
        _test.False(report.FinalizerBarrierSkipped, $"{label} does not skip the barrier");
        _test.True(
            report.PhaseHistory.Contains(ApplicationShutdownPhase.FinalizersDrained),
            $"{label} records the finalizer drain"
        );
        _test.Eq(
            report.FinalPhase,
            ApplicationShutdownPhase.QuitRequested,
            $"{label} still reaches quit"
        );
        _test.Eq(report.EffectiveExitCode, 1, $"{label} forces nonzero exit");
    }

    private static ShutdownReport CreateReport(string label)
    {
        return new ShutdownReport(
            new ShutdownRequest(
                0,
                ShutdownReason.TestComplete,
                new ShutdownCallerResult(label, true)
            )
        );
    }
}
