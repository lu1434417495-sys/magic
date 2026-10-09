using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

internal enum LifecycleAuditActiveKind
{
    ContentBorrower = 0,
    Owner,
    Lease,
    Scope,
    Job,
}

internal sealed record LifecycleWeakDiagnosticSnapshot(
    string DiagnosticId,
    string Kind,
    string OwnerDomain,
    bool IsAlive
);

internal sealed record LifecycleEngineAssetRootSnapshot(
    string CanonicalPath,
    string TypeName,
    bool IsAlive
);

internal sealed record LifecycleShutdownPhaseAuditSnapshot(
    ApplicationShutdownPhase Phase,
    TimeSpan Duration,
    string Failure
);

internal sealed record LifecycleAuditActivitySnapshot(
    long OwnersRegistered,
    long OwnersClosed,
    long NativeWrappersOwned,
    long NativeWrappersDisposed,
    long ProjectionContainersOwned,
    long ProjectionContainersDisposed
);

internal sealed record LifecycleAuditSnapshot(
    int EngineAssetRootCount,
    long ActiveContentSnapshotEpoch,
    int ActiveContentBorrowerCount,
    int ActiveOwnerCount,
    int ActiveLeaseCount,
    int ActiveScopeCount,
    int ActiveJobCount,
    long CreatedCount,
    long DisposedCount,
    long ViolationCount,
    IReadOnlyDictionary<string, int> ActiveCountsByDomain,
    IReadOnlyDictionary<string, int> ActiveContentBorrowerCountsByDomain,
    IReadOnlyDictionary<string, int> ActiveOwnerCountsByDomain,
    IReadOnlyDictionary<string, int> ActiveProjectionLeaseCountsByDomain,
    IReadOnlyDictionary<string, int> ActiveNativeScopeCountsByDomain,
    IReadOnlyDictionary<string, int> ActiveJobCountsByDomain,
    LifecycleAuditActivitySnapshot Activity,
    IReadOnlyList<LifecycleWeakDiagnosticSnapshot> WeakDiagnostics,
    IReadOnlyList<LifecycleEngineAssetRootSnapshot> EngineAssetRoots,
    IReadOnlyList<LifecycleShutdownPhaseAuditSnapshot> ShutdownPhases
)
{
    internal int NonTerminalCount =>
        ActiveContentBorrowerCount
        + ActiveOwnerCount
        + ActiveLeaseCount
        + ActiveScopeCount
        + ActiveJobCount;

    internal bool HasLifecycleViolation => ViolationCount != 0;
}

internal sealed class LifecycleAuditRegistry
{
    private sealed record ActiveDiagnostic(
        LifecycleAuditActiveKind Kind,
        string OwnerDomain,
        WeakReference<object> Target
    );

    private sealed record EngineAssetRootDiagnostic(
        Type Type,
        WeakReference<object> Target
    );

    private readonly object _sync = new();
    private readonly Dictionary<string, ActiveDiagnostic> _activeDiagnostics =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, EngineAssetRootDiagnostic> _engineAssetRoots =
        new(StringComparer.Ordinal);
    // Lease-owned wrappers are counted per domain instead of registered one by one.
    private readonly Dictionary<string, int> _ownedWrapperCounts = new(StringComparer.Ordinal);
    private readonly List<LifecycleShutdownPhaseAuditSnapshot> _shutdownPhases = new();
    private long _activeContentSnapshotEpoch;
    private long _createdCount;
    private long _disposedCount;
    private long _violationCount;
    private long _ownersRegistered;
    private long _ownersClosed;
    private long _nativeWrappersOwned;
    private long _nativeWrappersDisposed;
    private long _projectionContainersOwned;
    private long _projectionContainersDisposed;

    internal static LifecycleAuditRegistry Shared { get; } = new();

    internal void RegisterActive(
        LifecycleAuditActiveKind kind,
        string diagnosticId,
        string ownerDomain,
        object target
    )
    {
        if (!ValidateDiagnostic(diagnosticId, ownerDomain, target))
            return;

        lock (_sync)
        {
            if (_activeDiagnostics.ContainsKey(diagnosticId))
            {
                ReportViolation(
                    $"Lifecycle diagnostic id is already active. id={diagnosticId}"
                );
                return;
            }

            _activeDiagnostics.Add(
                diagnosticId,
                new ActiveDiagnostic(kind, ownerDomain, new WeakReference<object>(target))
            );
            _createdCount++;
            _ownersRegistered++;
        }
    }

