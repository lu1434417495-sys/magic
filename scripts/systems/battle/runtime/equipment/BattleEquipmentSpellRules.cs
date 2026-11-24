using System;
using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentSpellRules
{
    internal static bool IsNormalSpell(SkillDefinition skill) => BattleSkillSpellClassificationRules.IsNormalSpell(skill);

    internal static BattleEquipmentSpellCast Capture(
        BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects = null, int now = -1,
        StringName optionalModifier = default)
    {
        if (now < 0) now = owner?.GetBattleState()?.timeline?.current_tu ?? 0;
        var result = new BattleEquipmentSpellCast { SkillId = skill?.SkillId ?? new StringName(""), IsSpell = IsNormalSpell(skill), OptionalModifierId = optionalModifier ?? new StringName("") };
        result.FrozenWillpowerModifier = BattleHealingRules.CaptureWillpowerModifier(unit);
        if (skill?.CombatProfile == null || unit == null || owner == null) return result;
        result.HostilePrimaryEffects = BattleEquipmentSpellEffectRules.HostilePrimaryEffects(skill,
            effects ?? skill.CombatProfile.EffectDefinitions);
        foreach (var effect in effects ?? skill.CombatProfile.EffectDefinitions)
        {
            if (effect == null) continue;
            if (effect.DamageTag != "") result.Tags.Add(effect.DamageTag);
            if (effect.EffectType == "damage")
            {
                result.IsDirectSpell = true;
                if (effect.DamageTag != "") result.DirectTags.Add(effect.DamageTag);
                foreach (var segment in effect.ExtraDamageSegments)
                    if (segment.DamageTag != "") result.Tags.Add(segment.DamageTag);
            }
        }
        // A pure status spell may carry its element only on the formal skill definition.
        if (skill.CombatProfile.CastVariants.Count == 0)
            foreach (var tag in skill.Tags)
                if (DamageTagContentRules.ToDamageTagKind(tag) != DamageTagKind.Unknown) result.Tags.Add(tag);
        var sources = new List<BattleEquipmentSpellSource>();
        foreach (var binding in owner.CollectActiveBindings(unit))
            foreach (var modifier in binding.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
            {
                var source = new BattleEquipmentSpellSource(modifier, binding.Binding.BindingId, binding.Source.SourceEquipmentInstanceId, binding.Source.EffectiveInstanceKey, binding.Source.GearSetId);
                sources.Add(source);
                if (unit.GetPerBattleChargeTyped(source.StateKey("followup"), 0) > now)
                    result.ReadySources.Add(source.StateKey("followup"));
                if (result.IsDirectSpell && (modifier.DamageTag == "" || result.DirectTags.Contains(modifier.DamageTag))
                    && unit.GetPerBattleChargeTyped(source.StateKey("casting"), 0) > now)
                    result.CastingReductionTu = Math.Max(result.CastingReductionTu, modifier.NextCastReductionTu);
            }
        result.Sources = sources.AsReadOnly();
        if (result.IsDirectSpell && unit.EquipmentSpatialState.SpellEmpowermentExpiresAtTu > now)
        {
            result.TeleportDamagePercent = unit.EquipmentSpatialState.SpellEmpowermentPercent;
            result.TeleportEmpowermentSource = unit.EquipmentSpatialState.SpellEmpowermentSourceKey;
        }
        return result;
    }

    internal static bool OptionalAvailable(BattleEquipmentSpellCast cast, BattleUnitState unit, int worldStep,
        BattleState state = null)
    {
        if (!BattlePreparedSpellRules.Available(state, unit, cast)) return false;
        if (cast == null || cast.OptionalModifierId == "") return true;
        foreach (var source in cast.Sources)
            if (source.Modifier.ModifierId == cast.OptionalModifierId && cast.IsDirectSpell
                && (source.Modifier.DamageTag == "" || cast.DirectTags.Contains(source.Modifier.DamageTag)) && source.Modifier.OptionalDamageDiceCount > 0)
                return EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(unit, source.InstanceId,
                    source.Modifier.OptionalUsageKey, EquipmentAbilityUsagePeriodKind.PerWorldDay,
                    source.Modifier.OptionalUsesPerDay, worldStep);
        return false;
    }

    internal static bool Commit(BattleUnitState unit, int paidMp, int baseCastingTu, int worldStep,
        BattleState state = null)
    {
        var cast = unit?.EquipmentSpellCast;
        if (cast == null || cast.Committed) return true;
        if (cast.IsEquipmentTriggered) { cast.Committed = true; cast.PaidMp = paidMp; return true; }
        if (!cast.IsSpell) return true;
        if (!OptionalAvailable(cast, unit, worldStep, state)) return false;
        if (cast.OptionalModifierId != "")
        {
            bool consumed = false;
            foreach (var source in cast.Sources)
                if (source.Modifier.ModifierId == cast.OptionalModifierId && source.Modifier.OptionalDamageDiceCount > 0)
                {
                    consumed = EquipmentAbilityUsageRuntime.TryCommitPeriodUse(unit, source.InstanceId, source.Modifier.OptionalUsageKey, EquipmentAbilityUsagePeriodKind.PerWorldDay, source.Modifier.OptionalUsesPerDay, worldStep);
                    break;
                }
            if (!consumed) return false;
        }
        if (!BattlePreparedSpellRules.Commit(state, unit, cast)) return false;
        cast.Committed = true;
        if (cast.TeleportDamagePercent > 0
            && cast.TeleportEmpowermentSource == unit.EquipmentSpatialState.SpellEmpowermentSourceKey)
        {
            unit.EquipmentSpatialState.SpellEmpowermentExpiresAtTu = 0;
            unit.EquipmentSpatialState.SpellEmpowermentPercent = 0;
            unit.EquipmentSpatialState.SpellEmpowermentSourceKey = "";
        }
        cast.PaidMp = paidMp;
        foreach (var source in cast.Sources)
        {
            var m = source.Modifier;
            if (cast.IsDirectSpell && (m.DamageTag == "" || cast.DirectTags.Contains(m.DamageTag)))
            {
                if (cast.ReadySources.Contains(source.StateKey("followup")))
                    unit.SetPerBattleChargeTyped(source.StateKey("followup"), 0);
                if (baseCastingTu > 0 && cast.CastingReductionTu > 0)
                    unit.SetPerBattleChargeTyped(source.StateKey("casting"), 0);

            }
        }
        return true;
    }

    internal static void Complete(BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit, int now)
    {
        var cast = unit?.EquipmentSpellCast;
        if (cast?.Committed != true || !cast.ResolutionCompleted || cast.CompletionSettled) return;
        if (owner?.TryDeferSpellCompletion(unit, cast) == true) return;
        SettleCompletion(owner, unit, cast, now);
    }

    internal static void SettleCompletion(BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit,
        BattleEquipmentSpellCast cast, int now)
    {
        if (cast?.Committed != true || !cast.ResolutionCompleted || cast.CompletionSettled) return;
        cast.CompletionSettled = true;
        owner?.SettleTemporarySkillObservations(unit, cast);
        if (owner == null || unit?.IsAlive() != true) return;
        BattleEquipmentSpellCompletionGuardRules.Complete(owner, unit, cast, now);
        BattleEquipmentInsightRuntime.Complete(owner, unit, cast, now);
        var active = new HashSet<StringName>();
        foreach (var b in owner.CollectActiveBindings(unit))
            foreach (var m in b.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
                active.Add(new BattleEquipmentSpellSource(m,b.Binding.BindingId,b.Source.SourceEquipmentInstanceId,b.Source.EffectiveInstanceKey).StateKey("active"));
        foreach (var source in cast.Sources)
        {
            var m = source.Modifier;
            if (!active.Contains(source.StateKey("active"))) continue;
            bool directMatch = cast.IsSpell && cast.IsDirectSpell && (m.DamageTag == "" || cast.DirectTags.Contains(m.DamageTag));
            if (directMatch && m.NextCastDurationTu > 0) unit.SetPerBattleChargeTyped(source.StateKey("casting"), now + m.NextCastDurationTu);
            if (directMatch && cast.DamagedEnemies.Count > 0 && m.FollowupDurationTu > 0)
                unit.SetPerBattleChargeTyped(source.StateKey("followup"), now + m.FollowupDurationTu);
            if (m.RefundPaidMpPercent <= 0
                || (m.RefundTrigger == EquipmentSpellRefundTrigger.InsightConsumed ? !cast.IsSpell || !cast.InsightConsumed
                    : !directMatch || cast.DamagedEnemies.Count < m.RefundMinDamagedEnemies)
                || unit.GetPerBattleChargeTyped(source.StateKey("refund_cooldown"), 0) > now
                || unit.GetPerBattleChargeTyped(source.StateKey("refund_uses"), 0) >= m.RefundMaxUsesPerBattle) continue;
            int maxMp = unit.attribute_snapshot?.GetValue(new StringName("mp_max")) ?? 0;
            int costShare = (int)((long)cast.PaidMp * m.RefundPaidMpPercent / 100);
            int capped = m.RefundCapKind == EquipmentSpellRefundCapKind.PaidCostPercentOnly
                ? costShare : Math.Min(m.RefundMaxMp, costShare);
            int amount = Math.Min(capped, Math.Max(0, maxMp - unit.GetCurrentMp()));
            if (amount <= 0) continue;
            unit.SetCurrentMp(unit.GetCurrentMp() + amount);
            unit.SetPerBattleChargeTyped(source.StateKey("refund_cooldown"), now + m.RefundCooldownTu);
            unit.SetPerBattleChargeTyped(source.StateKey("refund_uses"), unit.GetPerBattleChargeTyped(source.StateKey("refund_uses"), 0) + 1);
        }
    }
    internal static void ClearReadiness(BattleUnitState unit)
    {
        if (unit == null) return;
        foreach (var key in unit.GetPerBattleChargesTyped().Keys)
            if (IsReadinessKey(key)) unit.RemovePerBattleChargeTyped(key);
    }

    internal static void PruneReadiness(BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit)
    {
        if (unit == null) return;
        BattleEquipmentInsightRuntime.Prune(owner, unit);
        if (!unit.IsAlive()) { ClearReadiness(unit); return; }
        var active = new HashSet<StringName>();
        foreach (var binding in owner.CollectActiveBindings(unit))
            foreach (var m in binding.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
            {
                var source = new BattleEquipmentSpellSource(m, binding.Binding.BindingId, binding.Source.SourceEquipmentInstanceId, binding.Source.EffectiveInstanceKey);
                active.Add(source.StateKey("followup")); active.Add(source.StateKey("casting"));
            }
        foreach (var key in unit.GetPerBattleChargesTyped().Keys)
            if (IsReadinessKey(key) && !active.Contains(key)) unit.RemovePerBattleChargeTyped(key);
    }

    private static bool IsReadinessKey(StringName key)
    {
        string value = key.ToString();
        return value.StartsWith("spell::", StringComparison.Ordinal)
            && (value.EndsWith("::followup", StringComparison.Ordinal) || value.EndsWith("::casting", StringComparison.Ordinal));
    }

}
