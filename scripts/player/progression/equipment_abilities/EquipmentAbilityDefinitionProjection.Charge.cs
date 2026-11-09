using System;
using System.Collections.Generic;
using Godot;
internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentChargeProfileDefinition> ProjectChargeProfiles(IReadOnlyList<EquipmentChargeProfileImportModel> values)
    {
        var result = new List<EquipmentChargeProfileDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentChargeProfileImportModel>())
        {
            result.Add(new EquipmentChargeProfileDefinition
            {
                ProfileId = value.profile_id,
                PoolId = value.pool_id,
                Capacity = value.capacity,
                InitialTokens = value.initial_tokens,
                MoveMinDistance = value.move_min_distance,
                MoveCooldownTu = value.move_cooldown_tu,
                IncomingDamageTag = value.incoming_damage_tag,
                GainOnHpDamage = value.gain_on_hp_damage,
                AbsorbChanceBasisPoints = value.absorb_chance_basis_points,
                AllowsDischarge = value.allows_discharge,
                DischargeDiceCount = value.discharge_dice_count,
                DischargeDiceSides = value.discharge_dice_sides,
                DischargeDamageTag = value.discharge_damage_tag,
            });
        }
        return result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentMeleeBurstDefinition> ProjectMeleeBursts(IReadOnlyList<EquipmentMeleeBurstImportModel> values)
    {
        var result = new List<EquipmentMeleeBurstDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentMeleeBurstImportModel>())
        {
            EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period, out var period);
            result.Add(new EquipmentMeleeBurstDefinition
            {
                ModifierId = value.modifier_id,
                DamageTag = value.damage_tag,
                DiceCount = value.dice_count,
                DiceSides = value.dice_sides,
                UsageKey = value.usage_key,
                UsagePeriod = period,
                MaxUses = value.max_uses,
            });
        }
        return result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentDamageResonanceDefinition> ProjectDamageResonances(IReadOnlyList<EquipmentDamageResonanceImportModel> values)
    {
        var result = new List<EquipmentDamageResonanceDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentDamageResonanceImportModel>())
        {
            result.Add(new EquipmentDamageResonanceDefinition
            {
                ModifierId = value.modifier_id,
                ParentDamageTag = value.parent_damage_tag,
                DamageTag = value.damage_tag,
                DiceCount = value.dice_count,
                DiceSides = value.dice_sides,
                EnvironmentTag = value.environment_tag,
            });
        }
        return result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentTemporalProfileDefinition> ProjectTemporalProfiles(IReadOnlyList<EquipmentTemporalProfileImportModel> values)
    {
        var result = new List<EquipmentTemporalProfileDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentTemporalProfileImportModel>())
        {
            result.Add(new EquipmentTemporalProfileDefinition
            {
                ProfileId = value.profile_id,
                RequiredStatusId = value.required_status_id,
                InitialActionProgress = value.initial_action_progress,
                RefillChargePoolId = value.refill_charge_pool_id,
                RefillOnSkillId = value.refill_on_skill_id,
                PreparedMoveSkillId = value.prepared_move_skill_id,
                PreparedMoveBonus = value.prepared_move_bonus,
                MovementCapacityBonus = value.movement_capacity_bonus,
                EnvironmentTag = value.environment_tag,
                ReplacementGroupId = value.replacement_group_id,
                DamageAuraRadius = value.damage_aura_radius,
                DamageAuraDiceCount = value.damage_aura_dice_count,
                DamageAuraDiceSides = value.damage_aura_dice_sides,
                DamageAuraTag = value.damage_aura_tag,
                DamageAuraIntervalTu = value.damage_aura_interval_tu,
            });
        }
        return result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentExplorationModifierDefinition> ProjectExplorationModifiers(IReadOnlyList<EquipmentExplorationModifierImportModel> values)
    {
        var result = new List<EquipmentExplorationModifierDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentExplorationModifierImportModel>())
        {
            result.Add(new EquipmentExplorationModifierDefinition
            {
                RequiredTargetCreatureTag = value.required_target_creature_tag,
                ModifierId = value.modifier_id,
                Kind = value.kind,
                CheckKind = value.check_kind,
                Bonus = value.bonus,
                EnvironmentTag = value.environment_tag,
                ReplacementGroupId = value.replacement_group_id,
            });
        }
        return result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentSaveModifierDefinition> ProjectSaveModifiers(IReadOnlyList<EquipmentSaveModifierImportModel> values)
    {
        var result = new List<EquipmentSaveModifierDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentSaveModifierImportModel>())
        {
            EquipmentAbilityUsagePeriodKinds.TryParse(value.usage_period, out var period);
            result.Add(new EquipmentSaveModifierDefinition
            {
                ModifierId = value.modifier_id,
                RequiredDamageTags = CopyStringNames(value.required_damage_tags),
                RequiredSaveTags = CopyStringNames(value.required_save_tags),
                SourceTeamFilter = value.source_team_filter,
                GrantAdvantage = value.grant_advantage,
                RerollOnFailure = value.reroll_on_failure,
                Priority = value.priority,
                UsagePeriod = period,
                MaxUses = value.max_uses,
            });
        }
        return result.AsReadOnly();
    }
}
