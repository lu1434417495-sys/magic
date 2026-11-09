using System.Collections.Generic;

internal static class EquipmentAbilityAmbushValidator
{
    internal static void ValidateReaction(EquipmentAbilityReactionImportModel reaction, EquipmentAbilityActionImportModel action,
        string path, List<string> errors)
    {
        if (action?.payload is not AddDamageDiceActionPayloadImportModel payload || payload.ambush == null) return;
        if (reaction.trigger != "on_damage_roll" || reaction.timing != "before_damage" || reaction.cooldown_tu != 0
            || (!string.IsNullOrEmpty(reaction.once_scope) && reaction.once_scope != "none")
            || reaction.roll_gate != null || action.roll_gate != null || reaction.outcome_table != null)
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_AMBUSH_REACTION_INVALID", path,
                "ambush requires deterministic on_damage_roll/before_damage with its own accepted-action allowance; random gates and reaction scopes are unsupported");
        ValidateConditions(reaction.condition_group, path + ".reaction.condition_group", errors);
        ValidateConditions(action.condition_group, path + ".condition_group", errors);
    }

    private static void ValidateConditions(EquipmentAbilityConditionGroupImportModel group, string path, List<string> errors)
    {
        if (group == null) return;
        foreach (var condition in group.conditions)
            if (condition.kind != "has_status" || condition.payload is not HasStatusConditionPayloadImportModel status
                || status.subject != "source")
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_AMBUSH_CONDITION_INVALID", path,
                    "ambush commit conditions support only source has_status; target and event facts are unavailable at commit");
        foreach (var child in group.groups) ValidateConditions(child, path + ".groups", errors);
    }

    internal static void Validate(AddDamageDiceActionPayloadImportModel payload, string path, List<string> errors,
        EquipmentAbilityContentValidationContext context = null)
    {
        var ambush = payload.ambush;
        if (ambush == null) return;
        bool invalid = string.IsNullOrWhiteSpace(payload.replacement_group_id) || !payload.melee_only
            || payload.allow_equipment_triggered_skill || payload.once_per_command_target || payload.require_charge_opportunity
            || payload.subtract || payload.dice?.terms.Count != 1
            || (ambush.IgnoreAcceptedActionGroupConsumption && ambush.OncePerAcceptedAction)
            || ambush.AgilityModifierMultiplier < 0 || ambush.CompletionInvisibilityDurationTu < 0
            || ambush.CompletionInvisibilityDurationTu % 5 != 0
            || ((ambush.CompletionInvisibilityDurationTu > 0) != !string.IsNullOrWhiteSpace(ambush.CompletionEffectGroupId))
            || (ambush.CompletionInvisibilityDurationTu > 0 && !ambush.OncePerAcceptedAction);
        int previousLevel = 0;
        foreach (var step in ambush.LevelDiceSteps)
        {
            invalid |= step.MinCharacterLevel <= previousLevel || step.MinCharacterLevel > 20 || step.DiceCount <= 0;
            previousLevel = step.MinCharacterLevel;
        }
        if (ambush.LevelDiceSteps.Count > 0) invalid |= ambush.LevelDiceSteps[0].MinCharacterLevel != 1;
        bool hasStatus = !string.IsNullOrWhiteSpace(ambush.CompletionStatusId);
        invalid |= ambush.CompletionDurationTu < 0 || ambush.CompletionDurationTu % 5 != 0
            || ambush.CompletionAdditionalDurationTu < 0 || ambush.CompletionAdditionalDurationTu % 5 != 0
            || ambush.CompletionSaveDcBonus < 0
            || (hasStatus != (ambush.CompletionDurationTu > 0))
            || (!string.IsNullOrEmpty(ambush.CompletionAdditionalStatusId) != (ambush.CompletionAdditionalDurationTu > 0));
        if (hasStatus)
            invalid |= DamageTagContentRules.ToDamageTagKind(ambush.CompletionDamageTag) == DamageTagKind.Unknown
                || !BattleSaveContentRules.IsValidSaveAbility(ambush.CompletionSaveAbility)
                || !BattleSaveContentRules.IsValidSaveAbility(ambush.CompletionSaveDcSourceAbility)
                || string.IsNullOrWhiteSpace(ambush.CompletionSaveTag);
        else
            invalid |= ambush.CompletionDamageTag != "" || ambush.CompletionSaveAbility != ""
                || ambush.CompletionSaveTag != "" || ambush.CompletionSaveDcSourceAbility != ""
                || ambush.CompletionSaveDcBonus != 0 || ambush.CompletionAdditionalStatusId != "";
        if (context != null)
        {
            foreach (string statusId in new[] { ambush.ConsumeSourceStatusId, ambush.CompletionStatusId, ambush.CompletionAdditionalStatusId })
                if (!string.IsNullOrEmpty(statusId))
                    EquipmentAbilityBindingValidator.ValidateStatusReference(statusId, context, path + ".payload.ambush", errors);
            if (ambush.MitigationBypassRequiredTraitId != ""
                && !EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, ambush.MitigationBypassRequiredTraitId))
                invalid = true;
        }
        if (invalid) EquipmentAbilityContentRegistry.AddError(errors, "EQA_AMBUSH_INVALID", $"{path}.payload.ambush", "ambush requires a melee primary-damage replacement group, one dice term, ordered level steps starting at 1, nonnegative agility scaling and a valid completion duration/group");
    }
}
