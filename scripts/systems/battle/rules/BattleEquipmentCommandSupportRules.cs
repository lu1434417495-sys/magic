using System;
using System.Collections.Generic;
using System.Linq;

internal static class BattleEquipmentCommandSupportRules
{
    internal static int PrecisionAttackBonus(BattleState state, BattleUnitState source, BattleUnitState target,
        BattleAttackActionContext action, BattleAttackDeliveryKind delivery)
    {
        if (!IsPrecisionAttack(source, target, action, delivery)) return 0;
        int now = Math.Max(state?.timeline?.current_tu ?? 0, 0);
        int bonus = 0;
        foreach (var preparation in source.EquipmentTemporalState.CommandSupportPreparations.Values)
            if (preparation?.Kind == EquipmentCommandSupportKind.Precision
                && preparation.TargetUnitId == source.unit_id && preparation.SourceUnitId == source.unit_id
                && preparation.ExpiresAtTu > now && IsPreparationSourceActive(state, preparation))
                bonus = Math.Max(bonus, preparation.AttackRollBonus);
        return bonus;
    }

    private static bool IsPrecisionAttack(BattleUnitState source, BattleUnitState target,
        BattleAttackActionContext action, BattleAttackDeliveryKind delivery) => source?.IsAlive() == true
        && target?.IsAlive() == true && source.unit_id != target.unit_id && source.faction_id != ""
        && target.faction_id != "" && source.faction_id != target.faction_id
        && source.EquipmentDefenseState.NormalActivationActive
        && action?.Origin?.OriginKind == "player_command" && action.SegmentRole == BattleAttackSegmentRole.Primary
        && delivery == BattleAttackDeliveryKind.RangedWeapon
        && source.GetWeaponProjectionReadViewTyped().Values.RangeType == "ranged"
        && source.GetWeaponProjectionReadViewTyped().Values.ProfileKind is var kind
        && (kind == "equipped" || kind == "natural");

    // Call only when an independent attack roll is actually submitted (hit or miss).
    // Preview calls this against the command's detached branch after computing that roll.
    internal static bool ConsumePrecisionOnAttackCheck(BattleState state, BattleUnitState source,
        BattleUnitState target, BattleAttackActionContext action, BattleAttackDeliveryKind delivery)
    {
        if (!IsPrecisionAttack(source, target, action, delivery)) return false;
        return ClearPrecisionOnCommandCompleted(state, source);
    }

    internal static bool ClearPrecisionOnCommandCompleted(BattleState state, BattleUnitState source)
    {
        if (state == null || source == null) return false;
        bool changed = false;
        foreach (string key in source.EquipmentTemporalState.CommandSupportPreparations.Keys.ToArray())
            if (source.EquipmentTemporalState.CommandSupportPreparations[key]?.Kind == EquipmentCommandSupportKind.Precision)
                changed |= source.EquipmentTemporalState.CommandSupportPreparations.Remove(key);
        return changed;
    }

    internal static bool IsPreparationSourceActive(
        BattleState state,
        BattleEquipmentCommandSupportPreparation preparation
    )
    {
        if (
            state == null
            || preparation == null
            || !state.TryResolveUnitReadOnly(
                preparation.SourceUnitId,
                out BattleUnitState sourceUnit
            )
            || sourceUnit?.IsAlive() != true
        )
        {
            return false;
        }

        foreach (
            BattleEquipmentAbilitySourceReadView source
            in sourceUnit.GetEquipmentAbilitySourcesReadViewTyped()
        )
        {
            if (
                source != null
                && source.EffectiveInstanceKey == preparation.SourceEffectiveKey
                && source.SourceEquipmentInstanceId
                    == preparation.SourceEquipmentInstanceId
                && source.AbilityIds?.Contains(preparation.BindingId) == true
            )
            {
                return true;
            }
        }
        return false;
    }

    internal static void Reconcile(BattleState state)
    {
        if (state == null)
            return;
        int currentTu = Math.Max(state.timeline?.current_tu ?? 0, 0);
        foreach (BattleUnitState owner in state.EnumerateUnitsReadOnly())
        {
            if (owner == null)
                continue;
            var preparations = owner.EquipmentTemporalState.CommandSupportPreparations;
            if (preparations.Count == 0)
                continue;
            foreach (string key in preparations.Keys.ToArray())
            {
                BattleEquipmentCommandSupportPreparation preparation = preparations[key];
                if (
                    preparation == null
                    || owner.unit_id != preparation.TargetUnitId
                    || !owner.IsAlive()
                    || currentTu >= preparation.ExpiresAtTu
                    || !IsPreparationSourceActive(state, preparation)
                )
                {
                    state.GetUnitForWrite(owner.unit_id).EquipmentTemporalState
                        .CommandSupportPreparations.Remove(key);
                }
            }
        }
    }

    internal static void OnUnitDefeated(
        BattleState state,
        BattleUnitState defeatedUnit
    )
    {
        if (state == null || defeatedUnit == null)
            return;
        foreach (BattleUnitState owner in state.GetUnitsTyped())
        {
            if (owner == null)
                continue;
            foreach (
                string key in owner.EquipmentTemporalState
                    .CommandSupportPreparations.Keys.ToArray()
            )
            {
                BattleEquipmentCommandSupportPreparation preparation =
                    owner.EquipmentTemporalState.CommandSupportPreparations[key];
                if (
                    preparation == null
                    || preparation.SourceUnitId == defeatedUnit.unit_id
                    || preparation.TargetUnitId == defeatedUnit.unit_id
                )
                {
                    owner.EquipmentTemporalState.CommandSupportPreparations.Remove(key);
                }
            }
        }
    }

    internal static bool TryConsumeGuard(
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target,
        DamageResolutionContext context,
        out BattleEquipmentCommandSupportPreparation preparation
    )
    {
        preparation = null;
        Reconcile(state);
        if (!TryFindGuard(state, attacker, target, context, out string key, out preparation))
            return false;
        target.EquipmentTemporalState.CommandSupportPreparations.Remove(key);
        return true;
    }

    internal static bool HasEligibleGuard(
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target,
        DamageResolutionContext context
    ) => TryFindGuard(state, attacker, target, context, out _, out _);

    private static bool TryFindGuard(
        BattleState state,
        BattleUnitState attacker,
        BattleUnitState target,
        DamageResolutionContext context,
        out string key,
        out BattleEquipmentCommandSupportPreparation preparation
    )
    {
        key = "";
        preparation = null;
        if (
            state == null
            || attacker?.IsAlive() != true
            || target?.IsAlive() != true
            || attacker.faction_id == ""
            || attacker.faction_id == target.faction_id
            || context?.DamageOriginKind
                != BattleDamageOriginKind.MainDirectEffect
        )
        {
            return false;
        }

        KeyValuePair<string, BattleEquipmentCommandSupportPreparation> entry =
            target.EquipmentTemporalState.CommandSupportPreparations
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .FirstOrDefault(pair =>
                    pair.Value?.Kind == EquipmentCommandSupportKind.Guard
                    && pair.Value.TargetUnitId == target.unit_id
                    && pair.Value.ExpiresAtTu
                        > Math.Max(state.timeline?.current_tu ?? 0, 0)
                    && IsPreparationSourceActive(state, pair.Value)
                );
        if (entry.Value == null)
            return false;
        key = entry.Key;
        preparation = entry.Value;
        return true;
    }
}
