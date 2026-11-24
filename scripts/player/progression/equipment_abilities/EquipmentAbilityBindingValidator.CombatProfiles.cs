using System.Collections.Generic;
using System.Linq;
using System;

internal sealed partial class EquipmentAbilityBindingValidator
{
    // --- AttackAttemptRetaliation ---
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

    // --- Retaliation ---
    private static void ValidateRetaliations(
        EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context,
        List<string> errors
    )
    {
        if (binding?.retaliations == null)
        {
            AddRetaliationError(
                errors,
                "EQA_RETALIATION_LIST_MISSING",
                $"{EquipmentAbilityContentRegistry.BindingPath(binding)}.retaliations",
                "retaliations must be a non-null list"
            );
            return;
        }
        string bindingPath = EquipmentAbilityContentRegistry.BindingPath(binding);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (EquipmentRetaliationImportModel value in binding.retaliations)
        {
            string reactionId = value?.reaction_id ?? "";
            string path = $"{bindingPath}.retaliations[{reactionId}]";
            if (value == null)
            {
                AddRetaliationError(errors, "EQA_RETALIATION_NULL", path,
                    "retaliation entries must not be null");
                continue;
            }
            bool periodParsed = EquipmentAbilityUsagePeriodKinds.TryParse(
                value.usage_period_kind,
                out EquipmentAbilityUsagePeriodKind period
            );
            bool limited = periodParsed && EquipmentAbilityUsagePeriodKinds.IsLimited(period);
            bool valid =
                !string.IsNullOrWhiteSpace(value.reaction_id)
                && ids.Add(value.reaction_id)
                && !string.IsNullOrWhiteSpace(value.replacement_group_id)
                && value.priority >= 0
                && value.requires_melee_hit
                && value.radius > 0
                && BattleTypedNames.ToTargetFilter(value.target_team_filter)
                    == BattleTargetFilter.Enemy
                && value.damage_dice_count > 0
                && value.damage_dice_count <= 64
                && value.damage_dice_sides > 1
                && (long)value.damage_dice_count * value.damage_dice_sides <= 10_000
                && DamageTagContentRules.ToDamageTagKind(value.damage_tag)
                    != DamageTagKind.Unknown
                && periodParsed
                && (
                    (!limited && value.usage_key == "" && value.max_uses_per_period == 0)
                    || (limited && !string.IsNullOrWhiteSpace(value.usage_key)
                        && value.max_uses_per_period > 0)
                )
                && value.target_cooldown_tu >= 0
                && (limited || value.target_cooldown_tu > 0);
            if (!valid)
            {
                AddRetaliationError(
                    errors,
                    "EQA_RETALIATION_INVALID",
                    path,
                    "retaliation requires a unique id, replacement group, melee enemy hit, positive radius/dice, known damage tag, and either a limited usage ledger or positive target cooldown; require_actual_hp_loss optionally gates the completed incoming attack's actual HP damage"
                );
            }
            if (
                value.mitigation_bypass_required_trait_id != ""
                && !EquipmentAbilityContentRegistry.ContainsValue(
                    context.KnownTraitIds,
                    value.mitigation_bypass_required_trait_id
                )
            )
            {
                AddRetaliationError(
                    errors,
                    "EQA_REFERENCE_UNKNOWN_RETALIATION_BYPASS_TRAIT",
                    path + ".mitigation_bypass_required_trait_id",
                    $"trait_id {value.mitigation_bypass_required_trait_id} is not known"
                );
            }
        }
    }

    private static void AddRetaliationError(
        List<string> errors,
        string code,
        string path,
        string message
    ) => EquipmentAbilityContentRegistry.AddError(errors, code, path, message);

