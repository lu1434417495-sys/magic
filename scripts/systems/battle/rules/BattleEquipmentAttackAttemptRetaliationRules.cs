using System;
using Godot;

internal static class BattleEquipmentAttackAttemptRetaliationRules
{
    internal static bool IsOrdinaryWeaponAttackAttempt(BattleAttackResolutionFact fact) =>
        fact.Origin?.OriginKind == new StringName("player_command")
        && fact.IncludesWeaponDamage
        && fact.DeliveryKind is BattleAttackDeliveryKind.MeleeWeapon
            or BattleAttackDeliveryKind.RangedWeapon;

    internal static bool IsAvailable(
        BattleState state,
        BattleGridService grid,
        BattleUnitState wearer,
        BattleUnitState attacker,
        EquipmentAttackAttemptRetaliationDefinition definition,
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding
    )
    {
        if (
            state == null
            || wearer?.IsAlive() != true
            || attacker?.IsAlive() != true
            || definition == null
            || source == null
            || binding == null
            || definition.ReactionId == ""
            || definition.Radius <= 0
            || !BattleTargetTeamRules.IsUnitValidForFilter(
                wearer,
                attacker,
                definition.TargetTeamFilter
            )
            || !BattleEquipmentDefenseRules.InReach(
                state,
                grid,
                wearer,
                attacker,
                definition.Radius
            )
        )
        {
            return false;
        }

        int now = Math.Max(state.timeline?.current_tu ?? 0, 0);
        return !state.EquipmentRetaliationState.NextEligibleTuBySourceReactionAttacker
            .TryGetValue(CooldownKey(source, binding, definition, attacker.unit_id), out int due)
            || now >= due;
    }

    internal static string CooldownKey(
        BattleEquipmentAbilitySourceReadView source,
        EquipmentAbilityBindingDefinition binding,
        EquipmentAttackAttemptRetaliationDefinition definition,
        StringName attackerUnitId
    ) => BattleEquipmentRetaliationState.CooldownKey(
        source?.SourceEquipmentInstanceId != ""
            ? source.SourceEquipmentInstanceId
            : source?.EffectiveInstanceKey ?? new StringName(""),
        binding?.BindingId ?? new StringName(""),
        definition?.ReactionId ?? new StringName(""),
        attackerUnitId
    );

    internal static int AverageDamage(int diceCount, int diceSides) =>
        diceCount > 0 && diceSides > 0
            ? (int)Math.Clamp((long)diceCount * (diceSides + 1) / 2, 0, int.MaxValue)
            : 0;
}
