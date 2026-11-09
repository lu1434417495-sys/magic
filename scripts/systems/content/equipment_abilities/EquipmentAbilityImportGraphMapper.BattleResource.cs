using System;
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentBattleResourceProfileImportModel FromDto(EquipmentBattleResourceProfileJsonDto value) => new()
    {
        profile_id = value.ProfileId,
        display_name = value.DisplayName,
        gear_set_id = value.GearSetId,
        pool_id = value.PoolId,
        capacity = value.Capacity,
        initial_amount = value.InitialAmount,
        gain_amount = value.GainAmount,
        gain_cooldown_tu = value.GainCooldownTu,
        form_required_trait_id = value.FormRequiredTraitId,
        form_status_id = value.FormStatusId,
        form_duration_tu = value.FormDurationTu,
        cooling_duration_tu = value.CoolingDurationTu,
        form_cost_reduction = value.FormCostReduction,
        minimum_cost = value.MinimumCost,
        form_temp_hp = value.FormTempHp,
        form_armor_class_bonus = value.FormArmorClassBonus,
        form_attack_bonus = value.FormAttackBonus,
        form_status_immunity_id = value.FormStatusImmunityId,
        actions = Map(value.Actions, static (item, _) => FromDto(item)),
    };
    internal static EquipmentBattleResourceProfileJsonDto ToDto(EquipmentBattleResourceProfileImportModel value) => new()
    {
        ProfileId = value.profile_id,
        DisplayName = value.display_name,
        GearSetId = value.gear_set_id,
        PoolId = value.pool_id,
        Capacity = value.capacity,
        InitialAmount = value.initial_amount,
        GainAmount = value.gain_amount,
        GainCooldownTu = value.gain_cooldown_tu,
        FormRequiredTraitId = value.form_required_trait_id,
        FormStatusId = value.form_status_id,
        FormDurationTu = value.form_duration_tu,
        CoolingDurationTu = value.cooling_duration_tu,
        FormCostReduction = value.form_cost_reduction,
        MinimumCost = value.minimum_cost,
        FormTempHp = value.form_temp_hp,
        FormArmorClassBonus = value.form_armor_class_bonus,
        FormAttackBonus = value.form_attack_bonus,
        FormStatusImmunityId = value.form_status_immunity_id,
        Actions = Map(value.actions, static (item, _) => ToDto(item)),
    };
    internal static EquipmentBattleResourceActionImportModel FromDto(EquipmentBattleResourceActionJsonDto value) => new()
    {
        granted_action_id = value.GrantedActionId,
        kind = value.Kind,
        required_trait_id = value.RequiredTraitId,
        resource_cost = value.ResourceCost,
        gain_amount = value.GainAmount,
        cooldown_tu = value.CooldownTu,
        upgrade_required_trait_id = value.UpgradeRequiredTraitId,
        amount = value.Amount,
        upgrade_amount = value.UpgradeAmount,
        duration_tu = value.DurationTu,
        range = value.Range,
        upgrade_range = value.UpgradeRange,
        move_bonus = value.MoveBonus,
    };
    internal static EquipmentBattleResourceActionJsonDto ToDto(EquipmentBattleResourceActionImportModel value) => new()
    {
        GrantedActionId = value.granted_action_id,
        Kind = value.kind,
        RequiredTraitId = value.required_trait_id,
        ResourceCost = value.resource_cost,
        GainAmount = value.gain_amount,
        CooldownTu = value.cooldown_tu,
        UpgradeRequiredTraitId = value.upgrade_required_trait_id,
        Amount = value.amount,
        UpgradeAmount = value.upgrade_amount,
        DurationTu = value.duration_tu,
        Range = value.range,
        UpgradeRange = value.upgrade_range,
        MoveBonus = value.move_bonus,
    };
    internal static EquipmentNormalWeaponHitBonusImportModel FromDto(EquipmentNormalWeaponHitBonusJsonDto value) => new()
    {
        profile_id = value.ProfileId ?? "",
        priority = value.Priority,
        dice_count = value.DiceCount,
        dice_sides = value.DiceSides,
        damage_tag = value.DamageTag ?? "",
        required_status_id = value.RequiredStatusId ?? "",
        required_trait_id = value.RequiredTraitId ?? "",
        ranged_only = value.RangedOnly,
        require_weapon_dice = value.RequireWeaponDice ?? true,
        replacement_group_id = value.ReplacementGroupId ?? "",
        minimum_height_advantage = value.MinimumHeightAdvantage,
        high_ground_dice_count = value.HighGroundDiceCount,
        mark_logical_group_id = value.MarkLogicalGroupId ?? "",
        marked_bonus_dice_count = value.MarkedBonusDiceCount,
    };
    internal static EquipmentNormalWeaponHitBonusJsonDto ToDto(EquipmentNormalWeaponHitBonusImportModel value) => new()
    {
        ProfileId = value.profile_id,
        Priority = value.priority,
        DiceCount = value.dice_count,
        DiceSides = value.dice_sides,
        DamageTag = value.damage_tag,
        RequiredStatusId = value.required_status_id,
        RequiredTraitId = value.required_trait_id,
        RangedOnly = value.ranged_only,
        RequireWeaponDice = value.require_weapon_dice,
        ReplacementGroupId = value.replacement_group_id,
        MinimumHeightAdvantage = value.minimum_height_advantage,
        HighGroundDiceCount = value.high_ground_dice_count,
        MarkLogicalGroupId = value.mark_logical_group_id,
        MarkedBonusDiceCount = value.marked_bonus_dice_count,
    };
}
