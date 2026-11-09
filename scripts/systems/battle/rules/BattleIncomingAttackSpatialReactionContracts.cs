using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleIncomingAttackSpatialReactionContext
{
    internal BattleState BattleState { get; init; }
    internal BattleUnitState Attacker { get; init; }
    internal BattleUnitState Target { get; init; }
    internal SkillDefinition Skill { get; init; }
    internal IReadOnlyList<CombatEffectDefinition> Effects { get; init; } =
        Array.Empty<CombatEffectDefinition>();
    internal AttackContext AttackContext { get; init; }
    internal long RootActionId { get; init; }
    internal BattleEventBatch Batch { get; init; }
    internal bool IsPreview { get; init; }
    internal bool IsDetachedPreview { get; init; }
    internal Action<string> PreviewLimitationSink { get; init; }

    // The spatial adapter moves the target only in a detached state before invoking this.
    // This keeps candidate legality read-only with respect to the live command state.
    internal Func<BattleState, BattleUnitState, BattleUnitState, bool>
        IncomingAttackLegalInDetachedState { get; init; }
}

internal interface IBattleIncomingAttackSpatialReactionPort
{
    bool TryReact(BattleIncomingAttackSpatialReactionContext context);
}
