using System;
using System.Collections.Generic;
using Godot;

internal readonly record struct BattleEquipmentSpellSource(
    EquipmentSpellModifierDefinition Modifier, StringName BindingId, StringName InstanceId,
    StringName EffectiveInstanceKey)
{
    internal StringName StateKey(string purpose) => $"spell::{EffectiveInstanceKey}::{BindingId}::{Modifier.ModifierId}::{purpose}";
}

internal sealed class BattleEquipmentSpellCast
{
    internal StringName SkillId;
    internal bool IsSpell;
    internal bool IsEquipmentTriggered;
    internal bool IsDirectSpell;
    internal HashSet<StringName> Tags = new();
    internal HashSet<StringName> DirectTags = new();
    internal IReadOnlyList<BattleEquipmentSpellSource> Sources = Array.Empty<BattleEquipmentSpellSource>();
    internal HashSet<StringName> ReadySources = new();
    internal HashSet<StringName> DamagedEnemies = new();
    internal HashSet<StringName> BonusTargets = new();
    internal StringName OptionalModifierId = "";
    internal int PaidMp;
    internal int CastingReductionTu;
    internal bool Committed;
    internal bool ResolutionCompleted;

    internal BattleEquipmentSpellCast Clone() => new()
    {
        SkillId = SkillId, IsSpell = IsSpell, IsEquipmentTriggered = IsEquipmentTriggered, IsDirectSpell = IsDirectSpell,
        Tags = new(Tags), DirectTags = new(DirectTags), Sources = Sources, ReadySources = new(ReadySources),
        DamagedEnemies = new(DamagedEnemies), BonusTargets = new(BonusTargets),
        OptionalModifierId = OptionalModifierId, PaidMp = PaidMp,
        CastingReductionTu = CastingReductionTu, Committed = Committed, ResolutionCompleted = ResolutionCompleted,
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
                ["modifier_id"] = source.Modifier.ModifierId.ToString(),
                ["damage_tag"] = source.Modifier.DamageTag.ToString(),
                ["attack_bonus"] = source.Modifier.AttackBonus,
                ["dynamic_save_dc_bonus"] = source.Modifier.DynamicSaveDcBonus,
                ["damage_save_only"] = source.Modifier.DamageSaveOnly,
                ["damage_percent_bonus"] = source.Modifier.DamagePercentBonus,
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
                ["refund_cooldown_tu"] = source.Modifier.RefundCooldownTu,
                ["refund_max_uses_per_battle"] = source.Modifier.RefundMaxUsesPerBattle,
                ["optional_damage_dice_count"] = source.Modifier.OptionalDamageDiceCount,
                ["optional_damage_dice_sides"] = source.Modifier.OptionalDamageDiceSides,
                ["optional_uses_per_day"] = source.Modifier.OptionalUsesPerDay,
                ["ignore_half_resistance"] = source.Modifier.IgnoreHalfResistance,
                ["optional_usage_key"] = source.Modifier.OptionalUsageKey.ToString(),
            });
        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["skill_id"] = SkillId.ToString(), ["is_spell"] = IsSpell,
            ["is_direct_spell"] = IsDirectSpell, ["is_equipment_triggered"] = IsEquipmentTriggered, ["sources"] = sources,
            ["tags"] = Strings(Tags), ["direct_tags"] = Strings(DirectTags), ["ready_sources"] = Strings(ReadySources),
            ["damaged_enemies"] = Strings(DamagedEnemies), ["bonus_targets"] = Strings(BonusTargets),
            ["optional_modifier_id"] = OptionalModifierId.ToString(), ["paid_mp"] = PaidMp,
            ["casting_reduction_tu"] = CastingReductionTu, ["committed"] = Committed, ["resolution_completed"] = ResolutionCompleted,
        };
    }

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
        IsSpell && (m.DamageTag == "" || m.DamageTag == tag);
    internal int DamageBonus(StringName tag)
    {
        int value = 0;
        foreach (var source in Sources)
            if (Applies(source.Modifier, tag)) value = Math.Max(value, source.Modifier.DamagePercentBonus);
        return value;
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
            if (Applies(source.Modifier, effect?.DamageTag ?? new StringName(""))
                && (!source.Modifier.DamageSaveOnly || effect?.EffectKind == BattleEffectKind.Damage))
                value += source.Modifier.DynamicSaveDcBonus;
        return value;
    }
    internal int MpCost(int cost)
    {
        int reduction = 0;
        foreach (var source in Sources)
            if (IsSpell && (source.Modifier.DamageTag == "" || Tags.Contains(source.Modifier.DamageTag)))
                reduction = Math.Max(reduction, source.Modifier.MpCostReductionPercent);
        return cost <= 0 ? 0 : Math.Max(1, (int)(((long)cost * (100 - reduction) + 99) / 100));
    }
}

public partial class BattleUnitState
{
    // Command-local snapshot. Pending casts retain their own clone; it is never shared with a preview branch.
    internal BattleEquipmentSpellCast EquipmentSpellCast { get; set; }
}

