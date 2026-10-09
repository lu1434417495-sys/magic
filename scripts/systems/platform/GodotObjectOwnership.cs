using System.Collections.Generic;
using System.Runtime.CompilerServices;

internal sealed class GodotWrapperReferenceComparer : IEqualityComparer<object>
{
    internal static readonly GodotWrapperReferenceComparer Instance = new();

    private GodotWrapperReferenceComparer() { }

    public new bool Equals(object x, object y) => ReferenceEquals(x, y);

    public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
}

internal static class LifecycleViolation
{
    internal static void Report(string message)
    {
        if (ShouldThrow())
            throw new System.InvalidOperationException(message);
        GameLog.Error(message, "lifecycle.ownership.violation", "lifecycle");
    }

    private static bool ShouldThrow()
    {
        return System.Environment.GetEnvironmentVariable("MAGIC_LIFECYCLE_STRICT") == "1";
    }
}
