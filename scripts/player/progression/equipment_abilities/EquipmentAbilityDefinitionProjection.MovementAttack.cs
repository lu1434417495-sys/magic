using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentMovementAttackProfileDefinition> ProjectMovementAttackProfiles(IReadOnlyList<EquipmentMovementAttackProfileImportModel> values)
    {
        if (values == null || values.Count == 0)
            return Array.Empty<EquipmentMovementAttackProfileDefinition>();
        var result = new List<EquipmentMovementAttackProfileDefinition>();
        foreach (var v in values)
        {
            if (v == null)
                continue;
            result.Add(new EquipmentMovementAttackProfileDefinition
            {
                ProfileId = v.profile_id ?? "",
                GroupId = v.group_id ?? "",
                ReplacementPriority = v.replacement_priority,
                MinSteps = v.min_steps,
                DiceSides = v.dice_sides,
                AgilityModifierMultiplier = v.agility_modifier_multiplier,
                DamageTag = v.damage_tag ?? "",
                RequiredStatusId = v.required_status_id ?? "",
                PreservePreparationSkillId = v.preserve_preparation_skill_id ?? "",
                AllowLockedMovement = v.allow_locked_movement,
                BleedStatusId = v.bleed_status_id ?? "",
                BleedStraightSteps = v.bleed_straight_steps,
                BleedDurationTu = v.bleed_duration_tu,
                BleedTickIntervalTu = v.bleed_tick_interval_tu,
                BleedDiceCount = v.bleed_dice_count,
                BleedDiceSides = v.bleed_dice_sides,
                BleedCooldownTu = v.bleed_cooldown_tu,
                SideStepSkillId = v.side_step_skill_id ?? "",
                FollowupSkillId = v.followup_skill_id ?? "",
                FormActivationSkillId = v.form_activation_skill_id ?? "",
                MaxFollowups = v.max_followups,
                MaxBonusMoveDistance = v.max_bonus_move_distance,
                LevelDiceSteps = Array.AsReadOnly(
                    (v.level_dice_steps ?? Array.Empty<EquipmentAbilityAmbushLevelStepImportModel>())
                        .Where(s => s != null)
                        .Select(s => new EquipmentAbilityAmbushLevelStep(s.MinCharacterLevel, s.DiceCount))
                        .ToArray()
                ),
            });
        }
        return result.Count == 0
            ? Array.Empty<EquipmentMovementAttackProfileDefinition>()
            : result.AsReadOnly();
    }
}
