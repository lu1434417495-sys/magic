using System;
using System.Collections.Generic;
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentChargeProfileImportModel FromDto(EquipmentChargeProfileJsonDto value) => new()
    {
        profile_id = value.ProfileId,
        pool_id = value.PoolId,
        capacity = value.Capacity,
        initial_tokens = value.InitialTokens,
        move_min_distance = value.MoveMinDistance,
        move_cooldown_tu = value.MoveCooldownTu,
        incoming_damage_tag = value.IncomingDamageTag,
        gain_on_hp_damage = value.GainOnHpDamage,
        absorb_chance_basis_points = value.AbsorbChanceBasisPoints,
        allows_discharge = value.AllowsDischarge,
        discharge_dice_count = value.DischargeDiceCount,
        discharge_dice_sides = value.DischargeDiceSides,
        discharge_damage_tag = value.DischargeDamageTag,
    };
    internal static EquipmentChargeProfileJsonDto ToDto(EquipmentChargeProfileImportModel value) => new()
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
    };
    internal static EquipmentMeleeBurstImportModel FromDto(EquipmentMeleeBurstJsonDto value) => new()
    {
        modifier_id = value.ModifierId,
        damage_tag = value.DamageTag,
        dice_count = value.DiceCount,
        dice_sides = value.DiceSides,
        usage_key = value.UsageKey,
        usage_period = value.UsagePeriod,
        max_uses = value.MaxUses,
    };
    internal static EquipmentMeleeBurstJsonDto ToDto(EquipmentMeleeBurstImportModel value) => new()
    {
        ModifierId = value.modifier_id,
        DamageTag = value.damage_tag,
        DiceCount = value.dice_count,
        DiceSides = value.dice_sides,
        UsageKey = value.usage_key,
        UsagePeriod = value.usage_period,
        MaxUses = value.max_uses,
    };
    internal static EquipmentDamageResonanceImportModel FromDto(EquipmentDamageResonanceJsonDto value) => new()
    {
        modifier_id = value.ModifierId,
        parent_damage_tag = value.ParentDamageTag,
        damage_tag = value.DamageTag,
        dice_count = value.DiceCount,
        dice_sides = value.DiceSides,
        environment_tag = value.EnvironmentTag,
    };
    internal static EquipmentDamageResonanceJsonDto ToDto(EquipmentDamageResonanceImportModel value) => new()
    {
        ModifierId = value.modifier_id,
        ParentDamageTag = value.parent_damage_tag,
        DamageTag = value.damage_tag,
        DiceCount = value.dice_count,
        DiceSides = value.dice_sides,
        EnvironmentTag = value.environment_tag,
    };
    internal static EquipmentTemporalProfileImportModel FromDto(EquipmentTemporalProfileJsonDto value) => new()
    {
        profile_id = value.ProfileId,
        required_status_id = value.RequiredStatusId,
        initial_action_progress = value.InitialActionProgress,
        refill_charge_pool_id = value.RefillChargePoolId,
        refill_on_skill_id = value.RefillOnSkillId,
        prepared_move_skill_id = value.PreparedMoveSkillId,
        prepared_move_bonus = value.PreparedMoveBonus,
        movement_capacity_bonus = value.MovementCapacityBonus,
        environment_tag = value.EnvironmentTag,
        replacement_group_id = value.ReplacementGroupId,
        damage_aura_radius = value.DamageAuraRadius,
        damage_aura_dice_count = value.DamageAuraDiceCount,
        damage_aura_dice_sides = value.DamageAuraDiceSides,
        damage_aura_tag = value.DamageAuraTag,
        damage_aura_interval_tu = value.DamageAuraIntervalTu,
    };
    internal static EquipmentTemporalProfileJsonDto ToDto(EquipmentTemporalProfileImportModel value) => new()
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
    };
    internal static EquipmentExplorationModifierImportModel FromDto(EquipmentExplorationModifierJsonDto value) => new()
    {
        required_target_creature_tag = value.RequiredTargetCreatureTag ?? "",
        modifier_id = value.ModifierId,
        kind = value.Kind,
        check_kind = value.CheckKind,
        bonus = value.Bonus,
        environment_tag = value.EnvironmentTag,
        replacement_group_id = value.ReplacementGroupId ?? "",
    };
    internal static EquipmentExplorationModifierJsonDto ToDto(EquipmentExplorationModifierImportModel value) => new()
    {
        RequiredTargetCreatureTag = value.required_target_creature_tag,
        ModifierId = value.modifier_id,
        Kind = value.kind,
        CheckKind = value.check_kind,
        Bonus = value.bonus,
        EnvironmentTag = value.environment_tag,
        ReplacementGroupId = value.replacement_group_id,
    };
    internal static EquipmentSaveModifierImportModel FromDto(EquipmentSaveModifierJsonDto value) => new()
    {
        modifier_id = value.ModifierId,
        required_damage_tags = MapStringNames(value.RequiredDamageTags),
        required_save_tags = MapStringNames(value.RequiredSaveTags),
        source_team_filter = value.SourceTeamFilter,
        grant_advantage = value.GrantAdvantage,
        reroll_on_failure = value.RerollOnFailure,
        priority = value.Priority,
        usage_period = value.UsagePeriod,
        max_uses = value.MaxUses,
    };
    internal static EquipmentSaveModifierJsonDto ToDto(EquipmentSaveModifierImportModel value) => new()
    {
        ModifierId = value.modifier_id,
        RequiredDamageTags = MapStringNamesToText(value.required_damage_tags),
        RequiredSaveTags = MapStringNamesToText(value.required_save_tags),
        SourceTeamFilter = value.source_team_filter,
        GrantAdvantage = value.grant_advantage,
        RerollOnFailure = value.reroll_on_failure,
        Priority = value.priority,
        UsagePeriod = value.usage_period,
        MaxUses = value.max_uses,
    };
}
