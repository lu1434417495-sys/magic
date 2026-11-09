using System;
using System.Collections.Generic;
using Godot;

internal static class StatusContentRules
{
    internal static readonly StringName KnockdownImmunity = "knockdown_immunity";
    internal static readonly StringName Madness = "madness";

    private static readonly IReadOnlyList<StringName> SystemDeclaredStatusIds =
        Array.AsReadOnly(new[] { KnockdownImmunity, Madness });

    internal static IReadOnlyList<StringName> SystemDeclaredStatusIdsTyped() =>
        SystemDeclaredStatusIds;
}
