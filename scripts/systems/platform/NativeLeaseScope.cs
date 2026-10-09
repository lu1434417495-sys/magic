using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

/// 拥有工厂显式创建的 pathless Resource、Godot collection 与 native utility，关闭时按
/// 逆序 Dispose。scope 只在本地登记 wrapper，审计层只记每个 domain 的计数；
/// 进程退出前的 finalizer 屏障才是防止 wrapper 在引擎卸载后被回收的机制。
internal sealed class NativeLeaseScope : IDisposable
{
    private static long _nextScopeId;
    internal static readonly object OwnershipSync = new();

    private readonly string _ownerId;
    private readonly string _domainName;
    private readonly string _scopeDiagnosticId;
    private readonly bool _auditScope;
    private readonly bool _projectionOwner;
    private readonly List<IDisposable> _owned = new();
    private readonly HashSet<object> _ownedSet = new(GodotWrapperReferenceComparer.Instance);
    private bool _closed;
    private bool _disposeAttempted;

    internal NativeLeaseScope(string ownerId, LifetimeDomain domain)
        : this(ownerId, domain, auditScope: true) { }

    private NativeLeaseScope(string ownerId, LifetimeDomain domain, bool auditScope)
    {
        ValidateDomain(domain);
        _ownerId = string.IsNullOrWhiteSpace(ownerId) ? "unnamed" : ownerId.Trim();
        _domainName = domain.ToString();
        _auditScope = auditScope;
        _projectionOwner = !auditScope;
        long scopeId = Interlocked.Increment(ref _nextScopeId);
        _scopeDiagnosticId = $"native-scope:{_domainName}:{_ownerId}:{scopeId}";
        if (_auditScope)
        {
            LifecycleAuditRegistry.Shared.RegisterActive(
                LifecycleAuditActiveKind.Scope,
                _scopeDiagnosticId,
                _domainName,
                this
            );
        }
    }

    /// projection lease 自己登记为 Lease，因此它内部的 scope 不再重复登记为 Scope。
    internal static NativeLeaseScope CreateProjectionOwner(
        string ownerId,
        LifetimeDomain domain
    ) => new(ownerId, domain, auditScope: false);

    internal bool IsClosed
    {
        get
        {
            lock (OwnershipSync)
                return _closed;
        }
    }

    internal bool Owns(object wrapper)
    {
        if (wrapper == null)
            return false;
        lock (OwnershipSync)
            return _ownedSet.Contains(wrapper);
    }

    internal int OwnedCount
    {
        get
        {
            lock (OwnershipSync)
                return _ownedSet.Count;
        }
    }

    internal IReadOnlyList<IDisposable> SnapshotOwnedWrappers()
    {
        lock (OwnershipSync)
            return new List<IDisposable>(_owned).AsReadOnly();
    }

    internal T Own<T>(T wrapper, string reason)
        where T : class, IDisposable
    {
        ArgumentNullException.ThrowIfNull(wrapper);

        lock (OwnershipSync)
        {
            ThrowIfClosed();
            ValidateWrapper(wrapper, reason);
            if (!_ownedSet.Add(wrapper))
            {
                throw new InvalidOperationException(
                    $"The native lease already owns the wrapper. owner={Label(reason)}, type={wrapper.GetType().Name}"
                );
            }
            _owned.Add(wrapper);
            LifecycleAuditRegistry.Shared.RecordWrapperOwned(_domainName, _projectionOwner);
        }

        return wrapper;
    }

    public void Dispose()
    {
        int ownedCount;
        lock (OwnershipSync)
        {
            if (_disposeAttempted)
                return;
            _disposeAttempted = true;
            _closed = true;
            ownedCount = _owned.Count;
        }

        var failures = new List<Exception>();
        for (int index = ownedCount - 1; index >= 0; index--)
        {
            IDisposable wrapper;
            lock (OwnershipSync)
                wrapper = _owned[index];

            try
            {
                wrapper.Dispose();
                lock (OwnershipSync)
                {
                    _owned.RemoveAt(index);
                    _ownedSet.Remove(wrapper);
                    LifecycleAuditRegistry.Shared.RecordWrapperReleased(
                        _domainName,
                        _projectionOwner
                    );
                }
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count == 0 && _auditScope)
        {
            LifecycleAuditRegistry.Shared.UnregisterActive(
                LifecycleAuditActiveKind.Scope,
                _scopeDiagnosticId,
                _domainName
            );
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"Native lease disposal failed. owner={_ownerId}, domain={_domainName}",
                failures
            );
        }
    }

    private static void ValidateDomain(LifetimeDomain domain)
    {
        if (
            !Enum.IsDefined(domain)
            || domain is LifetimeDomain.ProcessContent or LifetimeDomain.External
        )
        {
            throw new ArgumentOutOfRangeException(
                nameof(domain),
                domain,
                "Native/projection leases require a runtime-owned lifetime domain."
            );
        }
    }

    private void ValidateWrapper(IDisposable wrapper, string reason)
    {
        if (wrapper is Node)
        {
            throw new InvalidOperationException(
                $"A native lease cannot own a Node. reason={Label(reason)}"
            );
        }
        // ResourceLoader 缓存持有 path-backed Resource；Dispose 它会让其它使用者拿到失效 wrapper。
        if (wrapper is Resource resource && !string.IsNullOrEmpty(resource.ResourcePath))
        {
            throw new InvalidOperationException(
                $"A native lease cannot own a path-backed Resource. path={resource.ResourcePath}, reason={Label(reason)}"
            );
        }
        if (wrapper is GodotObject godotObject && !GodotObject.IsInstanceValid(godotObject))
            throw new ObjectDisposedException(wrapper.GetType().Name);
    }

    private void ThrowIfClosed()
    {
        if (_closed)
            throw new ObjectDisposedException(nameof(NativeLeaseScope), _ownerId);
    }

    private string Label(string reason) =>
        string.IsNullOrWhiteSpace(reason) ? _ownerId : $"{_ownerId}:{reason.Trim()}";
}
