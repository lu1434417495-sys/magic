using System.Collections.Generic;

internal static class EquipmentSummonRitualProfileValidator
{
    internal static void Validate(SummonUnitsActionPayloadImportModel payload,
        EquipmentAbilityContentValidationContext context, string path, List<string> errors)
    {
        if (payload == null) return;
        var scaling = payload.level_scaling;
        if (scaling != null && (scaling.hp_per_rank < 0 || scaling.armor_class_rank_divisor < 0
            || scaling.attack_bonus_rank_divisor < 0 || scaling.weapon_damage_rank_divisor < 0
            || scaling.action_threshold_tu <= 0 || scaling.action_threshold_tu % 5 != 0
            || scaling.strength <= 0 || scaling.agility <= 0 || scaling.constitution <= 0
            || scaling.intelligence <= 0 || scaling.willpower <= 0 || scaling.perception <= 0
            || (scaling.resistance_damage_tag != "" && (DamageTagContentRules.ToDamageTagKind(scaling.resistance_damage_tag) == DamageTagKind.Unknown
                || scaling.resistance_kind != "half"))))
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_SUMMON_LEVEL_SCALING_INVALID", path + ".level_scaling",
                "Level scaling requires nonnegative coefficients, positive declared attributes and a positive granular action interval; resistance must be a known damage tag and half.");
        var ritual = payload.ritual_profile;
        if (ritual == null) return;
        if (string.IsNullOrWhiteSpace(ritual.ordinary_attack_skill_id)
            || !context.KnownSkillDefinitions.ContainsKey(ritual.ordinary_attack_skill_id)
            || !System.Linq.Enumerable.Contains(payload.known_active_skill_ids, ritual.ordinary_attack_skill_id)
            || payload.max_living_units != 1 || payload.duration_tu <= 0 || payload.duration_tu % 5 != 0
            || payload.count_dice?.terms?.Count != 1 || payload.count_dice.terms[0].dice_count != 1
            || payload.count_dice.terms[0].dice_sides != 1 || payload.count_dice.flat_bonus != 0
            || !BattleSaveContentRules.IsValidSaveAbility(ritual.end_save_ability) || ritual.end_save_dc <= 0
            || ritual.hp_max_penalty <= 0 || ritual.preparation_duration_tu <= 0
            || ritual.preparation_duration_tu % 5 != 0 || ritual.preparation_max_uses <= 0
            || ritual.preparation_cooldown_tu < 0 || ritual.preparation_cooldown_tu % 5 != 0
            || ritual.preparation_dice_count <= 0 || ritual.preparation_dice_sides <= 0
            || DamageTagContentRules.ToDamageTagKind(ritual.preparation_damage_tag) == DamageTagKind.Unknown
            || ritual.observation_radius < 0 || ritual.on_hit_save_dc_bonus < 0
            || (!string.IsNullOrEmpty(ritual.on_hit_status_id) && (
                !context.KnownStatusIds.Contains(ritual.on_hit_status_id)
                || !BattleSaveContentRules.IsValidSaveAbility(ritual.on_hit_save_ability)
                || ritual.on_hit_status_duration_tu <= 0 || ritual.on_hit_status_duration_tu % 5 != 0
                || ritual.on_hit_cooldown_tu <= 0 || ritual.on_hit_cooldown_tu % 5 != 0)))
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_SUMMON_RITUAL_PROFILE_INVALID", path + ".ritual_profile",
                "Ritual requires exactly one finite summon, a valid ending save and penalty, bounded preparations, and a known status/save for its optional on-hit rider.");
    }
}
