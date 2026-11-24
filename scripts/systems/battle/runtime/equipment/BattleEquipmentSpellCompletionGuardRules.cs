using System;
using System.Collections.Generic;
using Godot;

// Completion rewards share the canonical temporary-HP pool, but their battle allowance
// belongs to the real equipment instance and survives projection removal/rebinding.
internal static class BattleEquipmentSpellCompletionGuardRules
{
    private const string SourcePrefix = "spell_completion::";

    internal static void Complete(BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit,
        BattleEquipmentSpellCast cast, int now)
    {
        BattleState state = owner?.GetBattleState();
        if (state == null || unit?.IsAlive() != true || cast?.IsSpell != true
            || cast.IsEquipmentTriggered || !cast.Committed || !cast.ResolutionCompleted || cast.PaidMp <= 0)
            return;
        if (!state.TryGetUnitTyped(unit.unit_id, out BattleUnitState current) || !ReferenceEquals(current, unit))
            return;

        var active = ActiveIdentities(owner, unit);
        foreach (var source in cast.Sources)
        {
            EquipmentSpellModifierDefinition modifier = source.Modifier;
            if (source.InstanceId == "" || modifier.CompletedPaidSpellTemporaryHpAmount <= 0
                || !active.Contains(Identity(unit, source))) continue;
            // The first eligible completed spell consumes the allowance even when a
            // stronger pool makes this grant ineffective. It cannot be banked for later.
            if (!state.TryCommitEquipmentPeriodUse(source.InstanceId,
                modifier.CompletedPaidSpellTemporaryHpUsageKey,
                modifier.CompletedPaidSpellTemporaryHpMaxUsesPerBattle)) continue;
            BattleTemporaryHitPointService.Grant(unit, modifier.CompletedPaidSpellTemporaryHpAmount,
                checked(now + modifier.CompletedPaidSpellTemporaryHpDurationTu), Identity(unit, source), now);
        }
    }

    internal static IReadOnlyList<StringName> Prune(BattleEquipmentAbilityRuntimeService owner, BattleState state)
    {
        var changed = new List<StringName>();
        if (owner == null || state == null) return changed;
        foreach (BattleUnitState unit in state.GetUnitsTyped())
        {
            BattleTemporaryHitPointSourceIdentity source = unit.GetTemporaryHitPointStateRawTyped().SourceIdentity;
            if (!(source.SourceAbilityId?.ToString() ?? "").StartsWith(SourcePrefix, StringComparison.Ordinal)) continue;
            if (unit.IsAlive() && ActiveIdentities(owner, unit).Contains(source)) continue;
            BattleTemporaryHitPointService.Clear(unit);
            changed.Add(unit.unit_id);
        }
        return changed.AsReadOnly();
    }

    private static HashSet<BattleTemporaryHitPointSourceIdentity> ActiveIdentities(
        BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit)
    {
        var result = new HashSet<BattleTemporaryHitPointSourceIdentity>();
        foreach (var active in owner.CollectActiveBindings(unit))
            foreach (var modifier in active.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
                if (active.Source.SourceEquipmentInstanceId != "" && modifier.CompletedPaidSpellTemporaryHpAmount > 0)
                    result.Add(Identity(unit, new BattleEquipmentSpellSource(modifier, active.Binding.BindingId,
                        active.Source.SourceEquipmentInstanceId, active.Source.EffectiveInstanceKey)));
        return result;
    }

    private static BattleTemporaryHitPointSourceIdentity Identity(BattleUnitState unit,
        BattleEquipmentSpellSource source) => new(unit.unit_id, source.InstanceId,
            $"{SourcePrefix}{source.BindingId}::{source.Modifier.ModifierId}");
}
