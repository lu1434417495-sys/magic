using System;
using Godot;

internal static class TestResourceOwnership
{
    private static readonly object Sync = new();
    private static NativeLeaseScope _scope;

    internal static T Own<T>(T resource, string reason)
        where T : class => OwnWrapper(resource, reason);

    /// Fixture 可能把 plain C# 对象也交给这里；只有直接的 Godot wrapper 才需要拥有。
    /// path-backed Resource 归 ResourceLoader 缓存，只借用。
    internal static T OwnWrapper<T>(T wrapper, string reason)
        where T : class
    {
        if (!IsOwnableWrapper(wrapper))
            return wrapper;

        lock (Sync)
        {
            _scope ??= new NativeLeaseScope("TestResourceOwnership", LifetimeDomain.Session);
            if (!_scope.Owns(wrapper))
                _scope.Own((IDisposable)wrapper, reason);
        }
        return wrapper;
    }

    internal static void Close()
    {
        NativeLeaseScope scope;
        lock (Sync)
        {
            scope = _scope;
            _scope = null;
        }

        scope?.Dispose();
    }

    private static bool IsOwnableWrapper(object wrapper) =>
        wrapper switch
        {
            null => false,
            Resource resource => string.IsNullOrEmpty(resource.ResourcePath),
            GodotObject => true,
            Godot.Collections.Array => true,
            Godot.Collections.Dictionary => true,
            _ => false,
        };
}