    internal void UnregisterActive(
        LifecycleAuditActiveKind kind,
        string diagnosticId,
        string ownerDomain
    )
    {
        lock (_sync)
        {
            if (!_activeDiagnostics.TryGetValue(diagnosticId, out ActiveDiagnostic diagnostic))
            {
                ReportViolation(
                    $"Lifecycle diagnostic id is not active. id={diagnosticId}"
                );
                return;
            }

            if (diagnostic.Kind != kind || diagnostic.OwnerDomain != ownerDomain)
            {
                ReportViolation(
                    "Lifecycle diagnostic unregister metadata does not match. "
                        + $"id={diagnosticId}, expected_kind={diagnostic.Kind}, actual_kind={kind}, "
                        + $"expected_domain={diagnostic.OwnerDomain}, actual_domain={ownerDomain}"
                );
                return;
            }

            _activeDiagnostics.Remove(diagnosticId);
            _disposedCount++;
            _ownersClosed++;
        }
    }

    internal void RecordWrapperOwned(string ownerDomain, bool projectionContainer)
    {
        lock (_sync)
        {
            _ownedWrapperCounts.TryGetValue(ownerDomain, out int count);
            _ownedWrapperCounts[ownerDomain] = count + 1;
            _createdCount++;
            _ownersRegistered++;
            _nativeWrappersOwned++;
            if (projectionContainer)
                _projectionContainersOwned++;
        }
    }

    internal void RecordWrapperReleased(string ownerDomain, bool projectionContainer)
    {
        lock (_sync)
        {
            if (!_ownedWrapperCounts.TryGetValue(ownerDomain, out int count) || count <= 0)
            {
                ReportViolation(
                    $"Lease-owned wrapper released without an owned count. domain={ownerDomain}"
                );
                return;
            }
            if (count == 1)
                _ownedWrapperCounts.Remove(ownerDomain);
            else
                _ownedWrapperCounts[ownerDomain] = count - 1;
            _disposedCount++;
            _ownersClosed++;
            _nativeWrappersDisposed++;
            if (projectionContainer)
                _projectionContainersDisposed++;
        }
    }

    internal void RegisterEngineAssetRoot(string canonicalPath, Type type, object target)
    {
        if (string.IsNullOrWhiteSpace(canonicalPath))
        {
            ReportViolation("Engine asset root canonical path is required.");
            return;
        }
        if (type == null)
        {
            ReportViolation(
                $"Engine asset root type is required. path={canonicalPath}"
            );
            return;
        }
        if (target == null)
        {
            ReportViolation(
                $"Engine asset root target is required. path={canonicalPath}"
            );
            return;
        }

        lock (_sync)
        {
            if (_engineAssetRoots.ContainsKey(canonicalPath))
            {
                ReportViolation(
                    $"Engine asset root is already registered. path={canonicalPath}"
                );
                return;
            }

            _engineAssetRoots.Add(
                canonicalPath,
                new EngineAssetRootDiagnostic(type, new WeakReference<object>(target))
            );
            _createdCount++;
        }
    }

    internal void ReleaseEngineAssetRoot(string canonicalPath)
    {
        lock (_sync)
        {
            if (!_engineAssetRoots.Remove(canonicalPath))
            {
                ReportViolation(
                    $"Engine asset root is not registered. path={canonicalPath}"
                );
                return;
            }

            _disposedCount++;
        }
    }

    internal void SetActiveContentSnapshotEpoch(long epoch)
    {
        if (epoch <= 0)
        {
            ReportViolation($"Content snapshot epoch must be positive. epoch={epoch}");
            return;
        }

        lock (_sync)
            _activeContentSnapshotEpoch = epoch;
    }

    internal void ClearActiveContentSnapshotEpoch()
    {
        lock (_sync)
            _activeContentSnapshotEpoch = 0;
    }

    internal void RecordShutdownPhase(
        ApplicationShutdownPhase phase,
        TimeSpan duration,
        Exception failure = null
    )
    {
        lock (_sync)
        {
            _shutdownPhases.Add(
                new LifecycleShutdownPhaseAuditSnapshot(
                    phase,
                    duration,
                    failure?.ToString() ?? string.Empty
                )
            );
        }
    }

