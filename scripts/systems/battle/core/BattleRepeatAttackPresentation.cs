using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum BattleRepeatAttackPresentationStyle { None, MeleeWeapon }

internal enum BattleRepeatAttackPresentationEndReason
{
    Completed,
    Miss,
    InsufficientResource,
    FollowUpLocked,
    TargetDown,
    StageLimit,
    BarrierBlocked,
}

// Impact is the synchronous damage resolver return; stage end includes defeat hooks.
// Damage fields may include triggered effects explicitly merged into that result.
internal sealed record BattleRepeatAttackPresentationStage(
    int Index,
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    BattleActionUnitSnapshot SourceAtImpact,
    BattleActionUnitSnapshot TargetAtImpact,
    IReadOnlyList<BattleActionUnitSnapshot> ParticipantsAfterStage,
    bool Hit,
    bool CriticalHit,
    bool CriticalFail,
    int HpDamage,
    int ShieldAbsorbed,
    bool Immune,
    int ResourceCost,
    BattleFacing AttackFacing = BattleFacing.East)
{
    internal BattleDamagePresentation DamagePresentation { get; init; } = BattleDamagePresentation.Empty;
}

internal sealed record BattleRepeatAttackPresentation(
    BattleRepeatAttackPresentationStyle Style,
    BattleActionUnitSnapshot SourceBefore,
    BattleActionUnitSnapshot TargetBefore,
    IReadOnlyList<BattleRepeatAttackPresentationStage> Stages,
    IReadOnlyList<BattleActionUnitSnapshot> UnitsAfter,
    BattleRepeatAttackPresentationEndReason EndReason,
    Vector2? BlockedCoord = null,
    CombatResourceKind CostResourceKind = CombatResourceKind.Stamina) : BattleActionPresentation
{
    internal string AnimationProfileId { get; init; } = "";
    internal override IEnumerable<StringName> PresentedUnitIds =>
        UnitsAfter.Select(unit => unit.UnitId);
}
