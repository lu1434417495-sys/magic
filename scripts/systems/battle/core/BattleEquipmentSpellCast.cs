using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleEquipmentSpellSource(
    EquipmentSpellModifierDefinition Modifier, StringName BindingId, StringName InstanceId,
    StringName EffectiveInstanceKey, StringName GearSetId = default)
{
    internal StringName StateKey(string purpose) => $"spell::{EffectiveInstanceKey}::{BindingId}::{Modifier.ModifierId}::{purpose}";
}

internal sealed class BattleEquipmentSpellCast : IBattleUnitStateComponent
{
    private static readonly StringName EmptyStringName = new("");

    string IBattleUnitStateComponent.ComponentKey => "equipment_spell_cast";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentSpellCast = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() { }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal IReadOnlyList<BattleTemporarySkillObservationFact> TemporarySkillObservations = Array.Empty<BattleTemporarySkillObservationFact>();
    internal bool CanProvideTemporaryObservation;
    internal int ObservationSkillLevel;
    internal StringName SkillId = EmptyStringName;
    internal bool IsSpell;
    internal bool IsEquipmentTriggered;
    internal bool IsDirectSpell;
    internal HashSet<StringName> Tags = new();
    internal HashSet<StringName> DirectTags = new();
    internal IReadOnlyList<CombatEffectDefinition> HostilePrimaryEffects = Array.Empty<CombatEffectDefinition>();
    internal IReadOnlyList<BattleEquipmentSpellSource> Sources = Array.Empty<BattleEquipmentSpellSource>();
    internal HashSet<StringName> ReadySources = new();
    internal HashSet<StringName> DamagedEnemies = new();
    internal HashSet<StringName> BonusTargets = new();
    internal StringName OptionalModifierId = EmptyStringName;
    internal StringName PreparedModifierId = EmptyStringName;
    internal int PreparedBaseMpCost;
    internal int PaidMp;
    internal int FrozenWillpowerModifier;
    internal int CastingReductionTu;
    internal int TeleportDamagePercent;
    internal string TeleportEmpowermentSource = "";
    internal bool Committed;
    internal bool ResolutionCompleted;
    internal bool CompletionSettled;
    internal StringName InsightRequestedTargetId = EmptyStringName;
    internal StringName InsightTargetId = EmptyStringName;
    internal CombatEffectDefinition InsightEffect;
    internal int InsightEffectIndex = -1;
    internal EquipmentSpellModifierDefinition InsightProfile;
    internal bool InsightFrozen;
    internal bool InsightConsumed;
    internal bool InsightSaveAttempted;
    internal HashSet<StringName> InsightAffectedTargets = new();

    internal BattleEquipmentSpellCast Clone() => new()
    {
        TemporarySkillObservations = new List<BattleTemporarySkillObservationFact>(TemporarySkillObservations).AsReadOnly(),
        CanProvideTemporaryObservation = CanProvideTemporaryObservation, ObservationSkillLevel = ObservationSkillLevel,
        SkillId = SkillId, IsSpell = IsSpell, IsEquipmentTriggered = IsEquipmentTriggered, IsDirectSpell = IsDirectSpell,
        Tags = new(Tags), DirectTags = new(DirectTags), HostilePrimaryEffects = new List<CombatEffectDefinition>(HostilePrimaryEffects).AsReadOnly(), Sources = new List<BattleEquipmentSpellSource>(Sources).AsReadOnly(), ReadySources = new(ReadySources),
        DamagedEnemies = new(DamagedEnemies), BonusTargets = new(BonusTargets),
        OptionalModifierId = OptionalModifierId, PaidMp = PaidMp, FrozenWillpowerModifier = FrozenWillpowerModifier,
        PreparedModifierId = PreparedModifierId, PreparedBaseMpCost = PreparedBaseMpCost,
        CastingReductionTu = CastingReductionTu, Committed = Committed, ResolutionCompleted = ResolutionCompleted,
        TeleportDamagePercent = TeleportDamagePercent, TeleportEmpowermentSource = TeleportEmpowermentSource,
        CompletionSettled = CompletionSettled, InsightRequestedTargetId = InsightRequestedTargetId,
        InsightTargetId = InsightTargetId, InsightEffect = InsightEffect, InsightEffectIndex = InsightEffectIndex, InsightProfile = InsightProfile,
        InsightFrozen = InsightFrozen, InsightConsumed = InsightConsumed,
        InsightSaveAttempted = InsightSaveAttempted,
        InsightAffectedTargets = new(InsightAffectedTargets),
    };

