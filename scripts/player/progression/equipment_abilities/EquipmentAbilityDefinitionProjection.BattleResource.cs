using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentBattleResourceProfileDefinition> ProjectBattleResourceProfiles(IReadOnlyList<EquipmentBattleResourceProfileImportModel> values)
    {
        var result = new List<EquipmentBattleResourceProfileDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentBattleResourceProfileImportModel>())
        {
            result.Add(new EquipmentBattleResourceProfileDefinition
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
                Actions = ProjectBattleResourceActions(value.actions),
            });
        }
        return result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentBattleResourceActionDefinition> ProjectBattleResourceActions(IReadOnlyList<EquipmentBattleResourceActionImportModel> values)
    {
        var result = new List<EquipmentBattleResourceActionDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentBattleResourceActionImportModel>())
        {
            result.Add(new EquipmentBattleResourceActionDefinition
            {
                GrantedActionId = value.granted_action_id,
                Kind = ParseBattleResourceActionKind(value.kind),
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
            });
        }
        return result.AsReadOnly();
    }
    private static IReadOnlyList<EquipmentNormalWeaponHitBonusDefinition> ProjectNormalWeaponHitBonuses(IReadOnlyList<EquipmentNormalWeaponHitBonusImportModel> values)
    {
        var result = new List<EquipmentNormalWeaponHitBonusDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentNormalWeaponHitBonusImportModel>())
        {
            result.Add(new EquipmentNormalWeaponHitBonusDefinition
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
            });
        }
        return result.AsReadOnly();
    }
    private static EquipmentBattleResourceActionKind ParseBattleResourceActionKind(string value) => value switch
    {
        "gain" => EquipmentBattleResourceActionKind.Gain,
        "temporary_hit_points" => EquipmentBattleResourceActionKind.TemporaryHitPoints,
        "movement_preparation" => EquipmentBattleResourceActionKind.MovementPreparation,
        "damage" => EquipmentBattleResourceActionKind.Damage,
        "overdrive" => EquipmentBattleResourceActionKind.Overdrive,
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };
}
