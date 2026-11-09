using System;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class EquipmentAbilityBindingValidator
{
    private static void ValidateBattleResourceProfiles(
        EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context,
        List<string> errors
    )
    {
        void Error(string message) => EquipmentAbilityContentRegistry.AddError(
            errors, "EQA_BATTLE_RESOURCE_INVALID",
            EquipmentAbilityContentRegistry.BindingPath(binding) + ".battle_resource_profiles", message);
        bool Trait(string id) => id == "" || EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, id);
        bool Status(string id) => id == "" || context.KnownStatusIds.Contains(id);
        var profiles = new HashSet<string>(StringComparer.Ordinal);
        var pools = new HashSet<string>(StringComparer.Ordinal);
        var allActionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.battle_resource_profiles)
        {
            if (p == null) { Error("null profile"); continue; }
            if (string.IsNullOrWhiteSpace(p.profile_id) || !profiles.Add(p.profile_id)
                || string.IsNullOrWhiteSpace(p.pool_id) || !pools.Add(p.pool_id)
                || string.IsNullOrWhiteSpace(p.gear_set_id) || string.IsNullOrWhiteSpace(p.display_name)
                || p.capacity <= 0 || p.initial_amount < 0 || p.initial_amount > p.capacity
                || p.gain_amount <= 0 || p.gain_cooldown_tu <= 0
                || string.IsNullOrWhiteSpace(p.form_required_trait_id) || !Trait(p.form_required_trait_id)
                || string.IsNullOrWhiteSpace(p.form_status_id) || !Status(p.form_status_id)
                || string.IsNullOrWhiteSpace(p.form_status_immunity_id) || !Status(p.form_status_immunity_id)
                || p.form_duration_tu <= 0 || p.cooling_duration_tu <= 0
                || p.form_cost_reduction < 0 || p.minimum_cost <= 0 || p.minimum_cost > p.capacity
                || p.form_armor_class_bonus < 0 || p.form_attack_bonus < 0
                || p.form_temp_hp <= 0 || p.actions == null || p.actions.Count == 0)
                Error("invalid profile identity, bounds, form or references");
            var actionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var action in p.actions ?? Array.Empty<EquipmentBattleResourceActionImportModel>())
            {
                if (action == null) { Error("null action"); continue; }
                var grants = binding.granted_actions.Where(g => g != null && g.granted_action_id == action.granted_action_id).ToArray();
                bool knownGrant = grants.Length == 1;
                var grant = knownGrant ? grants[0] : null;
                bool validSkill = grant != null && grant.granted_kind == "skill" && grant.skill_level == 1
                    && context.KnownSkillDefinitions.TryGetValue(grant.skill_id, out var skill)
                    && skill?.CombatProfile != null && !skill.CombatProfile.HasCastingTime(1)
                    && skill.CombatProfile.Windup == null
                    && skill.ContingencyAutomationProfile?.CanBeStoredInContingency != true;
                bool kind = action.kind is "gain" or "temporary_hit_points" or "movement_preparation" or "damage" or "overdrive";
                if (string.IsNullOrWhiteSpace(action.granted_action_id) || !actionIds.Add(action.granted_action_id)
                    || !allActionIds.Add(action.granted_action_id) || !knownGrant || !validSkill
                    || !kind || !Trait(action.required_trait_id) || !Trait(action.upgrade_required_trait_id)
                    || action.resource_cost < 0 || action.resource_cost > p.capacity || action.gain_amount < 0
                    || action.cooldown_tu < 0 || action.amount < 0 || action.upgrade_amount < 0
                    || action.duration_tu < 0 || action.range < 0 || action.upgrade_range < 0 || action.move_bonus < 0
                    || (action.kind == "gain" && (action.gain_amount <= 0 || action.resource_cost != 0))
                    || (action.kind != "gain" && (action.resource_cost <= 0 || action.gain_amount != 0))
                    || (action.kind == "temporary_hit_points" && (action.amount <= 0 || action.duration_tu <= 0))
                    || (action.upgrade_required_trait_id != "" && (action.kind != "temporary_hit_points" || action.upgrade_amount <= 0))
                    || (action.upgrade_required_trait_id == "" && (action.upgrade_amount != 0 || action.upgrade_range != 0))
                    || (action.kind == "movement_preparation" && action.move_bonus <= 0)
                    || (action.kind != "movement_preparation" && action.move_bonus != 0)
                    || (action.kind == "overdrive" && (action.required_trait_id != p.form_required_trait_id
                        || grant?.usage_owner_kind != "gear_set_battle" || grant.usage_period_kind != "per_battle"
                        || grant.max_uses_per_period != 1)))
                    Error("invalid action, grant, cost, upgrade or kind-specific payload");
            }
        }
        var bonusIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bonus in binding.normal_weapon_hit_bonuses)
            if (bonus == null || string.IsNullOrWhiteSpace(bonus.profile_id) || !bonusIds.Add(bonus.profile_id)
                || bonus.priority < 0 || bonus.dice_count < 0 || bonus.dice_count > 64
                || bonus.dice_sides <= 1 || bonus.dice_sides > 100
                || bonus.minimum_height_advantage < 0 || bonus.minimum_height_advantage > 13
                || bonus.high_ground_dice_count < 0 || bonus.high_ground_dice_count > 64
                || (bonus.dice_count == 0 && bonus.high_ground_dice_count == 0)
                || (bonus.minimum_height_advantage == 0) != (bonus.high_ground_dice_count == 0)
                || (bonus.high_ground_dice_count > 0 && bonus.high_ground_dice_count < bonus.dice_count)
                || bonus.marked_bonus_dice_count < 0 || bonus.marked_bonus_dice_count > 64
                || (string.IsNullOrWhiteSpace(bonus.mark_logical_group_id)) != (bonus.marked_bonus_dice_count == 0)
                || (bonus.marked_bonus_dice_count > 0 && string.IsNullOrWhiteSpace(bonus.replacement_group_id))
                || (bonus.replacement_group_id != "" && string.IsNullOrWhiteSpace(bonus.replacement_group_id))
                || (!bonus.require_weapon_dice && !bonus.ranged_only)
                || DamageTagContentRules.ToDamageTagKind(bonus.damage_tag) == DamageTagKind.Unknown
                || !Trait(bonus.required_trait_id) || !Status(bonus.required_status_id))
                Error("invalid normal weapon hit bonus");
    }
}
