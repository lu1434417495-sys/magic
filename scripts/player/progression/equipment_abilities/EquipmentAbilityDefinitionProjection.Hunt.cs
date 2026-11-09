using System;
using System.Collections.Generic;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentHuntProfileDefinition> ProjectHuntProfiles(IReadOnlyList<EquipmentHuntProfileImportModel> values)
    {
        var result = new List<EquipmentHuntProfileDefinition>();
        foreach (var x in values ?? Array.Empty<EquipmentHuntProfileImportModel>())
            if (x != null) result.Add(new()
            {
                ProgressCapacity = x.progress_capacity,
                WeaponProgressGain = x.weapon_progress_gain,
                ControlProgressGain = x.control_progress_gain,
                ControlProgressStatusId = x.control_progress_status_id,
                RequiredProgress = x.required_progress,
                BonusOncePerRoot = x.bonus_once_per_root,
                CaptureCompleteCost = x.capture_complete_cost,
                CaptureCompleteDiceCount = x.capture_complete_dice_count,
                CaptureCompleteDiceCountLevel11 = x.capture_complete_dice_count_level_11,
                CaptureCompleteDiceCountLevel17 = x.capture_complete_dice_count_level_17,
                CaptureQuickCost = x.capture_quick_cost,
                CaptureQuickMaxHpPercent = x.capture_quick_max_hp_percent,
                CaptureQuickDiceCount = x.capture_quick_dice_count,
                CaptureQuickDiceCountLevel11 = x.capture_quick_dice_count_level_11,
                CaptureQuickDiceCountLevel17 = x.capture_quick_dice_count_level_17,
                CaptureBattleLimit = x.capture_battle_limit,
                CaptureAttackBonus = x.capture_attack_bonus,
                CaptureFirstWeaponStageOnly = x.capture_first_weapon_stage_only,
                RetargetRequiresCapture = x.retarget_requires_capture,
                RetargetExpiresAfterNextNormalAction = x.retarget_expires_after_next_normal_action,
                DesignateRange = x.designate_range,
                AlliedPreyKillHealDiceCount = x.allied_prey_kill_heal_dice_count,
                AlliedPreyKillHealDiceSides = x.allied_prey_kill_heal_dice_sides,
                AttackReplacementGroup = x.attack_replacement_group,
                PeriodicHealingDisplayName = x.periodic_healing_display_name,
                ProfileId = x.profile_id,
                LogicalGroupId = x.logical_group_id,
                MarkBindingId = x.mark_binding_id,
                MarkStateKey = x.mark_state_key,
                DesignateSkillId = x.designate_skill_id,
                FormStatusId = x.form_status_id,
                MarkDurationTu = x.mark_duration_tu,
                AttackBonus = x.attack_bonus,
                SpecializedAttackBonus = x.specialized_attack_bonus,
                SpecializedCreatureTag = x.specialized_creature_tag,
                BonusDiceCount = x.bonus_dice_count,
                DiceCountLevel11 = x.dice_count_level_11,
                DiceCountLevel17 = x.dice_count_level_17,
                SpecializedBonusDiceCount = x.specialized_bonus_dice_count,
                BonusDiceSides = x.bonus_dice_sides,
                BonusDamageType = x.bonus_damage_type,
                BonusReplacementGroup = x.bonus_replacement_group,
                BonusPriority = x.bonus_priority,
                AddPerceptionModifier = x.add_perception_modifier,
                SilverPhysicalVsSpecialized = x.silver_physical_vs_specialized,
                PeriodicHealingStatusId = x.periodic_healing_status_id,
                PeriodicHealingMultiplierPercent = x.periodic_healing_multiplier_percent,
                SpecializedPeriodicHealingMultiplierPercent = x.specialized_periodic_healing_multiplier_percent,
                WoundDurationTu = x.wound_duration_tu,
                GrantRetargetToken = x.grant_retarget_token,
                RetargetPolicy = x.retarget_policy == "preserve_mark_expiry"
                    ? EquipmentHuntRetargetPolicyKind.PreserveMarkExpiry : EquipmentHuntRetargetPolicyKind.NextNormalAction,
                RetargetTokenDurationTu = x.retarget_token_duration_tu,
                RequirePersonalObservation = x.require_personal_observation,
                ConditionalArmorClassBonus = x.conditional_armor_class_bonus,
                LowestVisibleHpAttackBonus = x.lowest_visible_hp_attack_bonus,
                AlliedPreyAttackBonus = x.allied_prey_attack_bonus,
                AuraRadius = x.aura_radius,
            });
        return result.AsReadOnly();
    }
}