    // --- Hunt ---
    private static void ValidateHuntProfiles(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".hunt_profiles";
        if (binding.hunt_profiles == null)
        {
            EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_MISSING", path, "hunt_profiles must be a non-null list");
            return;
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.hunt_profiles)
            if (p == null || string.IsNullOrWhiteSpace(p.profile_id) || !ids.Add(p.profile_id)
                || string.IsNullOrWhiteSpace(p.logical_group_id) || string.IsNullOrWhiteSpace(p.mark_binding_id)
                || string.IsNullOrWhiteSpace(p.mark_state_key) || p.mark_duration_tu < 0
                || p.designate_range <= 0 || p.aura_radius < 0
                || p.retarget_policy is not ("next_normal_action" or "preserve_mark_expiry")
                || (p.retarget_policy == "next_normal_action" && p.retarget_token_duration_tu != 0)
                || (p.retarget_policy == "preserve_mark_expiry" && (!p.grant_retarget_token
                    || p.retarget_token_duration_tu <= 0))
                || p.progress_capacity < 0 || p.progress_capacity > 100 || p.required_progress < 0
                || p.weapon_progress_gain < 0 || p.control_progress_gain < 0
                || p.progress_capacity == 0 && (p.weapon_progress_gain != 0 || p.control_progress_gain != 0 || p.control_progress_status_id != "")
                || p.progress_capacity > 0 && (p.weapon_progress_gain <= 0 || p.weapon_progress_gain > p.progress_capacity
                    || p.control_progress_gain <= 0 || p.control_progress_gain > p.progress_capacity || string.IsNullOrWhiteSpace(p.control_progress_status_id))
                || p.capture_battle_limit < 0 || p.capture_complete_cost < 0 || p.capture_quick_cost < 0
                || p.capture_attack_bonus < 0 || p.capture_quick_max_hp_percent < 0 || p.capture_quick_max_hp_percent > 100
                || p.capture_complete_dice_count < 0 || p.capture_complete_dice_count_level_11 < 0 || p.capture_complete_dice_count_level_17 < 0
                || p.capture_quick_dice_count < 0 || p.capture_quick_dice_count_level_11 < 0 || p.capture_quick_dice_count_level_17 < 0
                || p.capture_battle_limit > 0 && (!p.capture_first_weapon_stage_only || p.capture_complete_cost <= 0
                    || p.capture_quick_cost <= 0 || p.capture_quick_cost >= p.capture_complete_cost
                    || p.capture_quick_max_hp_percent <= 0 || p.capture_complete_dice_count <= 0
                    || p.capture_complete_dice_count_level_11 < p.capture_complete_dice_count
                    || p.capture_complete_dice_count_level_17 < p.capture_complete_dice_count_level_11
                    || p.capture_quick_dice_count <= 0 || p.capture_quick_dice_count_level_11 < p.capture_quick_dice_count
                    || p.capture_quick_dice_count_level_17 < p.capture_quick_dice_count_level_11
                    || p.bonus_replacement_group == "" || DamageTagContentRules.ToDamageTagKind(p.bonus_damage_type) == DamageTagKind.Unknown)
                || p.capture_battle_limit == 0 && (p.capture_complete_cost != 0 || p.capture_quick_cost != 0
                    || p.capture_complete_dice_count != 0 || p.capture_complete_dice_count_level_11 != 0 || p.capture_complete_dice_count_level_17 != 0
                    || p.capture_quick_dice_count != 0 || p.capture_quick_dice_count_level_11 != 0 || p.capture_quick_dice_count_level_17 != 0
                    || p.capture_first_weapon_stage_only || p.retarget_requires_capture || p.retarget_expires_after_next_normal_action)
                || p.retarget_requires_capture && !p.grant_retarget_token
                || p.retarget_expires_after_next_normal_action && (!p.grant_retarget_token || p.retarget_policy != "preserve_mark_expiry")
                || p.lowest_visible_hp_attack_bonus < 0 || p.allied_prey_attack_bonus < 0
                || p.allied_prey_kill_heal_dice_count < 0 || p.allied_prey_kill_heal_dice_sides < 2
                || p.attack_bonus < 0 || p.specialized_attack_bonus < 0 || p.bonus_dice_count < 0
                || p.dice_count_level_11 < 0 || p.dice_count_level_17 < 0 || p.bonus_dice_sides < 2
                || p.specialized_bonus_dice_count < 0 || p.conditional_armor_class_bonus < 0
                || p.periodic_healing_multiplier_percent is < 0 or > 100
                || p.specialized_periodic_healing_multiplier_percent is < 0 or > 100
                || p.wound_duration_tu <= 0 || (p.designate_skill_id != "" && p.mark_duration_tu <= 0)
                || (p.bonus_dice_count > 0 && (p.bonus_replacement_group == ""
                    || DamageTagContentRules.ToDamageTagKind(p.bonus_damage_type) == DamageTagKind.Unknown)))
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_HUNT_INVALID", path,
                    "hunt profiles require unique ids, logical mark owner, nonnegative bonuses, valid dice/damage, positive duration and percentages 0..100");
    }

    // --- MovementAttack ---
    private static void ValidateMovementAttackProfiles(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        string path = EquipmentAbilityContentRegistry.BindingPath(binding) + ".movement_attack_profiles";
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.movement_attack_profiles ?? Array.Empty<EquipmentMovementAttackProfileImportModel>())
        {
            void Error(string message) => EquipmentAbilityContentRegistry.AddError(errors, "EQA_MOVEMENT_ATTACK_INVALID", path, message);
            if (p == null) { Error("profile must be non-null"); continue; }
            if (string.IsNullOrWhiteSpace(p.profile_id) || !ids.Add(p.profile_id) || string.IsNullOrWhiteSpace(p.group_id))
                Error("profile_id must be unique and group_id is required");
            bool damage = p.level_dice_steps?.Count > 0;
            if (p.min_steps < 0 || p.min_steps > 3 || p.agility_modifier_multiplier < 0 || p.agility_modifier_multiplier > 10
                || p.max_followups < 0 || p.max_followups > 10 || p.max_bonus_move_distance < 0 || p.max_bonus_move_distance > 3)
                Error("movement, growth multiplier or followup bounds are invalid");
            if (damage)
            {
                if (p.min_steps <= 0 || p.dice_sides < 2 || p.dice_sides > 100
                    || DamageTagContentRules.ToDamageTagKind(p.damage_tag) == DamageTagKind.Unknown)
                    Error("damage requires movement, valid dice and a registered damage tag");
                int previous = 0;
                foreach (var step in p.level_dice_steps)
                {
                    if (step.MinCharacterLevel <= previous || step.MinCharacterLevel > 20 || step.DiceCount < 1 || step.DiceCount > 30)
                        Error("level_dice_steps must be ordered unique levels 1..20 and positive dice");
                    previous = step.MinCharacterLevel;
                }
                if (p.level_dice_steps[0].MinCharacterLevel != 1) Error("growth must start at character level 1");
            }
            else if (p.min_steps != 0 || p.dice_sides != 0 || p.damage_tag != "" || p.agility_modifier_multiplier != 0
                || (p.side_step_skill_id == "" && p.followup_skill_id == "")) Error("non-damage profiles must declare a followup and zero damage fields");
            if (p.required_status_id != "" && !context.KnownStatusIds.Contains(p.required_status_id)) Error("required status must be declared");
            if (p.allow_locked_movement && p.required_status_id == "") Error("locked movement permission requires an activation status");
            foreach (string skill in new[] { p.preserve_preparation_skill_id, p.side_step_skill_id, p.followup_skill_id, p.form_activation_skill_id })
                if (skill != "" && (!context.KnownSkillDefinitions.TryGetValue(skill, out var def)
                    || def.SkillTypeKind != SkillTypeKind.Active || !def.CanUseInCombat())) Error($"skill {skill} must be a known combat active skill");
            if (p.followup_skill_id != "" && (p.form_activation_skill_id == "" || p.required_status_id == ""
                || p.max_followups <= 0 || p.max_bonus_move_distance <= 0)) Error("followup requires form, finite uses and movement distance");
            if (p.side_step_skill_id != "" && p.max_bonus_move_distance <= 0) Error("side step requires a positive distance");
            if (!string.IsNullOrEmpty(p.bleed_status_id) && string.IsNullOrWhiteSpace(p.bleed_status_id))
                Error("bleed_status_id cannot be whitespace");
            bool bleed = !string.IsNullOrWhiteSpace(p.bleed_status_id);
            if (bleed && (!damage || p.bleed_straight_steps < 1 || p.bleed_straight_steps > 3
                || p.bleed_duration_tu <= 0 || p.bleed_tick_interval_tu <= 0 || p.bleed_duration_tu % p.bleed_tick_interval_tu != 0
                || p.bleed_duration_tu % 5 != 0 || p.bleed_tick_interval_tu % 5 != 0 || p.bleed_cooldown_tu % 5 != 0
                || p.bleed_dice_count <= 0 || p.bleed_dice_sides < 2 || p.bleed_cooldown_tu <= 0)) Error("bleed requires complete finite timeline damage configuration");
            if (!bleed && (p.bleed_straight_steps != 0 || p.bleed_duration_tu != 0 || p.bleed_tick_interval_tu != 0
                || p.bleed_dice_count != 0 || p.bleed_dice_sides != 0 || p.bleed_cooldown_tu != 0)) Error("bleed fields require bleed_status_id");
        }
    }

    // --- Ranged ---
    private static void ValidateRangedModifiers(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in binding.ranged_modifiers ?? Array.Empty<EquipmentRangedModifierImportModel>())
        {
            bool valid = v != null && !string.IsNullOrWhiteSpace(v.modifier_id) && ids.Add(v.modifier_id)
                && v.attack_roll_bonus >= 0 && v.attack_roll_bonus <= 20
                && v.attack_range_bonus >= 0 && v.attack_range_bonus <= 20
                && v.minimum_height_advantage >= 0 && v.minimum_height_advantage <= 13
                && (v.minimum_height_advantage == 0 || v.attack_roll_bonus > 0)
                && v.mark_damage_flat_bonus >= 0 && v.mark_damage_flat_bonus <= 100
                && v.natural_d20_crit_threshold_reduction >= 0 && v.natural_d20_crit_threshold_reduction <= 4
                && v.main_direct_damage_multiplier_percent >= 100 && v.main_direct_damage_multiplier_percent <= 500
                && ((v.first_hit_bonus_dice == null && v.bonus_damage_tag == "")
                    || (ValidRangedDice(v.first_hit_bonus_dice) && KnownRangedDamageTag(v.bonus_damage_tag)))
                && ((v.mark_bonus_dice == null && v.mark_duration_tu == 0 && v.mark_cooldown_tu == 0 && v.mark_damage_tag == "")
                    || (ValidRangedDice(v.mark_bonus_dice) && KnownRangedDamageTag(v.mark_damage_tag)
                        && v.mark_duration_tu > 0 && v.mark_cooldown_tu >= v.mark_duration_tu))
                && ((v.volley_uses_per_battle == 0 && v.volley_usage_key == "" && v.focus_dice == null
                        && v.enhanced_focus_dice == null && v.scatter_dice == null && v.enhanced_scatter_dice == null
                        && v.scatter_radius == 0 && v.scatter_additional_target_limit == 0)
                    || (v.volley_uses_per_battle > 0 && v.volley_uses_per_battle <= 100 && !string.IsNullOrWhiteSpace(v.volley_usage_key)
                        && KnownRangedDamageTag(v.bonus_damage_tag)
                        && ValidRangedDice(v.focus_dice) && ValidRangedDice(v.enhanced_focus_dice)
                        && ValidRangedDice(v.scatter_dice) && ValidRangedDice(v.enhanced_scatter_dice)
                        && v.scatter_radius > 0 && v.scatter_radius <= 20
                        && v.scatter_additional_target_limit > 0 && v.scatter_additional_target_limit <= 8))
                && ((v.burst_usage_key == "" && v.burst_usage_group_id == "" && v.burst_uses_per_battle == 0
                        && v.burst_minimum_height_advantage == 0 && v.burst_weapon_dice_copies == 0
                        && v.burst_bonus_dice == null && v.burst_damage_tag == "")
                    || (!string.IsNullOrWhiteSpace(v.burst_usage_key) && !string.IsNullOrWhiteSpace(v.burst_usage_group_id)
                        && v.burst_uses_per_battle > 0 && v.burst_uses_per_battle <= 100
                        && v.burst_minimum_height_advantage > 0 && v.burst_minimum_height_advantage <= 13
                        && v.burst_weapon_dice_copies > 0 && v.burst_weapon_dice_copies <= 8
                        && ValidRangedDice(v.burst_bonus_dice) && KnownRangedDamageTag(v.burst_damage_tag)
                        && v.volley_uses_per_battle == 0 && v.mark_duration_tu == 0
                        && v.first_hit_bonus_dice == null && v.main_direct_damage_multiplier_percent == 100));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_RANGED_MODIFIER_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".ranged_modifiers",
                    $"modifier {v?.modifier_id} requires a unique identity and complete bounded ranged modifier groups (main multiplier={v?.main_direct_damage_multiplier_percent}, mark duration/cooldown={v?.mark_duration_tu}/{v?.mark_cooldown_tu}, volley uses={v?.volley_uses_per_battle})");
        }
    }

    private static bool KnownRangedDamageTag(string tag) =>
        !string.IsNullOrWhiteSpace(tag) && DamageTagContentRules.ToDamageTagKind(tag) != DamageTagKind.Unknown;

    private static bool ValidRangedDice(DiceExpressionImportModel dice)
    {
        if (dice == null || dice.terms == null || dice.terms.Count != 1 || dice.flat_bonus != 0 || dice.preview_policy != "")
            return false;
        long count = 0;
        foreach (var term in dice.terms)
        {
            if (term == null || term.dice_count <= 0 || term.dice_sides < 2 || term.dice_sides > 100
                || term.count_bonus_fact != null || term.count_bonus_multiplier != 0 || term.max_dice_count != 0)
                return false;
            count += term.dice_count;
        }
        return count <= 64;
    }

    // --- Spell ---
    private static void ValidateSpellModifiers(EquipmentAbilityBindingImportModel binding, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in binding.spell_modifiers ?? Array.Empty<EquipmentSpellModifierImportModel>())
        {
            bool valid = v != null && !string.IsNullOrWhiteSpace(v.modifier_id) && ids.Add(v.modifier_id)
                && (v.damage_tag == "" || DamageTagContentRules.ToDamageTagKind(v.damage_tag) != DamageTagKind.Unknown)
                && ValidSpellMatch(v.qualified_damage_tags_any, v.qualified_effect_categories_any)
                && (v.damage_tag == "" || (v.qualified_damage_tags_any.Count == 0 && v.qualified_effect_categories_any.Count == 0))
                && v.refund_cap_kind is "fixed_amount" or "paid_cost_percent_only"
                && v.refund_trigger is "damaged_enemies" or "insight_consumed"
                && ((v.insight_duration_tu == 0 && v.insight_save_penalty == 0 && v.insight_equipment_skill_ids.Count == 0)
                    || (v.insight_duration_tu > 0 && v.insight_save_penalty > 0 && v.insight_save_penalty <= 10
                        && (v.qualified_damage_tags_any.Count > 0 || v.qualified_effect_categories_any.Count > 0)))
                && v.attack_bonus >= 0 && v.dynamic_save_dc_bonus >= 0
                && v.direct_heal_percent_bonus >= 0 && v.direct_heal_percent_bonus <= 500
                && v.damage_percent_bonus >= 0 && v.damage_percent_bonus <= 500
                && v.mp_cost_reduction_percent >= 0 && v.mp_cost_reduction_percent < 100
                && ((v.prepared_mp_cost_reduction_percent == 0 && v.prepared_max_uses_per_battle == 0 && v.prepared_usage_key == "")
                    || (v.prepared_mp_cost_reduction_percent > 0 && v.prepared_mp_cost_reduction_percent < 100
                        && v.prepared_max_uses_per_battle > 0 && !string.IsNullOrWhiteSpace(v.prepared_usage_key)))
                && ((v.completed_paid_spell_temporary_hp_amount == 0 && v.completed_paid_spell_temporary_hp_duration_tu == 0
                        && v.completed_paid_spell_temporary_hp_max_uses_per_battle == 0 && v.completed_paid_spell_temporary_hp_usage_key == "")
                    || (v.completed_paid_spell_temporary_hp_amount > 0 && v.completed_paid_spell_temporary_hp_duration_tu > 0
                        && v.completed_paid_spell_temporary_hp_max_uses_per_battle > 0 && !string.IsNullOrWhiteSpace(v.completed_paid_spell_temporary_hp_usage_key)))
                && v.main_damage_flat_bonus >= 0
                && ValidSpellDice(v.main_damage_dice_count, v.main_damage_dice_sides)
                && ValidSpellDice(v.followup_damage_dice_count, v.followup_damage_dice_sides)
                && ValidSpellDice(v.optional_damage_dice_count, v.optional_damage_dice_sides)
                && ((v.followup_damage_dice_count == 0 && v.followup_duration_tu == 0) || (v.followup_damage_dice_count > 0 && v.followup_duration_tu > 0))
                && ((v.next_cast_reduction_tu == 0 && v.next_cast_duration_tu == 0) || (v.next_cast_reduction_tu > 0 && v.next_cast_duration_tu > 0))
                && ((v.optional_damage_dice_count == 0 && v.optional_uses_per_day == 0 && v.optional_usage_key == "") || (v.optional_damage_dice_count > 0 && v.optional_uses_per_day > 0 && !string.IsNullOrWhiteSpace(v.optional_usage_key)))
                && ((v.refund_paid_mp_percent == 0 && v.refund_min_damaged_enemies == 0 && v.refund_max_mp == 0 && v.refund_cooldown_tu == 0 && v.refund_max_uses_per_battle == 0)
                    || (v.refund_paid_mp_percent > 0 && v.refund_paid_mp_percent <= 100
                        && (v.refund_trigger == "insight_consumed" ? v.refund_min_damaged_enemies == 0 : v.refund_min_damaged_enemies > 0)
                        && (v.refund_cap_kind == "paid_cost_percent_only" ? v.refund_max_mp == 0 : v.refund_max_mp > 0)
                        && v.refund_cooldown_tu > 0 && v.refund_max_uses_per_battle > 0));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_SPELL_MODIFIER_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".spell_modifiers",
                    $"modifier {v?.modifier_id} requires a unique identity, known damage tag, and complete bounded modifier groups "
                    + $"(refund={v?.refund_trigger}/{v?.refund_cap_kind}, refund_values={v?.refund_paid_mp_percent}/{v?.refund_min_damaged_enemies}/{v?.refund_max_mp}/{v?.refund_cooldown_tu}/{v?.refund_max_uses_per_battle}, "
                    + $"insight={v?.insight_duration_tu}/{v?.insight_save_penalty}/{v?.insight_equipment_skill_ids.Count}, match={ValidSpellMatch(v?.qualified_damage_tags_any, v?.qualified_effect_categories_any)})");
        }
    }

    private static bool ValidSpellDice(int count, int sides) =>
        (count == 0 && sides == 0) || (count > 0 && count <= 20 && sides >= 2 && sides <= 100);

    internal static bool ValidSpellMatch(IReadOnlyList<Godot.StringName> tags, IReadOnlyList<Godot.StringName> categories)
    {
        if (tags == null || categories == null) return false;
        var seen = new HashSet<Godot.StringName>();
        foreach (var tag in tags)
            if (!seen.Add(tag) || DamageTagContentRules.ToDamageTagKind(tag) == DamageTagKind.Unknown) return false;
        seen.Clear();
        foreach (var category in categories)
            if (!seen.Add(category) || !CombatEffectCategoryContentRules.IsKnownCategory(category)) return false;
        return true;
    }

    // --- Stealth ---
    private static void ValidateStealthProfiles(EquipmentAbilityBindingImportModel binding,
        EquipmentAbilityContentValidationContext context, List<string> errors)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in binding.stealth_profiles)
        {
            bool valid = p != null && !string.IsNullOrWhiteSpace(p.profile_id) && ids.Add(p.profile_id)
                && EquipmentStealthOperationKinds.TryParse(p.operation, out var operation)
                && p.duration_tu >= 0 && p.radius >= 0 && p.perception_penalty >= 0
                && p.ap_cost_override >= -1 && p.rear_attack_bonus >= 0
                && p.target_hp_percent_exclusive >= 0 && p.target_hp_percent_exclusive <= 100
                && (!p.once_per_accepted_action || !string.IsNullOrWhiteSpace(p.usage_group_id))
                && (operation is EquipmentStealthOperationKind.None or EquipmentStealthOperationKind.BonusStep || p.skill_id != "")
                && (operation is EquipmentStealthOperationKind.None or EquipmentStealthOperationKind.Search or EquipmentStealthOperationKind.BonusStep || p.duration_tu > 0
                    || (operation == EquipmentStealthOperationKind.SuppressSound && p.ends_after_next_action))
                && (!p.block_while_effect_active || p.effect_group_id != "")
                && (!p.ordinary_execution || (p.skill_id != "" && p.require_unaware_target && p.target_hp_percent_exclusive > 0))
                && (!p.ends_after_next_action || operation == EquipmentStealthOperationKind.SuppressSound)
                && (!p.require_observed_landing || p.skill_id != "")
                && (operation != EquipmentStealthOperationKind.SeeInvisible || p.radius > 0)
                && (p.ap_cost_override < 0 || p.skill_id != "")
                && p.smoke_duration_tu >= 0
                && (operation != EquipmentStealthOperationKind.SmokeHide || (p.smoke_duration_tu > 0 && p.radius >= 0))
                && (p.smoke_duration_tu == 0 || operation == EquipmentStealthOperationKind.SmokeHide)
                && (p.smoke_subgroup_id == "" || p.smoke_group_id != "")
                && (p.ignore_own_smoke_group_id == "" || operation == EquipmentStealthOperationKind.None)
                && (operation == EquipmentStealthOperationKind.BonusStep
                    ? p.bonus_step != null && p.skill_id == "" && p.usage_group_id != ""
                        && p.bonus_step.max_distance > 0 && p.bonus_step.cooldown_tu > 0
                        && p.bonus_step.smoke_radius >= 0 && p.bonus_step.smoke_duration_tu >= 0
                        && (p.bonus_step.smoke_duration_tu == 0 || p.bonus_step.smoke_group_id != "")
                        && (p.bonus_step.smoke_subgroup_id == "" || p.bonus_step.smoke_group_id != "")
                    : p.bonus_step == null);
            if (p != null)
                valid &= (p.skill_id == "" || context.KnownSkillDefinitions.ContainsKey(p.skill_id))
                    && (p.required_status_id == "" || context.KnownStatusIds.Contains(p.required_status_id));
            if (!valid)
                EquipmentAbilityContentRegistry.AddError(errors, "EQA_STEALTH_PROFILE_INVALID",
                    EquipmentAbilityContentRegistry.BindingPath(binding) + ".stealth_profiles",
                    "Stealth profiles require unique identifiers, a supported operation, consistent skill/usage and nonnegative limits.");
        }
    }
}
