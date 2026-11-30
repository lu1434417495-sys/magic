using System;
using System.Collections.Generic;
using Godot;

internal static class BattleEquipmentSpellRules
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName EffectTypeDamage = "damage";
    private static readonly StringName AttrMpMax = "mp_max";

    internal static bool IsNormalSpell(SkillDefinition skill) => BattleSkillSpellClassificationRules.IsNormalSpell(skill);

    internal static BattleEquipmentSpellCast Capture(
        BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit, SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects = null, int now = -1,
        StringName optionalModifier = default)
    {
        if (now < 0) now = owner?.GetBattleState()?.timeline?.current_tu ?? 0;
        var result = new BattleEquipmentSpellCast { SkillId = skill?.SkillId ?? EmptyStringName, IsSpell = IsNormalSpell(skill), OptionalModifierId = optionalModifier ?? EmptyStringName };
        result.FrozenWillpowerModifier = BattleHealingRules.CaptureWillpowerModifier(unit);
        if (skill?.CombatProfile == null || unit == null || owner == null) return result;
        IReadOnlyList<CombatEffectDefinition> effectiveEffects = effects ?? skill.CombatProfile.EffectDefinitions;
        result.HostilePrimaryEffects = BattleEquipmentSpellEffectRules.HostilePrimaryEffects(skill, effectiveEffects);
        foreach (var effect in effectiveEffects)
        {
            if (effect == null) continue;
            bool hasDamageTag = effect.DamageTag is not null && !effect.DamageTag.IsEmpty;
            if (hasDamageTag) result.Tags.Add(effect.DamageTag);
            if (effect.EffectType == EffectTypeDamage)
            {
                result.IsDirectSpell = true;
                if (hasDamageTag) result.DirectTags.Add(effect.DamageTag);
                foreach (var segment in effect.ExtraDamageSegments)
                    if (segment.DamageTag is not null && !segment.DamageTag.IsEmpty) result.Tags.Add(segment.DamageTag);
            }
        }
        // A pure status spell may carry its element only on the formal skill definition.
        if (skill.CombatProfile.CastVariants.Count == 0)
            foreach (var tag in skill.Tags)
                if (DamageTagContentRules.ToDamageTagKind(tag) != DamageTagKind.Unknown) result.Tags.Add(tag);
        List<BattleEquipmentSpellSource> sources = null;
        foreach (var binding in owner.CollectActiveBindings(unit))
            foreach (var modifier in binding.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
            {
                var source = new BattleEquipmentSpellSource(modifier, binding.Binding.BindingId, binding.Source.SourceEquipmentInstanceId, binding.Source.EffectiveInstanceKey, binding.Source.GearSetId);
                (sources ??= new List<BattleEquipmentSpellSource>()).Add(source);
                StringName followupKey = owner.GetOrCreateSpellStateKey(source, "followup");
                if (unit.GetPerBattleChargeTyped(followupKey, 0) > now)
                    result.ReadySources.Add(followupKey);
                if (result.IsDirectSpell
                    && modifier.NextCastReductionTu > result.CastingReductionTu
                    && (modifier.DamageTag is null || modifier.DamageTag.IsEmpty || result.DirectTags.Contains(modifier.DamageTag))
                    && unit.GetPerBattleChargeTyped(owner.GetOrCreateSpellStateKey(source, "casting"), 0) > now)
                    result.CastingReductionTu = modifier.NextCastReductionTu;
            }
        result.Sources = sources != null
            ? sources.AsReadOnly()
            : Array.Empty<BattleEquipmentSpellSource>();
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
        if (cast == null || cast.OptionalModifierId is null || cast.OptionalModifierId.IsEmpty) return true;
        foreach (var source in cast.Sources)
            if (source.Modifier.ModifierId == cast.OptionalModifierId && cast.IsDirectSpell
                && (source.Modifier.DamageTag is null || source.Modifier.DamageTag.IsEmpty || cast.DirectTags.Contains(source.Modifier.DamageTag)) && source.Modifier.OptionalDamageDiceCount > 0)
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
        if (cast.OptionalModifierId is not null && !cast.OptionalModifierId.IsEmpty)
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
        bool hasReadySources = cast.ReadySources.Count > 0;
        bool clearCasting = baseCastingTu > 0 && cast.CastingReductionTu > 0;
        if (cast.IsDirectSpell && (hasReadySources || clearCasting))
        {
            foreach (var source in cast.Sources)
            {
                var m = source.Modifier;
                if (m.DamageTag is null || m.DamageTag.IsEmpty || cast.DirectTags.Contains(m.DamageTag))
                {
                    if (hasReadySources)
                    {
                        StringName followupKey = source.StateKey("followup");
                        if (cast.ReadySources.Contains(followupKey))
                            unit.SetPerBattleChargeTyped(followupKey, 0);
                    }
                    if (clearCasting)
                        unit.SetPerBattleChargeTyped(source.StateKey("casting"), 0);
                }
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
        if (cast.Sources.Count == 0) return;
        HashSet<(StringName EffectiveInstanceKey, StringName BindingId, StringName ModifierId)> active = null;
        foreach (var b in owner.CollectActiveBindings(unit))
            foreach (var m in b.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
                (active ??= new()).Add((b.Source.EffectiveInstanceKey, b.Binding.BindingId, m.ModifierId));
        if (active == null) return;
        foreach (var source in cast.Sources)
        {
            var m = source.Modifier;
            if (!active.Contains((source.EffectiveInstanceKey, source.BindingId, m.ModifierId))) continue;
            bool directMatch = cast.IsSpell && cast.IsDirectSpell && (m.DamageTag is null || m.DamageTag.IsEmpty || cast.DirectTags.Contains(m.DamageTag));
            if (directMatch && m.NextCastDurationTu > 0) unit.SetPerBattleChargeTyped(owner.GetOrCreateSpellStateKey(source, "casting"), now + m.NextCastDurationTu);
            if (directMatch && cast.DamagedEnemies.Count > 0 && m.FollowupDurationTu > 0)
                unit.SetPerBattleChargeTyped(owner.GetOrCreateSpellStateKey(source, "followup"), now + m.FollowupDurationTu);
            if (m.RefundPaidMpPercent <= 0
                || (m.RefundTrigger == EquipmentSpellRefundTrigger.InsightConsumed ? !cast.IsSpell || !cast.InsightConsumed
                    : !directMatch || cast.DamagedEnemies.Count < m.RefundMinDamagedEnemies)) continue;
            StringName refundCooldownKey = owner.GetOrCreateSpellStateKey(source, "refund_cooldown");
            if (unit.GetPerBattleChargeTyped(refundCooldownKey, 0) > now) continue;
            StringName refundUsesKey = owner.GetOrCreateSpellStateKey(source, "refund_uses");
            int refundUses = unit.GetPerBattleChargeTyped(refundUsesKey, 0);
            if (refundUses >= m.RefundMaxUsesPerBattle) continue;
            int maxMp = unit.attribute_snapshot?.GetValue(AttrMpMax) ?? 0;
            int costShare = (int)((long)cast.PaidMp * m.RefundPaidMpPercent / 100);
            int capped = m.RefundCapKind == EquipmentSpellRefundCapKind.PaidCostPercentOnly
                ? costShare : Math.Min(m.RefundMaxMp, costShare);
            int amount = Math.Min(capped, Math.Max(0, maxMp - unit.GetCurrentMp()));
            if (amount <= 0) continue;
            unit.SetCurrentMp(unit.GetCurrentMp() + amount);
            unit.SetPerBattleChargeTyped(refundCooldownKey, now + m.RefundCooldownTu);
            unit.SetPerBattleChargeTyped(refundUsesKey, refundUses + 1);
        }
    }
    internal static void ClearReadiness(BattleUnitState unit)
    {
        if (unit == null) return;
        var charges = unit.GetPerBattleChargesTyped();
        if (charges.Count == 0) return;
        foreach (var key in charges.Keys)
            if (IsReadinessKey(key)) unit.RemovePerBattleChargeTyped(key);
    }

    internal static void PruneReadiness(BattleEquipmentAbilityRuntimeService owner, BattleUnitState unit)
    {
        if (unit == null) return;
        BattleEquipmentInsightRuntime.Prune(owner, unit);
        if (!unit.IsAlive()) { ClearReadiness(unit); return; }
        var charges = unit.GetPerBattleChargesTyped();
        if (charges.Count == 0) return;
        List<StringName> readinessKeys = null;
        foreach (var key in charges.Keys)
            if (IsReadinessKey(key)) (readinessKeys ??= new List<StringName>()).Add(key);
        if (readinessKeys == null) return;
        HashSet<StringName> active = null;
        foreach (var binding in owner.CollectActiveBindings(unit))
            foreach (var m in binding.Binding.GetProfiles<EquipmentSpellModifierDefinition>())
            {
                var source = new BattleEquipmentSpellSource(m, binding.Binding.BindingId, binding.Source.SourceEquipmentInstanceId, binding.Source.EffectiveInstanceKey);
                active ??= new HashSet<StringName>();
                active.Add(owner.GetOrCreateSpellStateKey(source, "followup"));
                active.Add(owner.GetOrCreateSpellStateKey(source, "casting"));
            }
        foreach (var key in readinessKeys)
            if (active == null || !active.Contains(key)) unit.RemovePerBattleChargeTyped(key);
    }

    private static bool IsReadinessKey(StringName key)
    {
        if (key is not null && key.IsEmpty) return false;
        string value = key.ToString();
        return value.StartsWith("spell::", StringComparison.Ordinal)
            && (value.EndsWith("::followup", StringComparison.Ordinal) || value.EndsWith("::casting", StringComparison.Ordinal));
    }

}