    internal Dictionary<string, object> ToPlainSnapshot()
    {
        var sources = new List<object>();
        foreach (var source in Sources)
            sources.Add(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["binding_id"] = source.BindingId.ToString(),
                ["instance_id"] = source.InstanceId.ToString(),
                ["effective_instance_key"] = source.EffectiveInstanceKey.ToString(),
                ["gear_set_id"] = source.GearSetId?.ToString() ?? "",
                ["modifier_id"] = source.Modifier.ModifierId.ToString(),
                ["insight_duration_tu"] = source.Modifier.InsightDurationTu,
                ["insight_save_penalty"] = source.Modifier.InsightSavePenalty,
                ["insight_equipment_skill_ids"] = Strings(new HashSet<StringName>(source.Modifier.InsightEquipmentSkillIds)),
                ["refund_trigger"] = source.Modifier.RefundTrigger.ToString(),
                ["damage_tag"] = source.Modifier.DamageTag.ToString(),
                ["qualified_damage_tags_any"] = Strings(new HashSet<StringName>(source.Modifier.QualifiedDamageTagsAny)),
                ["qualified_effect_categories_any"] = Strings(new HashSet<StringName>(source.Modifier.QualifiedEffectCategoriesAny)),
                ["attack_bonus"] = source.Modifier.AttackBonus,
                ["dynamic_save_dc_bonus"] = source.Modifier.DynamicSaveDcBonus,
                ["damage_save_only"] = source.Modifier.DamageSaveOnly,
                ["damage_percent_bonus"] = source.Modifier.DamagePercentBonus,
                ["direct_heal_percent_bonus"] = source.Modifier.DirectHealPercentBonus,
                ["mp_cost_reduction_percent"] = source.Modifier.MpCostReductionPercent,
                ["main_damage_flat_bonus"] = source.Modifier.MainDamageFlatBonus,
                ["main_damage_dice_count"] = source.Modifier.MainDamageDiceCount,
                ["main_damage_dice_sides"] = source.Modifier.MainDamageDiceSides,
                ["followup_damage_dice_count"] = source.Modifier.FollowupDamageDiceCount,
                ["followup_damage_dice_sides"] = source.Modifier.FollowupDamageDiceSides,
                ["followup_duration_tu"] = source.Modifier.FollowupDurationTu,
                ["next_cast_reduction_tu"] = source.Modifier.NextCastReductionTu,
                ["next_cast_duration_tu"] = source.Modifier.NextCastDurationTu,
                ["refund_paid_mp_percent"] = source.Modifier.RefundPaidMpPercent,
                ["refund_min_damaged_enemies"] = source.Modifier.RefundMinDamagedEnemies,
                ["refund_max_mp"] = source.Modifier.RefundMaxMp,
                ["refund_cap_kind"] = source.Modifier.RefundCapKind.ToString(),
                ["refund_cooldown_tu"] = source.Modifier.RefundCooldownTu,
                ["refund_max_uses_per_battle"] = source.Modifier.RefundMaxUsesPerBattle,
                ["optional_damage_dice_count"] = source.Modifier.OptionalDamageDiceCount,
                ["optional_damage_dice_sides"] = source.Modifier.OptionalDamageDiceSides,
                ["optional_uses_per_day"] = source.Modifier.OptionalUsesPerDay,
                ["ignore_half_resistance"] = source.Modifier.IgnoreHalfResistance,
                ["optional_usage_key"] = source.Modifier.OptionalUsageKey.ToString(),
                ["prepared_mp_cost_reduction_percent"] = source.Modifier.PreparedMpCostReductionPercent,
                ["prepared_max_uses_per_battle"] = source.Modifier.PreparedMaxUsesPerBattle,
                ["prepared_usage_key"] = source.Modifier.PreparedUsageKey.ToString(),
                ["completed_paid_spell_temporary_hp_amount"] = source.Modifier.CompletedPaidSpellTemporaryHpAmount,
                ["completed_paid_spell_temporary_hp_duration_tu"] = source.Modifier.CompletedPaidSpellTemporaryHpDurationTu,
                ["completed_paid_spell_temporary_hp_max_uses_per_battle"] = source.Modifier.CompletedPaidSpellTemporaryHpMaxUsesPerBattle,
                ["completed_paid_spell_temporary_hp_usage_key"] = source.Modifier.CompletedPaidSpellTemporaryHpUsageKey.ToString(),
            });
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["temporary_skill_observations"] = ObservationSnapshot(),
            ["can_provide_temporary_observation"] = CanProvideTemporaryObservation, ["observation_skill_level"] = ObservationSkillLevel,
            ["skill_id"] = SkillId.ToString(), ["is_spell"] = IsSpell,
            ["is_direct_spell"] = IsDirectSpell, ["is_equipment_triggered"] = IsEquipmentTriggered, ["sources"] = sources,
            ["tags"] = Strings(Tags), ["direct_tags"] = Strings(DirectTags), ["ready_sources"] = Strings(ReadySources),
            ["damaged_enemies"] = Strings(DamagedEnemies), ["bonus_targets"] = Strings(BonusTargets),
            ["optional_modifier_id"] = OptionalModifierId.ToString(), ["paid_mp"] = PaidMp,
            ["prepared_modifier_id"] = PreparedModifierId.ToString(), ["prepared_base_mp_cost"] = PreparedBaseMpCost,
            ["frozen_willpower_modifier"] = FrozenWillpowerModifier,
            ["casting_reduction_tu"] = CastingReductionTu, ["committed"] = Committed, ["resolution_completed"] = ResolutionCompleted,
            ["teleport_damage_percent"] = TeleportDamagePercent, ["teleport_empowerment_source"] = TeleportEmpowermentSource,
            ["completion_settled"] = CompletionSettled,
            ["insight_requested_target_id"] = InsightRequestedTargetId.ToString(),
            ["insight_target_id"] = InsightTargetId.ToString(),
            ["insight_effect"] = EffectSnapshot(InsightEffect),
            ["insight_effect_index"] = InsightEffectIndex,
            ["insight_frozen"] = InsightFrozen, ["insight_consumed"] = InsightConsumed,
            ["insight_save_attempted"] = InsightSaveAttempted,
            ["insight_affected_targets"] = Strings(InsightAffectedTargets),
            ["hostile_primary_effects"] = EffectSnapshots(),
        };
    }

    private List<object> ObservationSnapshot()
    {
        var facts = new List<object>();
        foreach (var fact in TemporarySkillObservations) facts.Add(new Dictionary<string, object>
        { ["observer_id"] = fact.ObserverId.ToString(), ["skill_id"] = fact.SkillId.ToString(),
            ["level"] = fact.Level, ["observed_at_tu"] = fact.ObservedAtTu });
        return facts;
    }

    private List<object> EffectSnapshots()
    {
        var result = new List<object>();
        foreach (var effect in HostilePrimaryEffects) result.Add(EffectSnapshot(effect));
        return result;
    }

    private static object EffectSnapshot(CombatEffectDefinition effect) => effect == null ? null :
        new Dictionary<string, object>
        {
            ["kind"] = effect.EffectType?.ToString() ?? "", ["damage_tag"] = effect.DamageTag?.ToString() ?? "",
            ["categories"] = Strings(new HashSet<StringName>(effect.EffectCategories)),
            ["status"] = effect.StatusId?.ToString() ?? "", ["save_failure_status"] = effect.SaveFailureStatusId?.ToString() ?? "",
            ["save_ability"] = effect.SaveAbility?.ToString() ?? "", ["save_dc_mode"] = effect.SaveDcMode?.ToString() ?? "",
            ["save_dc"] = effect.SaveDc, ["save_dc_bonus"] = effect.SaveDcBonus,
        };

    private static List<object> Strings(HashSet<StringName> values)
    {
        var sorted = new List<string>();
        foreach (var value in values) sorted.Add(value.ToString());
        sorted.Sort(StringComparer.Ordinal);
        var result = new List<object>();
        foreach (var value in sorted) result.Add(value);
        return result;
    }

    internal bool Applies(EquipmentSpellModifierDefinition m, StringName tag) =>
        IsSpell && (m.DamageTag == null || m.DamageTag.IsEmpty || m.DamageTag == tag);
    internal int DirectHealBonus()
    {
        if (!IsSpell || IsEquipmentTriggered) return 0;
        int bonus = 0;
        foreach (var source in Sources)
            bonus = Math.Max(bonus, source.Modifier.DirectHealPercentBonus);
        return bonus;
    }

    internal int DamageBonus(StringName tag)
    {
        int value = 0;
        foreach (var source in Sources)
            if (Applies(source.Modifier, tag)) value = Math.Max(value, source.Modifier.DamagePercentBonus);
        return value + (IsSpell && IsDirectSpell ? TeleportDamagePercent : 0);
    }
    internal bool IgnoresHalf(StringName tag)
    {
        foreach (var source in Sources)
            if (Applies(source.Modifier, tag) && source.Modifier.IgnoreHalfResistance) return true;
        return false;
    }
    internal int SaveBonus(CombatEffectDefinition effect)
    {
        int value = 0;
        foreach (var source in Sources)
            if (IsSpell && BattleEquipmentSpellEffectRules.Matches(source.Modifier, effect)
                && (!source.Modifier.DamageSaveOnly || effect?.EffectKind == BattleEffectKind.Damage))
                value += source.Modifier.DynamicSaveDcBonus;
        return value;
    }
    internal int MpCost(int cost)
    {
        int normal = NormalMpCost(cost);
        if (!IsSpell || IsEquipmentTriggered || PreparedModifierId == null || PreparedModifierId.IsEmpty || normal <= 0) return normal;
        foreach (var source in Sources)
            if (source.Modifier.ModifierId == PreparedModifierId && source.Modifier.PreparedMpCostReductionPercent > 0)
                return Math.Max(1, (int)(((long)normal * (100 - source.Modifier.PreparedMpCostReductionPercent) + 99) / 100));
        return normal;
    }

    internal int NormalMpCost(int cost)
    {
        int reduction = 0;
        foreach (var source in Sources)
            if (IsSpell && (BattleEquipmentSpellEffectRules.HasUnion(source.Modifier)
                    ? BattleEquipmentSpellEffectRules.AllHostileMatch(source.Modifier, HostilePrimaryEffects)
                    : source.Modifier.DamageTag == null || source.Modifier.DamageTag.IsEmpty || Tags.Contains(source.Modifier.DamageTag)))
                reduction = Math.Max(reduction, source.Modifier.MpCostReductionPercent);
        return cost <= 0 ? 0 : Math.Max(1, (int)(((long)cost * (100 - reduction) + 99) / 100));
    }
}

public partial class BattleUnitState
{
    // Command-local snapshot. Pending casts retain their own clone; it is never shared with a preview branch.
    internal BattleEquipmentSpellCast EquipmentSpellCast { get; set; }
}

