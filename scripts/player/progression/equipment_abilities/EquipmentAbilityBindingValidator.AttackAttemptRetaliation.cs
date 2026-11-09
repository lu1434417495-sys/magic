using System;
using System.Collections.Generic;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateAttackAttemptRetaliations(
        EquipmentAbilityBindingImportModel binding,
        List<string> errors
    )
    {
        string bindingPath = EquipmentAbilityContentRegistry.BindingPath(binding);
        if (binding?.attack_attempt_retaliations == null)
        {
            EquipmentAbilityContentRegistry.AddError(errors,
                "EQA_ATTACK_ATTEMPT_RETALIATION_LIST_MISSING",
                $"{bindingPath}.attack_attempt_retaliations",
                "attack_attempt_retaliations must be a non-null list");
            return;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquipmentAttackAttemptRetaliationImportModel value in binding.attack_attempt_retaliations)
        {
            string reactionId = value?.reaction_id ?? "";
            string path = $"{bindingPath}.attack_attempt_retaliations[{reactionId}]";
            if (value == null)
            {
                EquipmentAbilityContentRegistry.AddError(errors,
                    "EQA_ATTACK_ATTEMPT_RETALIATION_NULL", path,
                    "attack-attempt retaliation entries must not be null");
                continue;
            }

            BattleSaveDcMode saveMode = BattleSaveContentRules.ToSaveDcMode(value.save_dc_mode);
            bool saveDcValid = saveMode switch
            {
                BattleSaveDcMode.Static => value.save_dc > 0
                    && value.save_dc_source_ability == "" && value.save_dc_bonus == 0,
                BattleSaveDcMode.CasterSpell => value.save_dc == 0
                    && BattleSaveContentRules.IsValidSaveAbility(value.save_dc_source_ability)
                    && value.save_dc_bonus >= 0,
                _ => false,
            };
            bool valid = !string.IsNullOrWhiteSpace(value.reaction_id)
                && ids.Add(value.reaction_id)
                && value.priority >= 0
                && value.radius > 0
                && BattleTypedNames.ToTargetFilter(value.target_team_filter) == BattleTargetFilter.Enemy
                && value.chance_basis_points > 0 && value.chance_basis_points <= 10_000
                && value.target_cooldown_tu > 0
                && saveDcValid
                && BattleSaveContentRules.IsValidSaveAbility(value.save_ability)
                && BattleSaveContentRules.IsValidSaveTag(value.save_tag)
                && value.damage_dice_count > 0 && value.damage_dice_count <= 64
                && value.damage_dice_sides > 1
                && (long)value.damage_dice_count * value.damage_dice_sides <= 10_000
                && DamageTagContentRules.ToDamageTagKind(value.damage_tag) != DamageTagKind.Unknown
                && value.half_damage_on_save_success;
            if (!valid)
            {
                EquipmentAbilityContentRegistry.AddError(errors,
                    "EQA_ATTACK_ATTEMPT_RETALIATION_INVALID", path,
                    "attack-attempt retaliation requires a unique id, enemy radius, 1..10000 chance, positive target cooldown, valid save, positive known-tag damage dice, and half damage on save success");
            }
        }
    }
}
