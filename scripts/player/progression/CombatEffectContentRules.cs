#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal static class CombatEffectContentRules
{
    private static readonly StringName TriggerEventAttackHit = "attack_hit";
    private static readonly StringName TriggerEventCriticalHit = "critical_hit";
    private static readonly StringName TriggerEventOrdinaryHit = "ordinary_hit";
    private static readonly StringName TriggerEventSecondaryHit = "secondary_hit";
    private static readonly StringName TriggerEventForcedMoveApplied = "forced_move_applied";
    private static readonly StringName TriggerEventDamageSaveFailed = "damage_save_failed";
    private static readonly StringName TriggerConditionBattleStart = "battle_start";
    private static readonly StringName TriggerConditionOnFatalDamage = "on_fatal_damage";
    private static readonly StringName LifetimePolicyTimed = "timed";
    private static readonly StringName LifetimePolicyBattle = "battle";
    private static readonly StringName TargetOrderLowestHpPercentThenUnitId =
        "lowest_hp_percent_then_unit_id";

    internal const double MinJumpArcRatio = 0.15;

    internal static CombatEffectTriggerEvent ToTriggerEvent(StringName value)
    {
        if (value == "")
            return CombatEffectTriggerEvent.None;
        if (value == TriggerEventAttackHit)
            return CombatEffectTriggerEvent.AttackHit;
        if (value == TriggerEventCriticalHit)
            return CombatEffectTriggerEvent.CriticalHit;
        if (value == TriggerEventOrdinaryHit)
            return CombatEffectTriggerEvent.OrdinaryHit;
        if (value == TriggerEventSecondaryHit)
            return CombatEffectTriggerEvent.SecondaryHit;
        if (value == TriggerEventForcedMoveApplied)
            return CombatEffectTriggerEvent.ForcedMoveApplied;
        if (value == TriggerEventDamageSaveFailed)
            return CombatEffectTriggerEvent.DamageSaveFailed;
        return CombatEffectTriggerEvent.Unknown;
    }

    internal static CombatEffectTriggerCondition ToTriggerCondition(StringName value)
    {
        if (value == "")
            return CombatEffectTriggerCondition.None;
        if (value == TriggerConditionBattleStart)
            return CombatEffectTriggerCondition.BattleStart;
        if (value == TriggerConditionOnFatalDamage)
            return CombatEffectTriggerCondition.OnFatalDamage;
        return CombatEffectTriggerCondition.Unknown;
    }

    internal static CombatEffectLifetimePolicy ToLifetimePolicy(StringName value)
    {
        if (value == LifetimePolicyTimed)
            return CombatEffectLifetimePolicy.Timed;
        if (value == LifetimePolicyBattle)
            return CombatEffectLifetimePolicy.Battle;
        return CombatEffectLifetimePolicy.Unknown;
    }

    internal static CombatEffectTargetOrder ToTargetOrder(StringName value)
    {
        if (value == "")
            return CombatEffectTargetOrder.None;
        if (value == TargetOrderLowestHpPercentThenUnitId)
            return CombatEffectTargetOrder.LowestHpPercentThenUnitId;
        if (value == "frightened_then_lowest_hp_percent_then_unit_id")
            return CombatEffectTargetOrder.FrightenedThenLowestHpPercentThenUnitId;
        return CombatEffectTargetOrder.Unknown;
    }

    internal static StringName ToStringName(CombatEffectTriggerEvent triggerEvent)
    {
        return triggerEvent switch
        {
            CombatEffectTriggerEvent.None => "",
            CombatEffectTriggerEvent.AttackHit => TriggerEventAttackHit,
            CombatEffectTriggerEvent.CriticalHit => TriggerEventCriticalHit,
            CombatEffectTriggerEvent.OrdinaryHit => TriggerEventOrdinaryHit,
            CombatEffectTriggerEvent.SecondaryHit => TriggerEventSecondaryHit,
            CombatEffectTriggerEvent.ForcedMoveApplied => TriggerEventForcedMoveApplied,
            CombatEffectTriggerEvent.DamageSaveFailed => TriggerEventDamageSaveFailed,
            _ => "",
        };
    }

    internal static StringName ToStringName(CombatEffectTriggerCondition triggerCondition)
    {
        return triggerCondition switch
        {
            CombatEffectTriggerCondition.None => "",
            CombatEffectTriggerCondition.BattleStart => TriggerConditionBattleStart,
            CombatEffectTriggerCondition.OnFatalDamage => TriggerConditionOnFatalDamage,
            _ => "",
        };
    }

    internal static StringName ToStringName(CombatEffectLifetimePolicy lifetimePolicy)
    {
        return lifetimePolicy switch
        {
            CombatEffectLifetimePolicy.Timed => LifetimePolicyTimed,
            CombatEffectLifetimePolicy.Battle => LifetimePolicyBattle,
            _ => "",
        };
    }


    internal static StringName ToStringName(CombatEffectTargetOrder targetOrder)
    {
        return targetOrder switch
        {
            CombatEffectTargetOrder.None => "",
            CombatEffectTargetOrder.FrightenedThenLowestHpPercentThenUnitId => "frightened_then_lowest_hp_percent_then_unit_id",
            CombatEffectTargetOrder.LowestHpPercentThenUnitId =>
                TargetOrderLowestHpPercentThenUnitId,
            _ => "",
        };
    }
}
