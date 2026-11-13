#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

public enum BattleStatusStackingScope
{
    Aggregate = 0,
    SourceDefinition,
}

internal static class CombatStatusSourceContentRules
{
    internal static readonly StringName BurningStatusId = "burning";
    internal static readonly StringName PoisonedStatusId = "poisoned";
    internal static readonly StringName RootedStatusId = "rooted";
    internal static BattleStatusStackingScope GetStackingScope(StringName statusId) =>
        statusId == BurningStatusId || statusId == PoisonedStatusId || statusId == RootedStatusId
            ? BattleStatusStackingScope.SourceDefinition : BattleStatusStackingScope.Aggregate;
}
