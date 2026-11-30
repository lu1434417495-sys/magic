using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal readonly record struct BattleEquipmentImmunityRecoveryTier(
    EquipmentImmunityRecoveryDefinition Definition, MitigationTierKind Tier);

public partial class BattleDamageResolver
{
    internal bool HasImmunityRecoveryPreview(BattleState state, IEnumerable<StringName> targetIds = null)
    {
        if (state == null || _equipment_ability_damage_query == null) return false;
        var targets = targetIds == null ? null : new HashSet<StringName>(targetIds);
        return state.EnumerateUnitsReadOnly().Any(unit => unit.IsAlive() && (targets == null || targets.Contains(unit.unit_id))
            && _equipment_ability_damage_query.CollectImmunityRecoveries(unit).Count > 0);
    }

    private IReadOnlyList<BattleEquipmentImmunityRecoveryTier> BuildImmunityRecoveryTiers(
        BattleUnitState target, StringName tag, IReadOnlyList<MitigationSourceResult> halves,
        IReadOnlyList<MitigationSourceResult> doubles, IReadOnlyList<MitigationSourceResult> immunities)
    {
        var result = new List<BattleEquipmentImmunityRecoveryTier>();
        foreach (var profile in _equipment_ability_damage_query?.CollectImmunityRecoveries(target)
            ?? Array.Empty<EquipmentImmunityRecoveryDefinition>())
        {
            if (profile.DamageTag != tag) continue;
            var removed = new HashSet<StringName>(profile.ImmunityBindingIds);
            if (!immunities.Any(s => s.EquipmentBindingId != "" && removed.Contains(s.EquipmentBindingId))
                || immunities.Any(s => s.EquipmentBindingId == "" || !removed.Contains(s.EquipmentBindingId)))
                continue;
            var tier = halves.Count > 0 && doubles.Count == 0 ? MitigationTierKind.Half
                : doubles.Count > 0 && halves.Count == 0 ? MitigationTierKind.Double : MitigationTierKind.Normal;
            result.Add(new(profile, tier));
        }
        return result.AsReadOnly();
    }

    // The tiers and fixed reductions come from the real component resolution. No
    // second damage roll, mitigation gate, conversion choice, shield spend or save.
    private void AccumulateImmunityPrevention(BattleUnitState target, BattleUnitState source,
        DamageResolutionContext context, DamageEventResult damage)
    {
        var packet = _defensePacket;
        if (packet == null || !ReferenceEquals(packet.Target, target)
            || !ReferenceEquals(packet.Context, context) || source == null || target == null
            || damage.MitigationTier != MitigationTierKind.Immune
            || damage.ConvertedDamageTag != null && damage.ConvertedDamageTag != ""
            || context?.DamageOriginKind is not (BattleDamageOriginKind.MainDirectEffect or BattleDamageOriginKind.TimelineUpkeep)
            || context.DamageApplicationHookOrigin?.IsEquipmentGenerated == true
            || source.SummonState?.SourceUnitId == target.unit_id
            || !BattleTargetTeamRules.IsUnitValidForFilter(source, target, "enemy")) return;
        foreach (var candidate in damage.ImmunityRecoveryTiers ?? Array.Empty<BattleEquipmentImmunityRecoveryTier>())
        {
            int adjusted = candidate.Tier == MitigationTierKind.Half ? damage.RolledDamage / 2 : damage.RolledDamage;
            int floor = damage.StanceReduction > 0
                && adjusted > Math.Max(damage.FixedMitigationTotal - damage.StanceReduction, 0) ? 1 : 0;
            int prevented = Math.Max(adjusted - damage.FixedMitigationTotal, floor);
            if (damage.SaveSuccess)
                prevented = damage.SavePartialApplied && !damage.SaveImmune ? prevented / 2 : 0;
            prevented = ApplyPostSaveVulnerability(prevented, candidate.Tier);
            if (!damage.ExcludeFromDefenseGuard)
                prevented = BattleEquipmentDefenseEventRules.Reduce(context.AttackAction?.DefenseEvent,
                    target, prevented, context.DamageOriginKind, commit: false);
            if (prevented <= 0) continue;
            string key = candidate.Definition.RecoveryId.ToString();
            if (packet.ImmunityRecoveries.TryGetValue(key, out var previous))
                prevented = (int)Math.Min((long)previous.Prevented + prevented, int.MaxValue);
            packet.ImmunityRecoveries[key] = (candidate.Definition, prevented);
        }
    }

    private void CompleteImmunityRecovery(DefensePacketFrame packet)
    {
        if (packet?.Target?.IsAlive() != true || packet.ImmunityRecoveryCompleted
            || packet.ImmunityRecoveries.Count == 0) return;
        packet.ImmunityRecoveryCompleted = true;
        int maxHp = Math.Max(packet.Target.attribute_snapshot?.GetValue(AttributeService.HP_MAX) ?? 0, 1);
        var activeRecoveries = new HashSet<StringName>((_equipment_ability_damage_query?.CollectImmunityRecoveries(packet.Target)
            ?? Array.Empty<EquipmentImmunityRecoveryDefinition>()).Select(value => value.RecoveryId));
        int baseHeal = 0;
        foreach (var value in packet.ImmunityRecoveries.Values)
        {
            if (!activeRecoveries.Contains(value.Definition.RecoveryId)) continue;
            int amount = (int)Math.Min((long)value.Prevented * value.Definition.MultiplierPercent / 100L, int.MaxValue);
            amount = Math.Min(amount, EquipmentHealingCapRules.ResolveCap(value.Definition.CapKind,
                value.Definition.MaxAmount, value.Definition.MaxHpPercentBasisPoints,
                value.Definition.MinimumCap, maxHp));
            baseHeal = Math.Max(baseHeal, amount);
        }
        int healed = packet.Target.ApplyHealing(BattleStatusModifierRules.ApplyHealMultiplier(packet.Target, baseHeal, BattleHealingOriginKind.DamageConversion), maxHp);
        if (healed <= 0) return;
        if (packet.Context?.IsPreview == true)
            packet.RecoveryPreviews.Add(new BattleEquipmentAbilityActionPreviewResult
            {
                ActionId = "immunity_recovery", ActionKind = "heal", Guaranteed = true,
                Applied = true, Supported = true, TriggerProbabilityBasisPoints = 10000,
                HealingGrants = new[] { new BattleEquipmentHealingGrantPreview(packet.Target.unit_id, healed, healed) },
            });
        packet.Context?.DamageApplicationHookBatch?.AddChangedUnitId(packet.Target.unit_id);
        if (packet.Context?.IsPreview != true)
            packet.Context?.DamageApplicationHookBatch?.AddLogLine($"{packet.Target.display_name} 将被免疫阻止的伤害转为 {healed} 点生命。");
    }
}
