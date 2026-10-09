using System;
using Godot;

public partial class run_lifecycle_audit_activity_snapshot_regression
    : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var registry = new LifecycleAuditRegistry();
        object genericOwner = new();
        object borrower = new();
        object lease = new();
        object scope = new();
        object job = new();

        registry.RegisterActive(
            LifecycleAuditActiveKind.Owner,
            "session-owner",
            "Session",
            genericOwner
        );
        registry.RecordWrapperOwned("Request", projectionContainer: false);
        registry.RecordWrapperOwned("Battle", projectionContainer: true);
        registry.RegisterActive(
            LifecycleAuditActiveKind.ContentBorrower,
            "content-borrower:Session:probe",
            "Session",
            borrower
        );
        registry.RegisterActive(
            LifecycleAuditActiveKind.Lease,
            "projection-lease:Request:probe",
            "Request",
            lease
        );
        registry.RegisterActive(
            LifecycleAuditActiveKind.Scope,
            "native-scope:Battle:probe",
            "Battle",
            scope
        );
        registry.RegisterActive(
            LifecycleAuditActiveKind.Job,
            "job:Decision:probe",
            "Decision",
            job
        );

        LifecycleAuditSnapshot active = registry.CaptureSnapshot();
        _test.Eq(active.Activity.OwnersRegistered, 7L, "successful records are registered");
        _test.Eq(active.Activity.OwnersClosed, 0L, "no record is closed before teardown");
        _test.Eq(active.Activity.NativeWrappersOwned, 2L, "lease-owned wrappers are counted");
        _test.Eq(
            active.Activity.ProjectionContainersOwned,
            1L,
            "projection containers are the projection-owned subset"
        );
        _test.Eq(active.ActiveOwnerCount, 3, "generic owners and owned wrappers are both active");
        _test.Eq(
            DomainCount(active.ActiveOwnerCountsByDomain, "Session"),
            1,
            "session owner count is exact"
        );
        _test.Eq(
            DomainCount(active.ActiveOwnerCountsByDomain, "Request"),
            1,
            "request owner count is exact"
        );
        _test.Eq(
            DomainCount(active.ActiveOwnerCountsByDomain, "Battle"),
            1,
            "battle owner count is exact"
        );
        _test.Eq(
            DomainCount(active.ActiveCountsByDomain, "Battle"),
            2,
            "all-kind domain count includes owned wrappers"
        );
        _test.Eq(
            DomainCount(active.ActiveContentBorrowerCountsByDomain, "Session"),
            1,
            "content borrower domain count is exact"
        );
        _test.Eq(
            DomainCount(active.ActiveProjectionLeaseCountsByDomain, "Request"),
            1,
            "projection lease domain count is exact"
        );
        _test.Eq(
            DomainCount(active.ActiveNativeScopeCountsByDomain, "Battle"),
            1,
            "native scope domain count is exact"
        );
        _test.Eq(
            DomainCount(active.ActiveJobCountsByDomain, "Decision"),
            1,
            "job domain count is exact"
        );

        AssertStrictFailureDoesNotChangeActivity(
            registry,
            () => registry.RegisterActive(
                LifecycleAuditActiveKind.Owner,
                "session-owner",
                "Session",
                new object()
            ),
            "duplicate registration"
        );
        AssertStrictFailureDoesNotChangeActivity(
            registry,
            () => registry.UnregisterActive(
                LifecycleAuditActiveKind.Owner,
                "session-owner",
                "Battle"
            ),
            "metadata-mismatched close"
        );
        AssertStrictFailureDoesNotChangeActivity(
            registry,
            () => registry.RecordWrapperReleased("Decision", projectionContainer: false),
            "release without an owned wrapper"
        );

        registry.UnregisterActive(
            LifecycleAuditActiveKind.Owner,
            "session-owner",
            "Session"
        );
        registry.RecordWrapperReleased("Request", projectionContainer: false);
        registry.RecordWrapperReleased("Battle", projectionContainer: true);
        registry.UnregisterActive(
            LifecycleAuditActiveKind.ContentBorrower,
            "content-borrower:Session:probe",
            "Session"
        );
        registry.UnregisterActive(
            LifecycleAuditActiveKind.Lease,
            "projection-lease:Request:probe",
            "Request"
        );
        registry.UnregisterActive(
            LifecycleAuditActiveKind.Scope,
            "native-scope:Battle:probe",
            "Battle"
        );
        registry.UnregisterActive(
            LifecycleAuditActiveKind.Job,
            "job:Decision:probe",
            "Decision"
        );

        LifecycleAuditSnapshot drained = registry.CaptureSnapshot();
        _test.Eq(drained.Activity.OwnersRegistered, 7L, "failed registration is excluded");
        _test.Eq(drained.Activity.OwnersClosed, 7L, "only successful closes are counted");
        _test.Eq(drained.Activity.NativeWrappersOwned, 2L, "native-owned total is stable");
        _test.Eq(
            drained.Activity.NativeWrappersDisposed,
            2L,
            "native-disposed total balances owned"
        );
        _test.Eq(
            drained.Activity.ProjectionContainersOwned,
            1L,
            "projection-owned total is stable"
        );
        _test.Eq(
            drained.Activity.ProjectionContainersDisposed,
            1L,
            "projection-disposed total balances owned"
        );
        _test.Eq(drained.ActiveOwnerCount, 0, "owners drain to zero");
        _test.Eq(drained.ActiveOwnerCountsByDomain.Count, 0, "owner domains drain to empty");
        _test.Eq(drained.ActiveContentBorrowerCount, 0, "borrowers drain to zero");
        _test.Eq(drained.ActiveLeaseCount, 0, "leases drain to zero");
        _test.Eq(drained.ActiveScopeCount, 0, "scopes drain to zero");
        _test.Eq(drained.ActiveJobCount, 0, "jobs drain to zero");

        long violationBaseline = drained.ViolationCount;
        LifecycleAuditActivitySnapshot activityBeforeViolations = drained.Activity;
        _test.True(
            RunStrict(() => registry.UnregisterActive(
                LifecycleAuditActiveKind.Scope,
                "native-scope:Battle:probe",
                "Battle"
            )),
            "closing an already closed scope is rejected in strict mode"
        );
        _test.True(
            RunStrict(() => registry.ReleaseEngineAssetRoot("res://data/configs/missing.tres")),
            "releasing an unregistered asset root is rejected in strict mode"
        );
        LifecycleAuditSnapshot violated = registry.CaptureSnapshot();
        _test.Eq(
            violated.ViolationCount,
            violationBaseline + 2,
            "registry violations contribute to the aggregate count"
        );
        _test.Eq(
            violated.Activity,
            activityBeforeViolations,
            "violation reporting does not mutate activity totals"
        );

        RequestTestExit(_test.Finish("Lifecycle audit activity snapshot regression"));
    }

    private void AssertStrictFailureDoesNotChangeActivity(
        LifecycleAuditRegistry registry,
        Action action,
        string label
    )
    {
        LifecycleAuditActivitySnapshot before = registry.CaptureSnapshot().Activity;
        bool rejected = RunStrict(action);
        LifecycleAuditActivitySnapshot after = registry.CaptureSnapshot().Activity;
        _test.True(rejected, $"{label} is rejected in strict mode");
        _test.Eq(after, before, $"{label} does not change activity totals");
    }

    private static int DomainCount(
        System.Collections.Generic.IReadOnlyDictionary<string, int> counts,
        string domain
    ) => counts.TryGetValue(domain, out int count) ? count : 0;

    private static bool RunStrict(Action action)
    {
        string previousStrict = System.Environment.GetEnvironmentVariable(
            "MAGIC_LIFECYCLE_STRICT"
        );
        try
        {
            System.Environment.SetEnvironmentVariable("MAGIC_LIFECYCLE_STRICT", "1");
            try
            {
                action();
                return false;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
        finally
        {
            System.Environment.SetEnvironmentVariable(
                "MAGIC_LIFECYCLE_STRICT",
                previousStrict
            );
        }
    }
}
