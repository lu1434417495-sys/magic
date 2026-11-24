using System.Collections.Generic;
using System.Linq;
using System;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
    // --- BattleResource ---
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

    // --- Charge ---
    private static void ValidateChargeProfiles(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        void Error(string field) => EquipmentAbilityContentRegistry.AddError(errors,
            "EQA_CHARGE_PROFILE_INVALID", EquipmentAbilityContentRegistry.BindingPath(binding) + "." + field,
            "Profile requires a unique id, supported tags and consistent positive limits/dice.");
        bool Tag(string tag) => DamageTagContentRules.ToDamageTagKind(tag) != DamageTagKind.Unknown;
        bool Dice(int count, int sides) => count > 0 && sides > 1;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.charge_profiles)
        {
            if (p == null || p.profile_id == "" || !ids.Add(p.profile_id) || p.pool_id == ""
                || p.capacity <= 0 || p.initial_tokens < 0 || p.initial_tokens > p.capacity
                || p.move_min_distance < 0 || p.move_cooldown_tu < 0
                || (p.move_min_distance > 0 && p.move_cooldown_tu == 0)
                || p.absorb_chance_basis_points < 0 || p.absorb_chance_basis_points > 10000
                || ((p.gain_on_hp_damage || p.absorb_chance_basis_points > 0) && !Tag(p.incoming_damage_tag))
                || (p.allows_discharge && (!Dice(p.discharge_dice_count, p.discharge_dice_sides) || !Tag(p.discharge_damage_tag))))
                Error("charge_profiles");
        }
        ids.Clear();
        foreach (var p in binding.melee_bursts)
            if (p == null || p.modifier_id == "" || !ids.Add(p.modifier_id) || !Tag(p.damage_tag)
                || !Dice(p.dice_count, p.dice_sides) || p.usage_key == "" || p.max_uses <= 0
                || !EquipmentAbilityUsagePeriodKinds.TryParse(p.usage_period, out var period)
                || period == EquipmentAbilityUsagePeriodKind.None) Error("melee_bursts");
        ids.Clear();
        foreach (var p in binding.damage_resonances)
            if (p == null || p.modifier_id == "" || !ids.Add(p.modifier_id) || !Tag(p.damage_tag)
                || !Tag(p.parent_damage_tag) || !Dice(p.dice_count,p.dice_sides)
                || p.environment_tag == "") Error("damage_resonances");
        ids.Clear();
        foreach (var p in binding.temporal_profiles)
            if (p == null || p.profile_id == "" || !ids.Add(p.profile_id) || p.initial_action_progress < 0
                || p.prepared_move_bonus < 0 || p.movement_capacity_bonus < 0
                || (p.refill_on_skill_id != "" && p.refill_charge_pool_id == "")
                || (p.prepared_move_skill_id != "" && p.prepared_move_bonus <= 0)
                || (p.damage_aura_radius > 0 && (!Dice(p.damage_aura_dice_count,p.damage_aura_dice_sides)
                    || !Tag(p.damage_aura_tag) || p.damage_aura_interval_tu <= 0))) Error("temporal_profiles");
        ids.Clear();
        foreach (var p in binding.exploration_modifiers)
            if (p == null || p.modifier_id == "" || !ids.Add(p.modifier_id)
                || (p.kind != "ability_check_bonus" && p.kind != "weather_forecast")
                || (p.required_target_creature_tag != "" && string.IsNullOrWhiteSpace(p.required_target_creature_tag))
                || (p.kind == "weather_forecast" && (p.check_kind != "" || p.bonus != 0 || p.environment_tag != "" || p.replacement_group_id != "" || p.required_target_creature_tag != ""))
                || (p.kind == "ability_check_bonus" && p.bonus == 0)
                || (p.kind == "ability_check_bonus" && p.check_kind is not ("strength" or "athletics" or "perception" or "arcana" or "nature" or "intimidation" or "persuasion" or "religion" or "stealth" or "sleight_of_hand" or "survival" or "medicine" or "insight" or "deception" or "performance" or "acrobatics" or "animal_handling" or "investigation"))
                || (p.replacement_group_id != "" && string.IsNullOrWhiteSpace(p.replacement_group_id))) Error("exploration_modifiers");
        ids.Clear();
        foreach (var p in binding.save_modifiers)
        {
            bool valid = p != null && p.modifier_id != "" && ids.Add(p.modifier_id)
                && p.source_team_filter is "enemy" or "ally" or "any"
                && p.grant_advantage != p.reroll_on_failure
                && p.priority >= 0
                && EquipmentAbilityUsagePeriodKinds.TryParse(p.usage_period,out var period)
                && ((period == EquipmentAbilityUsagePeriodKind.None && p.max_uses == 0) || p.max_uses > 0)
                && (!p.reroll_on_failure || period != EquipmentAbilityUsagePeriodKind.None);
            if (p != null)
            {
                valid &= p.required_damage_tags != null && p.required_save_tags != null;
                if (p.required_damage_tags != null)
                    foreach (var tag in p.required_damage_tags) valid &= Tag(tag);
                if (p.required_save_tags != null)
                {
                    var saveTags = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var tag in p.required_save_tags)
                        valid &= !string.IsNullOrWhiteSpace(tag)
                            && saveTags.Add(tag)
                            && BattleSaveContentRules.IsValidSaveTag(tag);
                }
            }
            if (!valid) Error("save_modifiers");
        }
    }

    // --- GrantedResourceRecovery ---
    internal static void ValidateGrantedResourceRecoveries(EquipmentAbilityBindingImportModel binding, EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recovery in binding.granted_resource_recoveries)
        {
            var grant = recovery == null ? null : binding.granted_actions.FirstOrDefault(x => x.granted_action_id == recovery.granted_action_id);
            bool valid = recovery != null && recovery.mp_amount >= 0 && recovery.mp_amount <= 1000000
                && recovery.hp_max_percent >= 0 && recovery.hp_max_percent <= 100
                && recovery.mp_max_percent >= 0 && recovery.mp_max_percent <= 100
                && (Convert.ToInt32(recovery.mp_amount > 0) + Convert.ToInt32(recovery.hp_max_percent > 0)
                    + Convert.ToInt32(recovery.mp_max_percent > 0)) == 1
                && !string.IsNullOrWhiteSpace(recovery.granted_action_id)
                && ids.Add(recovery.granted_action_id) && grant != null && grant.max_uses_per_period > 0
                && context.KnownSkillDefinitions.TryGetValue(grant.skill_id, out SkillDefinition skill)
                && skill.CombatProfile != null && skill.CombatProfile.TargetSelectionMode == "self"
                && skill.CombatProfile.EffectDefinitions.Count == 0;
            if (!valid) EquipmentAbilityContentRegistry.AddError(errors, "EQA_GRANTED_RESOURCE_RECOVERY_INVALID",
                EquipmentAbilityContentRegistry.BindingPath(binding) + ".granted_resource_recoveries",
                "Recovery requires a distinct limited self-targeted granted action and exactly one positive bounded flat MP, maximum HP percent, or maximum MP percent.");
        }
    }

    // --- Healing ---
    private const int MaxHealingDurationTu = 1_000_000;
    private const int MaxHealingAmount = 1_000_000;

    private static void ValidateHealingProfiles(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var area in binding.healing_areas ?? Array.Empty<EquipmentHealingAreaImportModel>())
        {
            if (area == null || string.IsNullOrWhiteSpace(area.profile_id) || !ids.Add(area.profile_id)
                || string.IsNullOrWhiteSpace(area.activation_skill_id) || area.radius < 0 || area.radius > 100
                || area.duration_tu <= 0 || area.duration_tu > MaxHealingDurationTu || area.duration_tu % 5 != 0
                || area.tick_interval_tu <= 0 || area.tick_interval_tu % 5 != 0
                || area.tick_interval_tu > area.duration_tu || area.heal_max_hp_percent is < 1 or > 100
                || area.max_targets is < 1 or > 32)
            {
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_HEALING_AREA_INVALID", path, "Invalid healing area profile.");
                continue;
            }
            ValidateSkillReference(area.activation_skill_id, context, path + ".healing_areas.activation_skill_id", errors);
            bool granted = false;
            foreach (var grant in binding.granted_actions ?? Array.Empty<EquipmentGrantedActionImportModel>())
                if (grant?.skill_id == area.activation_skill_id) granted = true;
            if (!granted) EquipmentAbilityContentRegistry.AddError(errors, "EQA_HEALING_AREA_NOT_GRANTED", path, "Healing area activation must be granted by its binding.");
            if (!string.IsNullOrEmpty(area.required_summon_state_key))
            {
                bool found = false;
                foreach (var reaction in binding.reactions ?? Array.Empty<EquipmentAbilityReactionImportModel>())
                    foreach (var action in reaction?.actions ?? Array.Empty<EquipmentAbilityActionImportModel>())
                        if (reaction.trigger == "on_granted_skill_used" && reaction.timing == "after_skill"
                            && action?.payload is SummonUnitsActionPayloadImportModel summon
                            && summon.state_key == area.required_summon_state_key) found = true;
                if (!found) EquipmentAbilityContentRegistry.AddError(errors, "EQA_HEALING_AREA_SUMMON_MISSING", path,
                    "The required summon state key must be produced by an after-skill reaction on this binding.");
            }
        }
        ids.Clear();
        foreach (var profile in binding.stationary_healing ?? Array.Empty<EquipmentStationaryHealingImportModel>())
            if (profile == null || string.IsNullOrWhiteSpace(profile.profile_id) || !ids.Add(profile.profile_id)
                || profile.tick_interval_tu <= 0 || profile.tick_interval_tu > MaxHealingDurationTu || profile.tick_interval_tu % 5 != 0
                || profile.heal_amount <= 0 || profile.heal_amount > MaxHealingAmount)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_STATIONARY_HEALING_INVALID", path, "Invalid stationary healing profile.");
    }

    // --- ImmunityRecovery ---
    private static void ValidateImmunityRecoveries(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in binding.immunity_recoveries ?? Array.Empty<EquipmentImmunityRecoveryImportModel>())
        {
            string path = $"{EquipmentAbilityContentRegistry.BindingPath(binding)}.immunity_recoveries";
            if (profile == null || profile.recovery_id == "" || !seen.Add(profile.recovery_id))
            {
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_IMMUNITY_RECOVERY_ID_INVALID", path, "unique recovery_id required");
                continue;
            }
            if (DamageTagContentRules.ToDamageTagKind(profile.damage_tag) == DamageTagKind.Unknown
                || profile.multiplier_percent <= 0 || profile.multiplier_percent > 100
                || profile.immunity_binding_ids == null || profile.immunity_binding_ids.Count == 0
                || !EquipmentHealingCapContentRules.TryParse(profile.cap_kind, out var kind)
                || profile.max_amount < 0 || profile.minimum_cap < 0
                || (kind == EquipmentHealingCapKind.MaximumHpPercent
                    ? profile.max_hp_percent_basis_points <= 0 || profile.max_hp_percent_basis_points > 10000 || profile.max_amount != 0
                    : profile.max_hp_percent_basis_points != 0 || profile.minimum_cap != 0))
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_IMMUNITY_RECOVERY_INVALID", path, "invalid damage type, recovery factor or healing cap");
            if (profile.required_status_id != "")
                ValidateStatusReference(profile.required_status_id, context, path + ".required_status_id", errors);
            // The immunity group is declared on this binding; an unrelated source may
            // never be stripped by this recovery profile.
            foreach (var id in profile.immunity_binding_ids ?? Array.Empty<string>())
                if (id != binding.binding_id)
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_IMMUNITY_RECOVERY_SOURCE_INVALID", path,
                        "immunity recovery can only remove its own binding's immunity contribution");
        }
    }

    // --- TemporaryHitPoints ---
    private static void ValidateTemporaryHitPoints(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.temporary_hit_points ?? Array.Empty<EquipmentTemporaryHitPointImportModel>())
        {
            bool valid = p != null && !string.IsNullOrWhiteSpace(p.profile_id) && ids.Add(p.profile_id)
                && p.radius >= 0 && p.radius <= 100 && p.max_targets > 0 && p.max_targets <= 100
                && p.target_max_hp_percent >= 0 && p.target_max_hp_percent <= 100
                && p.attribute_multiplier >= 0 && p.attribute_multiplier <= 100
                && p.attribute_maximum >= 0 && p.attribute_maximum <= 100
                && (p.attribute_modifier_id == "" || AttributeContentRules.IsRecognizedAttributeId(p.attribute_modifier_id))
                && (p.attribute_modifier_id != "" || p.attribute_multiplier == 0)
                && p.minimum > 0 && p.maximum >= p.minimum && p.maximum <= 1000000
                && p.duration_tu > 0 && p.duration_tu <= 1000000 && p.priority >= 0
                && (!p.granted_selected_target || (p.trigger == "granted_action" && p.max_targets == 1))
                && (!p.include_source_first || (p.trigger == "granted_action" && !p.granted_selected_target))
                && !string.IsNullOrWhiteSpace(p.replacement_group_id);
            if (valid && p.trigger == "damage_threshold")
            {
                valid = p.threshold_percent > 0 && p.threshold_percent <= 100 && p.granted_action_id == ""
                    && p.fatal_intercept_id == ""
                    && p.usage_key != "" && p.max_uses > 0
                    && EquipmentAbilityUsagePeriodKinds.TryParse(p.usage_period, out var period)
                    && period != EquipmentAbilityUsagePeriodKind.None
                    && (p.per_battle_scope_id == "" || period == EquipmentAbilityUsagePeriodKind.PerBattle);
            }
            else if (valid && p.trigger == "granted_action")
            {
                bool hasAction = false;
                foreach (var action in binding.granted_actions)
                    if (action?.granted_action_id == p.granted_action_id) hasAction = true;
                valid = p.granted_action_id != "" && hasAction && p.threshold_percent == 0
                    && p.fatal_intercept_id == ""
                    && !p.trigger_self_only && p.usage_key == "" && p.usage_period == ""
                    && p.max_uses == 0 && p.per_battle_scope_id == "";
            }
            else if (valid && p.trigger == "fatal_intercept")
            {
                bool hasIntercept = false;
                foreach (var intercept in binding.fatal_intercepts)
                    if (intercept?.intercept_id == p.fatal_intercept_id) hasIntercept = true;
                valid = p.fatal_intercept_id != "" && hasIntercept
                    && p.granted_action_id == "" && p.threshold_percent == 0
                    && p.trigger_self_only && p.radius == 0 && p.max_targets == 1
                    && p.target_max_hp_percent == 0 && p.attribute_modifier_id == ""
                    && p.attribute_multiplier == 0 && p.attribute_maximum == 0
                    && p.usage_key == "" && p.usage_period == ""
                    && p.max_uses == 0 && p.per_battle_scope_id == "";
            }
            else valid = false;
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_TEMPORARY_HP_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".temporary_hit_points",
                    "temporary HP requires a supported trigger, bounded formula, selection, expiry and consistent usage contract");
        }
    }

    // --- TemporarySkill ---
    internal static void ValidateTemporarySkillProfiles(EquipmentAbilityBindingImportModel binding, EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in binding.temporary_skill_profiles)
        {
            bool valid = profile != null && !string.IsNullOrWhiteSpace(profile.profile_id) && ids.Add(profile.profile_id)
                && profile.observation_radius >= 0 && profile.observation_radius <= 100
                && profile.observation_capacity >= 0 && profile.observation_capacity <= 4
                && ((profile.observation_radius == 0) == (profile.observation_capacity == 0))
                && profile.allowed_skill_ids != null && profile.allowed_skill_ids.Count > 0 && profile.actions != null
                && (profile.observation_radius > 0 || profile.actions.Count > 0);
            valid = valid && (profile.actions.Count == 0
                ? profile.mode_gear_set_id == "" && profile.mode_required_trait_id == "" && profile.mode_usage_id == "" && profile.mode_max_pages == 0
                : profile.mode_gear_set_id != "" && profile.mode_usage_id != "" && profile.mode_max_pages == 2
                    && EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, profile.mode_required_trait_id));
            if (valid)
            {
                var skills = new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in profile.allowed_skill_ids)
                {
                    string reason;
                    if (string.IsNullOrWhiteSpace(id) || !skills.Add(id)) reason = "missing or duplicate skill ID";
                    else if (!context.KnownSkillDefinitions.TryGetValue(id, out SkillDefinition skill)) reason = "skill definition is missing";
                    else if (IsTemporarySkillSafe(skill, context, out reason)) continue;
                    valid = false;
                    EquipmentAbilityContentRegistry.AddError(errors, "EQA_TEMPORARY_SKILL_CATALOG_INVALID",
                        EquipmentAbilityContentRegistry.BindingPath(binding) + ".temporary_skill_profiles." + profile.profile_id + ".allowed_skill_ids",
                        $"Skill {id}: {reason}.");
                }
                var actions = new HashSet<string>(StringComparer.Ordinal);
                string usageGroup = null;
                foreach (var action in profile.actions)
                {
                    if (action == null) { valid = false; continue; }
                    bool copy = action.kind == "copy", study = action.kind == "study", review = action.kind == "review";
                    var grant = binding.granted_actions.FirstOrDefault(g => g.granted_action_id == action.granted_action_id);
                    bool grantValid = grant != null && grant.skill_level == 1 && grant.max_uses_per_period == 1
                        && grant.usage_group_id != ""
                        && grant.usage_owner_kind == "equipment_instance" && grant.usage_period_kind == "per_world_day"
                        && context.KnownSkillDefinitions.TryGetValue(grant.skill_id, out SkillDefinition preparation)
                        && preparation.LearnSourceKind == SkillLearnSourceKind.Internal && preparation.CombatProfile != null
                        && preparation.CombatProfile.TargetSelectionMode == "self" && preparation.CombatProfile.ApCost == 0
                        && preparation.CombatProfile.MpCost == 0 && preparation.CombatProfile.StaminaCost == 0
                        && preparation.CombatProfile.CastingTimeTu == 0 && preparation.CombatProfile.EffectDefinitions.Count == 0;
                    if (!grantValid)
                    {
                        valid = false;
                        EquipmentAbilityContentRegistry.AddError(errors, "EQA_TEMPORARY_SKILL_ACTION_INVALID",
                            EquipmentAbilityContentRegistry.BindingPath(binding) + ".temporary_skill_profiles." + profile.profile_id + ".actions",
                            $"Granted action {action.granted_action_id}: missing grant or invalid preparation skill, usage owner, period, group or AP/MP contract.");
                    }
                    if (grant != null)
                    {
                        if (usageGroup == null) usageGroup = grant.usage_group_id;
                        else valid &= usageGroup == grant.usage_group_id;
                    }
                    bool actionValid = (copy || study) && !string.IsNullOrWhiteSpace(action.granted_action_id)
                        && actions.Add(action.granted_action_id) && binding.granted_actions.Any(g => g.granted_action_id == action.granted_action_id)
                        && (review ? action.skill_id == "" && action.level == 0 && action.max_uses == 0 && action.duration_tu == 0
                            : skills.Contains(action.skill_id) && context.KnownSkillDefinitions.TryGetValue(action.skill_id, out SkillDefinition target)
                              && action.level >= 0 && action.level <= Math.Min(5, target.MaxLevel) && action.max_uses == 1
                              && action.duration_tu == 300)
                        && (action.upgrade_required_trait_id == ""
                            ? action.upgraded_level == 0 && action.upgraded_max_uses == 0 && action.upgraded_duration_tu == 0
                            : copy && action.upgrade_required_trait_id == profile.mode_required_trait_id
                              && EquipmentAbilityContentRegistry.ContainsValue(context.KnownTraitIds, action.upgrade_required_trait_id)
                              && action.upgraded_level >= action.level && action.upgraded_level <= 5 && action.upgraded_max_uses == 1
                              && action.upgraded_duration_tu == 300
                              && context.KnownSkillDefinitions.TryGetValue(action.skill_id, out SkillDefinition upgradeTarget) && action.upgraded_level <= upgradeTarget.MaxLevel);
                    if (!actionValid)
                    {
                        valid = false;
                        EquipmentAbilityContentRegistry.AddError(errors, "EQA_TEMPORARY_SKILL_ACTION_INVALID",
                            EquipmentAbilityContentRegistry.BindingPath(binding) + ".temporary_skill_profiles." + profile.profile_id + ".actions",
                            $"Granted action {action.granted_action_id}: invalid kind, skill {action.skill_id}, level, uses, duration or upgrade trait.");
                    }
                }
            }
            if (!valid) EquipmentAbilityContentRegistry.AddError(errors, "EQA_TEMPORARY_SKILL_PROFILE_INVALID", EquipmentAbilityContentRegistry.BindingPath(binding) + ".temporary_skill_profiles", "Temporary skill profiles must use declared actions and safe, valid spell definitions.");
        }
    }

    private static bool IsTemporarySkillSafe(SkillDefinition skill, EquipmentAbilityContentValidationContext context, out string reason)
    {
        reason = "";
        var combat = skill.CombatProfile;
        if (combat == null) { reason = "missing combat profile"; return false; }
        if (skill.SkillTypeKind != SkillTypeKind.Active) { reason = "skill_type is not active"; return false; }
        if (skill.LearnSourceKind == SkillLearnSourceKind.Internal) { reason = "learn_source is internal"; return false; }
        if (skill.RuntimeBehaviorKind != SkillRuntimeBehaviorKind.None) { reason = "runtime_behavior is not supported"; return false; }
        // Storage metadata does not make a manual spell automatic. Temporary access
        // never enters permanent learned progress or contingency setup validation.
        if (!combat.DeliveryCategories.Contains((StringName)"spell")) { reason = "delivery_categories lacks spell"; return false; }
        if (combat.CastVariants.Count != 0 || combat.PassiveEffectDefinitions.Count != 0)
        { reason = "cast_variants or passive_effect_defs is not supported"; return false; }
        if (combat.RequiredWeaponFamilies.Count != 0 || combat.RequiredWeaponTypeIds.Count != 0 || combat.RequiresEquippedShield || combat.RequiresHeavyWeapon)
        { reason = "weapon or shield requirement is not supported"; return false; }
        if (combat.Windup != null || combat.SpellReaction != null || combat.RangedWeaponReaction != null
            || combat.DirectionalPiercing != null || combat.ApproachAttack != null || combat.RearAttack != null
            || combat.LineThroughAttack != null || combat.SequentialLineHit != null || combat.SpecialResolutionProfileId != "")
        { reason = "special combat profile is not supported"; return false; }
        if (combat.SpellFateMode != "" || combat.SpellCriticalMode != "" || combat.SpellCriticalMpRefundPercent != 0
            || combat.BacklashMode != "" || combat.FumbleProtectionCurve.Count != 0)
        { reason = "spell fate, critical refund, backlash or fumble protection is not supported"; return false; }
        if (combat.RandomChainAttackCount != 0)
        { reason = "random chain or repeated target is not supported"; return false; }
        if (combat.TargetMode != "unit" && combat.TargetMode != "ground" && combat.TargetMode != "self")
        { reason = $"target_mode {combat.TargetMode} is not supported"; return false; }
        if (combat.TargetSelectionMode != "single_unit" && combat.TargetSelectionMode != "single_coord" && combat.TargetSelectionMode != "self" && combat.TargetSelectionMode != "multi_unit")
        { reason = $"target_selection_mode {combat.TargetSelectionMode} is not supported"; return false; }
        for (int level = 0; level <= Math.Min(5, skill.MaxLevel); level++)
        {
            var costs = combat.GetEffectiveResourceCostValues(level);
            if (costs.MpCost < 0 || costs.StaminaCost < 0 || costs.AuraCost < 0 || combat.GetEffectiveRandomChainAttackCount(level) != 0)
            { reason = $"level {level} has unsupported resource, casting-time or chain override"; return false; }
        }
        foreach (var pair in combat.LevelOverrides)
        {
            var level = pair.Value;
            if ((level.RandomChainAttackCount ?? 0) != 0)
            { reason = $"level_overrides[{pair.Key}] contains unsupported resource, cast, chain or selection"; return false; }
        }
        for (int index = 0; index < combat.EffectDefinitions.Count; index++)
        {
            var effect = combat.EffectDefinitions[index];
            if (effect.MinSkillLevel > 5) continue;
            if (effect.EffectType != "damage" && effect.EffectType != "status" && effect.EffectType != "dispel_magic" && effect.EffectType != "forced_move")
            { reason = $"effect_defs[{index}].effect_type {effect.EffectType} is not supported"; return false; }
            if (effect.Payload is not EmptyCombatEffectPayloadDefinition && effect.Payload is not StatusEffectPayloadDefinition && effect.Payload is not DispelMagicEffectPayloadDefinition)
            { reason = $"effect_defs[{index}].payload kind {effect.Payload.Kind} is not supported"; return false; }
            if (effect.Payload is StatusEffectPayloadDefinition payload && (payload.CompletionHeal != null
                || payload.BreaksBarrierLayer != "" || payload.SourceSkillId != "" || payload.SaveBonusByTag.Count != 0
                || payload.SourceBoundAttackRollPenalty != 0 || payload.SourceBoundIncomingAttackRollBonusPerStack != 0))
            { reason = $"effect_defs[{index}].status payload has unsupported special behavior"; return false; }
            if (effect.RequiresWeapon || effect.AddWeaponDice || effect.ResolveAsWeaponAttack || effect.UseWeaponPhysicalDamageTag)
            { reason = $"effect_defs[{index}] requires or uses weapon behavior"; return false; }
            if (effect.ChainDamage != null || effect.ResourceSiphon != null || effect.SpatialFormUpgrade != null)
            { reason = $"effect_defs[{index}] has chain, siphon or spatial behavior"; return false; }
            if ((effect.ForcedMoveMode != "" || effect.ForcedMoveDistance != 0) && !(effect.EffectType == "forced_move" && effect.ForcedMoveMode == "blink")
                || effect.SourceRetreatDistance != 0)
            { reason = $"effect_defs[{index}] has movement behavior"; return false; }
            if (effect.SkipTurn || effect.LockFacing || effect.LockCounterattack || effect.LockGuard
                || effect.LockDodgeBonus || effect.LockCrit || effect.CommandLockCategory != BattleCommandCategory.None
                || effect.ForcedWeaponConfusion || effect.ForcedWeaponConfusionActivationDamageDiceCount != 0
                || effect.ForcedWeaponConfusionActivationDamageDiceSides != 0 || effect.ForcedWeaponConfusionActivationDamageMaxTriggers != 0
                || effect.ApGain != 0 || effect.FreeMovePointsGain != 0)
            { reason = $"effect_defs[{index}] has unsupported action control, extra action or movement resources"; return false; }
            if (effect.OnRemovedStatusId != "" || effect.OnRemovedStatusDurationTu != 0
                || effect.OnRemovedStatusNaturalExpireOnly || effect.OnRemovedStatusSaveImmunityTags.Count != 0
                || effect.OnRemovedStatusUndispellable || effect.OnRemovedStatusConsumeAfterNormalTurn
                || effect.AdditionalStatusApplications.Count != 0 || effect.SourceStatusGrantOnHit != null
                || effect.RepeatHitStatusId != "" || effect.TriggerEvent != "")
            { reason = $"effect_defs[{index}] has extra status, removal transition or triggered behavior"; return false; }
            if (effect.UpkeepResource != "" || effect.TerminationStatusId != "")
            { reason = $"effect_defs[{index}] has upkeep or termination behavior"; return false; }
            if (effect.AllowRepeatHitsAcrossSteps || effect.FixedAttackCount > 1 || effect.TriggerCondition != "" || effect.TerrainEffectId != "")
            { reason = $"effect_defs[{index}] has repeat, trigger or terrain behavior (trigger={effect.TriggerCondition}, fixed_attacks={effect.FixedAttackCount})"; return false; }
            // The canonical dispel implementation owns selector defaults and removal
            // order. Reproduction executes that complete definition unchanged.
            if (effect.HealFatalDeadOnly || effect.RemoveHarmful || effect.RemoveBeneficial
                || effect.SaveFailureStatusOutcomes.Count != 0)
            { reason = $"effect_defs[{index}] has revive, dispel or weighted status behavior"; return false; }
            if (effect.StatusId != "" && !EquipmentAbilityContentRegistry.ContainsValue(context.KnownStatusIds, effect.StatusId))
            { reason = $"effect_defs[{index}].status_id {effect.StatusId} is not declared"; return false; }
            if (effect.SaveFailureStatusId != "" && !EquipmentAbilityContentRegistry.ContainsValue(context.KnownStatusIds, effect.SaveFailureStatusId))
            { reason = $"effect_defs[{index}].save_failure_status_id {effect.SaveFailureStatusId} is not declared"; return false; }
        }
        if (combat.EffectDefinitions.Count == 0) { reason = "effect_defs is empty"; return false; }
        return true;
    }
}