    internal LifecycleAuditSnapshot CaptureSnapshot()
    {
        lock (_sync)
        {
            IReadOnlyDictionary<string, int> domainCounts = CaptureDomainCounts(
                kind: null
            );
            IReadOnlyDictionary<string, int> contentBorrowerCounts = CaptureDomainCounts(
                LifecycleAuditActiveKind.ContentBorrower
            );
            IReadOnlyDictionary<string, int> ownerCounts = CaptureDomainCounts(
                LifecycleAuditActiveKind.Owner
            );
            IReadOnlyDictionary<string, int> projectionLeaseCounts = CaptureDomainCounts(
                LifecycleAuditActiveKind.Lease
            );
            IReadOnlyDictionary<string, int> nativeScopeCounts = CaptureDomainCounts(
                LifecycleAuditActiveKind.Scope
            );
            IReadOnlyDictionary<string, int> jobCounts = CaptureDomainCounts(
                LifecycleAuditActiveKind.Job
            );

            LifecycleWeakDiagnosticSnapshot[] weakDiagnostics = _activeDiagnostics
                .Select(entry =>
                    new LifecycleWeakDiagnosticSnapshot(
                        entry.Key,
                        entry.Value.Kind.ToString(),
                        entry.Value.OwnerDomain,
                        entry.Value.Target.TryGetTarget(out _)
                    )
                )
                .Concat(
                    _engineAssetRoots.Select(entry =>
                        new LifecycleWeakDiagnosticSnapshot(
                            entry.Key,
                            "EngineAssetRoot",
                            "ProcessContent",
                            entry.Value.Target.TryGetTarget(out _)
                        )
                    )
                )
                .OrderBy(entry => entry.DiagnosticId, StringComparer.Ordinal)
                .ToArray();

            LifecycleEngineAssetRootSnapshot[] engineAssetRoots = _engineAssetRoots
                .Select(entry =>
                    new LifecycleEngineAssetRootSnapshot(
                        entry.Key,
                        entry.Value.Type.FullName ?? entry.Value.Type.Name,
                        entry.Value.Target.TryGetTarget(out _)
                    )
                )
                .OrderBy(entry => entry.CanonicalPath, StringComparer.Ordinal)
                .ToArray();

            return new LifecycleAuditSnapshot(
                _engineAssetRoots.Count,
                _activeContentSnapshotEpoch,
                CountActive(LifecycleAuditActiveKind.ContentBorrower),
                CountActive(LifecycleAuditActiveKind.Owner) + _ownedWrapperCounts.Values.Sum(),
                CountActive(LifecycleAuditActiveKind.Lease),
                CountActive(LifecycleAuditActiveKind.Scope),
                CountActive(LifecycleAuditActiveKind.Job),
                _createdCount,
                _disposedCount,
                _violationCount,
                domainCounts,
                contentBorrowerCounts,
                ownerCounts,
                projectionLeaseCounts,
                nativeScopeCounts,
                jobCounts,
                new LifecycleAuditActivitySnapshot(
                    _ownersRegistered,
                    _ownersClosed,
                    _nativeWrappersOwned,
                    _nativeWrappersDisposed,
                    _projectionContainersOwned,
                    _projectionContainersDisposed
                ),
                weakDiagnostics,
                engineAssetRoots,
                _shutdownPhases.ToArray()
            );
        }
    }

    private int CountActive(LifecycleAuditActiveKind kind)
    {
        return _activeDiagnostics.Values.Count(diagnostic => diagnostic.Kind == kind);
    }

    private IReadOnlyDictionary<string, int> CaptureDomainCounts(
        LifecycleAuditActiveKind? kind
    )
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (ActiveDiagnostic diagnostic in _activeDiagnostics.Values)
        {
            if (kind.HasValue && diagnostic.Kind != kind.Value)
                continue;
            counts.TryGetValue(diagnostic.OwnerDomain, out int count);
            counts[diagnostic.OwnerDomain] = count + 1;
        }
        if (!kind.HasValue || kind.Value == LifecycleAuditActiveKind.Owner)
        {
            foreach ((string domain, int owned) in _ownedWrapperCounts)
            {
                counts.TryGetValue(domain, out int count);
                counts[domain] = count + owned;
            }
        }
        return new ReadOnlyDictionary<string, int>(
            new Dictionary<string, int>(counts, StringComparer.Ordinal)
        );
    }

    private bool ValidateDiagnostic(string diagnosticId, string ownerDomain, object target)
    {
        if (string.IsNullOrWhiteSpace(diagnosticId))
        {
            ReportViolation("Lifecycle diagnostic id is required.");
            return false;
        }
        if (string.IsNullOrWhiteSpace(ownerDomain))
        {
            ReportViolation(
                $"Lifecycle diagnostic owner domain is required. id={diagnosticId}"
            );
            return false;
        }
        if (target == null)
        {
            ReportViolation($"Lifecycle diagnostic target is required. id={diagnosticId}");
            return false;
        }
        return true;
    }

    private void ReportViolation(string message)
    {
        lock (_sync)
            _violationCount++;
        LifecycleViolation.Report(message);
    }
}
