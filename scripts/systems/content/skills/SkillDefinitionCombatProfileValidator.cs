using System.Linq;
using System;
using System.Collections.Generic;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal sealed class SkillDefinitionCombatProfileValidator
{
    // Keep the supported execution surface explicit until ordered mixtures and
    // alternative targeting have canonical preview and AI consumers.
    private static void AppendStatusTickAdvanceProfileErrors(
        ICollection<string> errors, string skillId,
        SkillDefinition skill, CombatSkillDefinition profile)
    {
        bool HasAdvance(IReadOnlyList<CombatEffectDefinition> effects) =>
            effects.Any(e => e?.EffectKind == BattleEffectKind.AdvanceStatusTicks);
        bool hasRoot = HasAdvance(profile.EffectDefinitions);
        if (HasAdvance(profile.PassiveEffectDefinitions)
            || profile.CastVariants.Any(v => v != null && HasAdvance(v.EffectDefinitions)))
            errors.Add($"Skill {skillId} advance_status_ticks must be a root active effect, not passive or cast-variant content.");
        if (!hasRoot)
            return;
        if (profile.TargetMode != "unit" || profile.TargetSelectionMode != "single_unit"
            || profile.TargetTeamFilter != "enemy" || profile.SpecialResolutionProfileId != ""
            || profile.CastVariants.Count != 0 || profile.AllowRepeatTarget)
            errors.Add($"Skill {skillId} advance_status_ticks requires a single enemy unit and no special resolution or cast variants.");
        for (int level = 0; level <= Math.Max(skill?.MaxLevel ?? 0, 0); level++)
        {
            var active = profile.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            if (active.Length != 1 || active[0].EffectKind != BattleEffectKind.AdvanceStatusTicks
                || profile.GetEffectiveAreaPattern(level) != "single"
                || profile.GetEffectiveCastingTimeTu(level) != 0
                || profile.GetEffectiveAttackResolutionMode(level) != CombatSkillAttackResolutionMode.DirectEffect)
                errors.Add($"Skill {skillId} advance_status_ticks level {level} requires one standalone, immediate direct effect with a single-unit area.");
        }
    }

    private readonly SkillDefinitionDamageEffectValidator _damageEffectValidator;
    private readonly SkillDefinitionExecuteEffectValidator _executeEffectValidator;

    private static void AppendGroundPresentationErrors(
        ICollection<string> errors, StringName skillId, CombatSkillDefinition profile, SkillDefinition skill)
    {
        if (!Enum.IsDefined(profile.AttackDeliveryKind))
            errors.Add($"Skill {skillId} combat_profile.attack_delivery_kind must be registered.");
        if (!Enum.IsDefined(profile.GroundPresentationStyle))
        {
            errors.Add($"Skill {skillId} combat_profile.ground_presentation_style must be registered.");
            return;
        }
        if (profile.GroundPresentationStyle == BattleGroundPresentationStyle.None)
            return;

        // Ground targeting consumes one coordinate; SingleUnit is the existing
        // content default for ground profiles whose selection mode is omitted.
        string requiredOrigin = profile.GroundPresentationStyle == BattleGroundPresentationStyle.DirectionalBeam ? "caster" : "target";
        bool arrowRain = profile.GroundPresentationStyle == BattleGroundPresentationStyle.ArrowRain;
        if (profile.TargetModeKind != BattleTargetMode.Ground
            || profile.TargetSelectionModeKind is not (BattleTargetSelectionMode.SingleUnit or BattleTargetSelectionMode.SingleCoord)
            || profile.MinTargetCount != 1 || profile.MaxTargetCount != 1
            || profile.AreaOriginMode != requiredOrigin
            || profile.SpecialResolutionProfileId != "" || (!arrowRain && profile.CastVariants.Count != 0)
            || profile.Windup != null)
            errors.Add($"Skill {skillId} combat_profile.ground_presentation_style requires a single ground anchor with {requiredOrigin} area origin, no special resolution or windup, and only supported cast variants.");

        // Arrow rain captures the authoritative expanded/clipped cells. Its variants
        // may select a square corner, but cannot replace effects or targeting.
        if (arrowRain && profile.CastVariants.Any(variant => variant == null
            || variant.EffectDefinitions.Count != 0
            || (variant.TargetMode != "" && variant.TargetMode != "ground")
            || variant.RequiredCoordCount != 1
            || variant.FootprintPatternKind != CombatCastFootprintPattern.Single
            || variant.ProjectileKindOverride != ""))
            errors.Add($"Skill {skillId} arrow rain only supports single-anchor area variants without effect or projectile overrides.");

        for (int level = 0; level <= Math.Max(skill?.MaxLevel ?? 0, 0); level++)
        {
            if (profile.GetEffectiveCastingTimeTu(level) != 0)
                errors.Add($"Skill {skillId} combat_profile.ground_presentation_style requires immediate ground release at level {level}.");
            if (arrowRain && (string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                || profile.GetEffectiveAreaPattern(level) != "radius"
                || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level) && e.EffectKind == BattleEffectKind.Damage) != 1
                || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                    && (e.EffectKind is not (BattleEffectKind.Damage or BattleEffectKind.TerrainEffect)
                        || (e.EffectKind == BattleEffectKind.Damage && !e.ResolveAsWeaponAttack)))))
                errors.Add($"Skill {skillId} arrow rain requires a radius, an explicit animation profile, one weapon damage effect and optional terrain effects at level {level}.");
            if (profile.GroundPresentationStyle is BattleGroundPresentationStyle.FrostCollapse or BattleGroundPresentationStyle.RadialWave
                && (string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                    || profile.GetEffectiveAreaPattern(level) != "radius"
                    || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level)) != 1
                    || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                        && (e.EffectKind != BattleEffectKind.Damage || e.ResolveAsWeaponAttack))))
                errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires a radius, an explicit animation profile, and one direct damage effect at level {level}.");
            if ((profile.GroundPresentationStyle == BattleGroundPresentationStyle.MeteorFall
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.HailStorm
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.CrystalPike
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.GravitySink
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.StormCall
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.ObsidianShards
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.ArcaneCataclysm
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.GraveMist
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.TempestRing
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.SunflareBomb
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.TerraPulse
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.Thunderclap
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.BallLightning
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.Whiteout
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.GlitterDust
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.ApocalypseWord
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.HallucinatoryField
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.LivingMeteor
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.Quicksand
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.SilenceOrb
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.Skybreaker
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.StarfallGate
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.StaticField
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.StormNexus
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.WitherField
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.ColdSnap
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.DispelWave
                || profile.GroundPresentationStyle == BattleGroundPresentationStyle.PermafrostField)
                && (string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                    || profile.GetEffectiveAreaPattern(level) != "radius"
                    || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level) && e.EffectKind == BattleEffectKind.Damage) != 1
                    || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                        && (e.ResolveAsWeaponAttack || e.EffectKind is not (BattleEffectKind.Damage or BattleEffectKind.Status)))))
                errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires a radius, an explicit animation profile, one direct damage effect and optional status effects at level {level}.");
            // Directional single-contact effects consume frozen target-centered cells.
            // Different art players do not change the authored line/cone settlement.
            string directionalShape = profile.GroundPresentationStyle switch
            {
                BattleGroundPresentationStyle.ArcNet => "line",
                BattleGroundPresentationStyle.FaultLine => "line",
                BattleGroundPresentationStyle.FlameSpear => "line",
                BattleGroundPresentationStyle.GlacierEdge => "line",
                BattleGroundPresentationStyle.PhaseBeam => "line",
                BattleGroundPresentationStyle.SoulChain => "line",
                BattleGroundPresentationStyle.ConfusionWave => "cone",
                BattleGroundPresentationStyle.PrismSpray => "cone",
                BattleGroundPresentationStyle.ScorchWave => "cone",
                BattleGroundPresentationStyle.Snowblind => "cone",
                BattleGroundPresentationStyle.InfernoPillar => "line",
                BattleGroundPresentationStyle.MudWave => "cone",
                BattleGroundPresentationStyle.PhoenixArc => "line",
                BattleGroundPresentationStyle.PlasmaBeam => "line",
                BattleGroundPresentationStyle.StoneSpike => "line",
                BattleGroundPresentationStyle.ThunderLance => "line",
                BattleGroundPresentationStyle.VoidSpike => "line",
                _ => "",
            };
            if (directionalShape != "" && (profile.GetEffectiveAreaPattern(level) != directionalShape
                || profile.AreaDirectionMode != "target_vector"
                || string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level)
                    && e.EffectKind == BattleEffectKind.Damage) != 1
                || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                    && (e.ResolveAsWeaponAttack || e.EffectKind is not (BattleEffectKind.Damage or BattleEffectKind.Status)))))
                errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires a target-vector {directionalShape}, an explicit animation profile, one direct damage and optional statuses at level {level}.");
            // Local bursts use target-centered, non-directional footprints. Directional
            // line/cone shapes belong to the dedicated presentation families above.
            if (profile.GroundPresentationStyle is BattleGroundPresentationStyle.EmberMine
                or BattleGroundPresentationStyle.RunicTrap or BattleGroundPresentationStyle.ManaLeech
                or BattleGroundPresentationStyle.ArcaneTurret
                or BattleGroundPresentationStyle.CrystalSentinel
                or BattleGroundPresentationStyle.EmberWisp
                or BattleGroundPresentationStyle.FrostSprite)
            {
                string shape = profile.GetEffectiveAreaPattern(level).ToString();
                if ((shape != "single" && shape != "cross" && shape != "diamond")
                    || string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                    || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level)
                        && e.EffectKind == BattleEffectKind.Damage) != 1
                    || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                        && (e.ResolveAsWeaponAttack || e.EffectKind is not (BattleEffectKind.Damage or BattleEffectKind.Status))))
                    errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires a single/cross/diamond area, an explicit animation profile, one direct damage and optional statuses at level {level}.");
            }
            // Pure status areas share the same authoritative cells/contact snapshots.
            // Their templates cannot quietly add weapon hits, damage or terrain ticks.
            if (profile.GroundPresentationStyle is BattleGroundPresentationStyle.ArcaneAegis or BattleGroundPresentationStyle.ManaFont or BattleGroundPresentationStyle.MassHypnosis or BattleGroundPresentationStyle.NullZone or BattleGroundPresentationStyle.SleepDust or BattleGroundPresentationStyle.SpellTotem or BattleGroundPresentationStyle.Spellward
                && (string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                    || profile.GetEffectiveAreaPattern(level) != "radius"
                    || profile.GetEffectiveAttackResolutionMode(level) != CombatSkillAttackResolutionMode.DirectEffect
                    || !profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level))
                    || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                        && (e.ResolveAsWeaponAttack || e.EffectKind != BattleEffectKind.Status))))
                errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires an immediate radius of status effects and an explicit animation profile at level {level}.");
            if (profile.GroundPresentationStyle is BattleGroundPresentationStyle.RimeBurst or BattleGroundPresentationStyle.Sandstorm
                && (string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                    || profile.GetEffectiveAreaPattern(level) != "radius"
                    || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level) && e.EffectKind == BattleEffectKind.Damage) != 1
                    || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level) && e.EffectKind == BattleEffectKind.TerrainEffect) > 1
                    || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                        && (e.ResolveAsWeaponAttack
                            || e.EffectKind is not (BattleEffectKind.Damage or BattleEffectKind.Status or BattleEffectKind.TerrainEffect)
                            || (e.EffectKind == BattleEffectKind.TerrainEffect
                                && e.TickEffectType != "none" && e.TickEffectType != "movement_cost")))))
                errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires one direct damage and at most one non-damaging field at level {level}.");
            if (profile.GroundPresentationStyle == BattleGroundPresentationStyle.RadialWave && profile.GetEffectiveRangeValue(level) != 0)
                errors.Add($"Skill {skillId} radial wave requires a source-centered range of zero at level {level}.");
            if (profile.GroundPresentationStyle is BattleGroundPresentationStyle.TerraPulse or BattleGroundPresentationStyle.Thunderclap
                && profile.GetEffectiveRangeValue(level) != 0)
                errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires a source-centered range of zero at level {level}.");
            if (profile.GroundPresentationStyle is BattleGroundPresentationStyle.FrostCone or BattleGroundPresentationStyle.FlameCone
                && (profile.GetEffectiveAreaPattern(level) != (profile.GroundPresentationStyle == BattleGroundPresentationStyle.FlameCone ? "cone" : "narrow_cone")
                    || profile.AreaDirectionMode != "target_vector"
                    || string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                    || profile.EffectDefinitions.Count(e => e.IsUnlockedAtSkillLevel(level) && e.EffectKind == BattleEffectKind.Damage) != 1
                    || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                        && (e.ResolveAsWeaponAttack || e.EffectKind is not (BattleEffectKind.Damage or BattleEffectKind.Status)))))
                errors.Add($"Skill {skillId} {profile.GroundPresentationStyle} requires its target-vector cone shape, an explicit animation profile, one direct damage effect and optional status effects at level {level}.");
            if (profile.GroundPresentationStyle == BattleGroundPresentationStyle.DirectionalBeam
                && (profile.GetEffectiveAreaPattern(level) != "line" || profile.AreaDirectionMode != "target_vector"
                    || string.IsNullOrEmpty(profile.AnimationProfileId.ToString())
                    || profile.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).Count() != 1
                    || profile.EffectDefinitions.Any(e => e.IsUnlockedAtSkillLevel(level)
                        && (e.EffectKind != BattleEffectKind.Damage || e.ResolveAsWeaponAttack))))
                errors.Add($"Skill {skillId} directional beam requires a caster target-vector line, an explicit animation profile, and one direct damage effect at level {level}.");
        }
    }

    internal SkillDefinitionCombatProfileValidator(
        SkillDefinitionDamageEffectValidator damageEffectValidator,
        SkillDefinitionExecuteEffectValidator executeEffectValidator
    )
    {
        _damageEffectValidator = damageEffectValidator;
        _executeEffectValidator = executeEffectValidator;
    }

    private static readonly System.Collections.Generic.Dictionary<string, string> TypedEffectParamTargets =
        new()
        {
            { "dice_count", "dice_count" },
            { "dice_sides", "dice_sides" },
            { "dice_bonus", "dice_bonus" },
            { "base_sides", "dice_sides_base" },
            { "con_mod_sides", "dice_sides_per_constitution_mod" },
            { "will_mod_sides", "dice_sides_per_willpower_mod" },
            { "dice_sides_base", "dice_sides_base" },
            { "dice_sides_per_constitution_mod", "dice_sides_per_constitution_mod" },
            { "dice_sides_per_willpower_mod", "dice_sides_per_willpower_mod" },
            { "shield_family", "shield_family" },
            { "runtime_pre_resistance_damage_multiplier", "pre_resistance_damage_multiplier" },
            { "dr_bypass_tag", "dr_bypass_tag" },
            { "hp_ratio_threshold_percent", "hp_ratio_threshold_percent" },
            { "bonus_damage_dice_count", "bonus_damage_dice_count" },
            { "bonus_damage_dice_sides", "bonus_damage_dice_sides" },
            { "bonus_damage_dice_bonus", "bonus_damage_dice_bonus" },
            { "add_weapon_dice", "add_weapon_dice" },
            { "requires_weapon", "requires_weapon" },
            { "use_weapon_physical_damage_tag", "use_weapon_physical_damage_tag" },
            { "resolve_as_weapon_attack", "resolve_as_weapon_attack" },
            { "allow_repeat_hits_across_steps", "allow_repeat_hits_across_steps" },
            { "prevent_repeat_target", "prevent_repeat_target" },
            { "save_dc_bonus", "save_dc_bonus" },
            { "base_chain_radius", "chain_base_hop_range" },
            { "wet_chain_radius", "chain_conductive_hop_range" },
            { "bonus_terrain_effect_id", "chain_conductive_terrain_effect_ids" },
            { "stop_on_miss", "stop_on_miss" },
            { "stop_on_target_down", "stop_on_target_down" },
            { "fixed_attack_count", "fixed_attack_count" },
            { "follow_up_damage_multiplier_percent", "follow_up_damage_multiplier_percent" },
            { "follow_up_attack_roll_bonus_curve", "follow_up_attack_roll_bonus_curve" },
            { "remove_harmful", "remove_harmful" },
            { "remove_harmful_from_allies", "remove_harmful_from_allies" },
            { "remove_beneficial", "remove_beneficial" },
            { "remove_beneficial_from_enemies", "remove_beneficial_from_enemies" },
            { "require_damage_applied", "require_damage_applied" },
            { "lifetime_policy", "lifetime_policy" },
            { "move_cost_delta", "move_cost_delta" },
            { "min_hp_after_damage", "min_hp_after_damage" },
            { "threshold_base_value", "threshold_base_value" },
            { "threshold_level_anchor", "threshold_level_anchor" },
            { "threshold_level_bonus_per_delta", "threshold_level_bonus_per_delta" },
            { "threshold_max_hp_ratio_percent", "threshold_max_hp_ratio_percent" },
            { "threshold_cap_max_hp_ratio_percent", "threshold_cap_max_hp_ratio_percent" },
            { "soul_fracture_duration_tu", "soul_fracture_duration_tu" },
            { "heal_multiplier_percent", "heal_multiplier_percent" },
            { "shield_gain_multiplier_percent", "shield_gain_multiplier_percent" },
            { "attack_roll_penalty", "attack_roll_penalty" },
            { "attack_roll_bonus", "attack_roll_bonus" },
            { "attack_roll_advantage", "attack_roll_advantage" },
            { "consume_on_next_attack_check", "consume_on_next_attack_check" },
            { "consume_on_next_save", "consume_on_next_save" },
            { "undispellable", "undispellable" },
            { "dispellable_magic", "dispellable_magic" },
            { "dispellable_harmful_magic", "dispellable_harmful_magic" },
            { "dispellable_beneficial_magic", "dispellable_beneficial_magic" },
            { "mitigation_tier", "mitigation_tier" },
            { "counts_as_debuff_override", "counts_as_debuff_override" },
            { "counts_as_debuff", "counts_as_debuff" },
            { "lock_counterattack", "lock_counterattack" },
            { "lock_guard", "lock_guard" },
            { "lock_dodge_bonus", "lock_dodge_bonus" },
            { "incoming_attack_roll_disadvantage", "incoming_attack_roll_disadvantage" },
            { "lock_crit", "lock_crit" },
            { "save_bonus", "save_bonus" },
            { "control_save_bonus", "control_save_bonus" },
            { "save_advantage_tags", "save_advantage_tags" },
            { "save_disadvantage_tags", "save_disadvantage_tags" },
            { "save_immunity_tags", "save_immunity_tags" },
            { "save_tags", "save_advantage_tags/save_disadvantage_tags/save_immunity_tags" },
            { "secondary_hit_save_bonus", "control_save_bonus" },
            { "passive_reduction", "passive_reduction" },
            { "content_dr", "content_dr" },
            { "guard_block", "guard_block" },
            { "main_skill_lock_other_debuff_count", "main_skill_lock_other_debuff_count" },
            { "ap_gain", "ap_gain" },
            { "free_move_points_gain", "free_move_points_gain" },
            { "heal_to_hp_percent_floor", "heal_to_hp_percent_floor" },
            { "heal_missing_hp_percent", "heal_missing_hp_percent" },
            { "max_affected_targets", "max_affected_targets" },
            { "exclude_source", "exclude_source" },
            { "target_order", "target_order" },
            {
                "charge_trap_immunity_min_skill_level",
                "charge_trap_immunity_min_skill_level"
            },
        };

    internal void AppendCombatProfileValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile
    )
    {
        AppendCombatProfileValidationErrors(errors, skillId, combatProfile, null);
    }

    internal void AppendCombatProfileValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile,
        SkillDefinition skillDef
    )
    {
        AppendGroundPresentationErrors(errors, skillId, combatProfile, skillDef);
        if (combatProfile.SkillId != "" && combatProfile.SkillId != skillId)
            errors.Add($"Skill {skillId} combat_profile.skill_id must match skill_id.");
        if (
            combatProfile.RequireApplicableRecoveryTarget
            && (
                combatProfile.EffectDefinitions.Count == 0
                || combatProfile.EffectDefinitions.Any(
                    effect =>
                        effect == null
                        || effect.EffectKind
                            is not (BattleEffectKind.Heal or BattleEffectKind.DispelMagic)
                )
            )
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile require_applicable_recovery_target requires one or more heal/dispel_magic effects and no other effect kinds."
            );
        }
        if (combatProfile.TargetMode == "")
            errors.Add($"Skill {skillId} combat_profile is missing target_mode.");
        else if (
            !CombatSkillTargetingContentRules.IsValidCombatTargetMode(combatProfile.TargetMode)
        )
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported target_mode {combatProfile.TargetMode}; expected one of {CombatSkillTargetingContentRules.ValidCombatTargetModeLabel()}."
            );

        if (combatProfile.TargetTeamFilter == "")
            errors.Add($"Skill {skillId} combat_profile is missing target_team_filter.");
        else if (
            !CombatTargetTeamContentRules.IsValidSkillTargetTeamFilter(
                combatProfile.TargetTeamFilter
            )
        )
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported target_team_filter {combatProfile.TargetTeamFilter}; expected one of {CombatTargetTeamContentRules.ValidSkillTargetTeamFilterLabel()}."
            );

        if (combatProfile.TargetSelectionMode == "")
            errors.Add($"Skill {skillId} combat_profile is missing target_selection_mode.");
        else if (
            !CombatSkillTargetingContentRules.IsValidTargetSelectionMode(
                combatProfile.TargetSelectionMode
            )
        )
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported target_selection_mode {combatProfile.TargetSelectionMode}; expected one of {CombatSkillTargetingContentRules.ValidTargetSelectionModeLabel()}."
            );

        if (combatProfile.SelectionOrderMode == "")
            errors.Add($"Skill {skillId} combat_profile is missing selection_order_mode.");
        else if (combatProfile.SelectionOrderModeKind == BattleTargetSelectionOrderMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported selection_order_mode {combatProfile.SelectionOrderMode}; expected one of {CombatSkillTargetingContentRules.ValidSelectionOrderModeLabel()}."
            );

        if (!CombatSkillTargetingContentRules.IsValidAreaPattern(combatProfile.AreaPattern))
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported area_pattern {combatProfile.AreaPattern}; expected one of {CombatSkillTargetingContentRules.ValidAreaPatternLabel()}."
            );
        if (combatProfile.MasteryTriggerModeKind == CombatSkillMasteryTriggerMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported mastery_trigger_mode {combatProfile.MasteryTriggerMode}."
            );
        if (combatProfile.MasteryAmountModeKind == CombatSkillMasteryAmountMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported mastery_amount_mode {combatProfile.MasteryAmountMode}."
            );
        if (combatProfile.MasteryBaseAmount < 1)
            errors.Add(
                $"Skill {skillId} combat_profile mastery_base_amount must be >= 1."
            );
        if (combatProfile.RangeValue < 0)
            errors.Add($"Skill {skillId} combat_profile range_value must be >= 0.");
        if (combatProfile.RangeMovePointCapacityMultiplier < 0)
            errors.Add(
                $"Skill {skillId} combat_profile range_move_point_capacity_multiplier must be >= 0."
            );
        if (combatProfile.WeaponRangePolicyKind == CombatWeaponRangePolicy.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported weapon_range_policy {combatProfile.WeaponRangePolicy}; expected empty, current_weapon, configured, or current_weapon_plus_configured."
            );
        if (combatProfile.AreaValue < 0)
            errors.Add($"Skill {skillId} combat_profile area_value must be >= 0.");
        if (
            (combatProfile.GroundEffectRequireFullArea
                || combatProfile.GroundEffectRequireEmpty
                || combatProfile.GroundEffectRequireTraversable)
            && combatProfile.TargetModeKind != BattleTargetMode.Ground
        )
            errors.Add(
                $"Skill {skillId} combat_profile ground effect placement requirements require target_mode=ground."
            );
        if (combatProfile.RandomChainAttackCount < 0)
            errors.Add(
                $"Skill {skillId} combat_profile random_chain_attack_count must be >= 0."
            );
        if (
            combatProfile.RandomChainAttackCount > 0
            && combatProfile.TargetSelectionModeKind != BattleTargetSelectionMode.RandomChain
        )
            errors.Add(
                $"Skill {skillId} combat_profile random_chain_attack_count requires target_selection_mode random_chain."
            );
        if (
            combatProfile.RandomChainContinueOnMiss
            && combatProfile.TargetSelectionModeKind != BattleTargetSelectionMode.RandomChain
        )
            errors.Add(
                $"Skill {skillId} combat_profile random_chain_continue_on_miss requires target_selection_mode random_chain."
            );
        if (
            combatProfile.ApCost < 0
            || combatProfile.MpCost < 0
            || combatProfile.StaminaCost < 0
            || combatProfile.MpCostPerTargetSlot < 0
            || combatProfile.StaminaCostPerTargetSlot < 0
            || combatProfile.AuraCost < 0
        )
            errors.Add($"Skill {skillId} combat_profile costs must be >= 0.");
        if (!SkillDefinitionValidationRules.IsValidTuValue(combatProfile.CooldownTu))
            errors.Add(
                $"Skill {skillId} combat_profile cooldown_tu must be 0 or a multiple of {SkillDefinitionValidationRules.TuGranularity}."
            );
        if (!SkillDefinitionValidationRules.IsValidTuValue(combatProfile.CastingTimeTu))
            errors.Add(
                $"Skill {skillId} combat_profile casting_time_tu must be 0 or a multiple of {SkillDefinitionValidationRules.TuGranularity}."
            );
        if (combatProfile.CastingMaintenanceDc < 0)
            errors.Add($"Skill {skillId} combat_profile casting_maintenance_dc must be >= 0.");
        if (combatProfile.CastingSpellControlDc < 0)
            errors.Add($"Skill {skillId} combat_profile casting_spell_control_dc must be >= 0.");
        if (!IsValidPendingCastBindingMode(combatProfile.PendingCastBindingMode))
            errors.Add(
                $"Skill {skillId} combat_profile pending_cast_binding_mode uses unsupported value {combatProfile.PendingCastBindingMode}."
            );
        if (combatProfile.AttackResolutionModeKind == CombatSkillAttackResolutionMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported attack_resolution_mode {combatProfile.AttackResolutionMode}."
            );
        if (combatProfile.AttackDefenseModeKind == CombatSkillAttackDefenseMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported attack_defense_mode {combatProfile.AttackDefenseMode}."
            );
        if (
            !CombatUnitTargetResolutionContentRules.IsValid(
                combatProfile.UnitTargetResolutionMode
            )
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported unit_target_resolution_mode {combatProfile.UnitTargetResolutionMode}; expected one of {CombatUnitTargetResolutionContentRules.ValidValueLabel()}."
            );
        }
        if (
            combatProfile.AttackRollBonusStatusId == ""
            && combatProfile.AttackRollBonusStatusStackDivisor != 0
        )
            errors.Add(
                $"Skill {skillId} combat_profile attack_roll_bonus_status_stack_divisor requires attack_roll_bonus_status_id."
            );
        if (
            combatProfile.AttackRollBonusStatusId != ""
            && combatProfile.AttackRollBonusStatusStackDivisor <= 0
        )
            errors.Add(
                $"Skill {skillId} combat_profile attack_roll_bonus_status_stack_divisor must be > 0 when attack_roll_bonus_status_id is set."
            );
        if (
            combatProfile.ProjectileKindTyped == CombatProjectileKind.Unknown
            || combatProfile.ProjectileKindTyped == CombatProjectileKind.Inherit
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported projectile_kind {combatProfile.ProjectileKind}; expected {CombatProjectileContentRules.ValidBaseKindLabel()}."
            );
        }
        bool hasCastingTime = combatProfile.CastingTimeTu > 0;
        if (hasCastingTime)
        {
            AppendCastingTimeCompatibilityErrors(errors, skillId, combatProfile, skillDef);
        }
        if (combatProfile.Windup != null)
        {
            CombatWindupDefinition windup = combatProfile.Windup;
            if (!Enum.IsDefined(windup.PresentationStyle))
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile.presentation_style must be registered."
                );
            if (combatProfile.CastingTimeTu != 0)
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile cannot be combined with casting_time_tu."
                );
            if (
                combatProfile.CastingMaintenanceDc != 0
                || combatProfile.CastingSpellControlDc != 0
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile cannot use spell casting maintenance/control DCs."
                );
            if (combatProfile.CastVariants.Count > 0)
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile cannot be combined with cast_variants."
                );
            if (
                combatProfile.SpecialResolutionProfileId != ""
                || combatProfile.RandomChainAttackCount > 0
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile cannot use special or random-chain resolution."
                );
            if (
                combatProfile.TargetModeKind != BattleTargetMode.Unit
                || combatProfile.TargetSelectionModeKind != BattleTargetSelectionMode.SingleUnit
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile requires one unit target."
                );
            if (
                skillDef?.ContingencyAutomationProfile?.CanBeStoredInContingency
                == true
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile cannot be stored in contingency."
                );
            if (windup.StaminaCostPerTier < 0 || windup.WeaponDicePerTier <= 0)
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile costs must be >= 0 and weapon_dice_per_tier must be > 0."
                );
            if (
                windup.SkillLevelTierCaps == null
                || windup.SkillLevelTierCaps.Count <= Math.Max(skillDef?.MaxLevel ?? 0, 0)
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile skill_level_tier_caps must cover levels 0 through max_level."
                );
            if (
                windup.BaseWeaponDiceMultipliers == null
                || windup.BaseWeaponDiceMultipliers.Count <= Math.Max(skillDef?.MaxLevel ?? 0, 0)
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile base_weapon_dice_multipliers must cover levels 0 through max_level."
                );
            if (
                windup.SkillLevelTierCaps != null
                && windup.SkillLevelTierCaps.Any(value => value < 0)
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile tier caps must be >= 0."
                );
            if (
                windup.BaseWeaponDiceMultipliers != null
                && windup.BaseWeaponDiceMultipliers.Any(value => value <= 0)
            )
                errors.Add(
                    $"Skill {skillId} combat_profile.windup_profile base weapon dice multipliers must be > 0."
                );
        }
        AppendDirectionalPiercingValidationErrors(errors, skillId, combatProfile, skillDef);
        AppendApproachAttackValidationErrors(errors, skillId, combatProfile, skillDef);
        CombatRearAttackDefinitionValidationRules.AppendValidationErrors(errors, skillId, combatProfile, skillDef);
        CombatLineThroughAttackDefinitionValidationRules.AppendValidationErrors(
            errors,
            skillId,
            combatProfile,
            skillDef
        );
        CombatSequentialLineHitDefinitionValidationRules.AppendValidationErrors(
            errors,
            skillId,
            combatProfile,
            skillDef
        );
        AppendSpellReactionValidationErrors(errors, skillId, combatProfile, skillDef);
        AppendRangedWeaponReactionValidationErrors(
            errors,
            skillId,
            combatProfile,
            skillDef
        );
        _executeEffectValidator.AppendTemporalReleaseSkillValidationErrors(errors, skillId, combatProfile);

        AppendSpellFateValidationErrors(errors, skillId, combatProfile);
        AppendStringNameArrayValidationErrors(
            errors,
            skillId,
            "combat_profile.delivery_categories",
            combatProfile.DeliveryCategories
        );
        AppendProjectileCategoryOwnershipErrors(
            errors,
            skillId,
            "combat_profile.delivery_categories",
            combatProfile.DeliveryCategories
        );
        foreach (
            StringName requiredCategory in CombatEffectCategoryContentRules.RequiredDeliveryCategories(
                skillDef != null && skillDef.HasTag("mage") && skillDef.HasTag("magic"),
                skillDef != null && skillDef.HasTag("dragon_breath")
            )
        )
        {
            if (!combatProfile.DeliveryCategories.Contains(requiredCategory))
                errors.Add(
                    $"Skill {skillId} combat_profile.delivery_categories must explicitly include {requiredCategory}."
                );
        }
        AppendStringNameArrayValidationErrors(
            errors,
            skillId,
            "combat_profile.required_weapon_families",
            combatProfile.RequiredWeaponFamilies
        );
        AppendStringNameArrayValidationErrors(
            errors,
            skillId,
            "combat_profile.required_weapon_type_ids",
            combatProfile.RequiredWeaponTypeIds
        );
        AppendStringNameArrayValidationErrors(
            errors,
            skillId,
            "combat_profile.excluded_weapon_families",
            combatProfile.ExcludedWeaponFamilies
        );
        AppendStringNameArrayValidationErrors(
            errors,
            skillId,
            "combat_profile.excluded_weapon_type_ids",
            combatProfile.ExcludedWeaponTypeIds
        );
        AppendUniqueStringNameArrayValidationErrors(
            errors,
            skillId,
            "combat_profile.excluded_target_creature_type_tags",
            combatProfile.ExcludedTargetCreatureTypeTags
        );
        AppendUniqueStringNameArrayValidationErrors(errors, skillId,
            "combat_profile.required_target_creature_type_tags", combatProfile.RequiredTargetCreatureTypeTags);

        foreach (
            (int overrideLevel, CombatSkillLevelOverrideImportModel levelOverride)
            in combatProfile.LevelOverrides
        )
        {
            if (overrideLevel < 0)
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel} must use a non-negative level."
                );
            foreach ((string costKey, int? costValue) in new[]
            {
                ("ap_cost", levelOverride.ApCost),
                ("mp_cost", levelOverride.MpCost),
                ("stamina_cost", levelOverride.StaminaCost),
                ("mp_cost_per_target_slot", levelOverride.MpCostPerTargetSlot),
                (
                    "stamina_cost_per_target_slot",
                    levelOverride.StaminaCostPerTargetSlot
                ),
                ("aura_cost", levelOverride.AuraCost),
            })
            {
                if (costValue < 0)
                    errors.Add(
                        $"Skill {skillId} combat_profile level override {overrideLevel}.{costKey} must be >= 0."
                    );
            }
            if (
                combatProfile.UnitTargetResolutionModeKind
                    != CombatUnitTargetResolutionMode.OrderedSlots
                && (
                    levelOverride.MpCostPerTargetSlot.HasValue
                    || levelOverride.StaminaCostPerTargetSlot.HasValue
                )
            )
            {
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel} per-target-slot costs require unit_target_resolution_mode=ordered_slots."
                );
            }
            if (
                levelOverride.CooldownTu is int cooldownTu
                && !SkillDefinitionValidationRules.IsValidTuValue(cooldownTu)
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.cooldown_tu must be 0 or a multiple of {SkillDefinitionValidationRules.TuGranularity}."
                );
            int castingTimeTu = levelOverride.CastingTimeTu ?? 0;
            if (
                levelOverride.CastingTimeTu.HasValue
                && !SkillDefinitionValidationRules.IsValidTuValue(castingTimeTu)
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.casting_time_tu must be 0 or a multiple of {SkillDefinitionValidationRules.TuGranularity}."
                );
            if (
                levelOverride.CastingMaintenanceDc is int castingMaintenanceDc
                && castingMaintenanceDc < 0
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.casting_maintenance_dc must be >= 0."
                );
            if (
                levelOverride.CastingSpellControlDc is int castingSpellControlDc
                && castingSpellControlDc < 0
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.casting_spell_control_dc must be >= 0."
                );
            if (
                levelOverride.AreaValue is int areaValue
                && areaValue < 0
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.area_value must be >= 0."
                );
            if (
                levelOverride.RangeValue is int rangeValue
                && rangeValue < 0
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.range_value must be >= 0."
                );
            if (
                levelOverride.MaxTargetCount is int maxTargetCount
                && maxTargetCount < 1
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.max_target_count must be >= 1."
                );
            if (
                levelOverride.RandomChainAttackCount is int randomChainAttackCount
                && randomChainAttackCount < 1
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.random_chain_attack_count must be >= 1."
                );
            if (
                levelOverride.RandomChainAttackCount.HasValue
                && combatProfile.TargetSelectionModeKind
                    != BattleTargetSelectionMode.RandomChain
            )
                errors.Add(
                    $"Skill {skillId} combat_profile level override {overrideLevel}.random_chain_attack_count requires target_selection_mode random_chain."
                );
            if (castingTimeTu > 0)
            {
                if (
                    combatProfile.UnitTargetResolutionModeKind
                    == CombatUnitTargetResolutionMode.OrderedSlots
                )
                {
                    errors.Add(
                        $"Skill {skillId} combat_profile level override {overrideLevel}.casting_time_tu is incompatible with ordered_slots."
                    );
                }
                AppendCastingTimeCompatibilityErrors(
                    errors,
                    skillId,
                    combatProfile,
                    skillDef,
                    $"combat_profile level override {overrideLevel}"
                );
            }
        }

        if (combatProfile.MinTargetCount <= 0)
            errors.Add($"Skill {skillId} combat_profile min_target_count must be >= 1.");
        if (combatProfile.MaxTargetCount < combatProfile.MinTargetCount)
            errors.Add(
                $"Skill {skillId} combat_profile max_target_count must be >= min_target_count."
            );
        if (
            combatProfile.TargetSelectionModeKind
            == BattleTargetSelectionMode.NearbyUnits
        )
        {
            if (combatProfile.TargetModeKind != BattleTargetMode.Unit)
                errors.Add(
                    $"Skill {skillId} combat_profile nearby_units requires target_mode=unit."
                );
            if (combatProfile.MinTargetCount != 1)
                errors.Add(
                    $"Skill {skillId} combat_profile nearby_units requires min_target_count=1."
                );
            if (combatProfile.AllowRepeatTarget)
                errors.Add(
                    $"Skill {skillId} combat_profile nearby_units requires allow_repeat_target=false."
                );
            if (
                combatProfile.SelectionOrderModeKind
                != BattleTargetSelectionOrderMode.Stable
            )
            {
                errors.Add(
                    $"Skill {skillId} combat_profile nearby_units requires selection_order_mode=stable."
                );
            }
            if (combatProfile.CastingTimeTu > 0)
                errors.Add(
                    $"Skill {skillId} combat_profile nearby_units does not support casting_time_tu; automatic targets resolve in the issuing command."
                );
        }
        if (
            combatProfile.UnitTargetResolutionModeKind
            == CombatUnitTargetResolutionMode.OrderedSlots
        )
        {
            if (combatProfile.TargetModeKind != BattleTargetMode.Unit)
                errors.Add(
                    $"Skill {skillId} combat_profile ordered_slots requires target_mode=unit."
                );
            if (
                combatProfile.TargetSelectionModeKind
                != BattleTargetSelectionMode.MultiUnit
            )
            {
                errors.Add(
                    $"Skill {skillId} combat_profile ordered_slots requires target_selection_mode=multi_unit."
                );
            }
            if (!combatProfile.AllowRepeatTarget)
                errors.Add(
                    $"Skill {skillId} combat_profile ordered_slots requires allow_repeat_target=true."
                );
            if (
                combatProfile.SelectionOrderModeKind
                != BattleTargetSelectionOrderMode.Manual
            )
            {
                errors.Add(
                    $"Skill {skillId} combat_profile ordered_slots requires selection_order_mode=manual."
                );
            }
            if (combatProfile.CastingTimeTu > 0)
                errors.Add(
                    $"Skill {skillId} combat_profile ordered_slots does not support casting_time_tu; ordered target slots must resolve in the issuing command."
                );
        }
        else if (
            combatProfile.MpCostPerTargetSlot > 0
            || combatProfile.StaminaCostPerTargetSlot > 0
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile per-target-slot costs require unit_target_resolution_mode=ordered_slots."
            );
        }
        _executeEffectValidator.AppendExecuteCombatProfileValidationErrors(errors, skillId, skillDef, combatProfile);
        AppendStatusTickAdvanceProfileErrors(errors, skillId.ToString(), skillDef, combatProfile);

        for (int effectIndex = 0; effectIndex < combatProfile.EffectDefinitions.Count; effectIndex++)
            AppendEffectValidationErrors(
                errors,
                skillId,
                combatProfile.EffectDefinitions[effectIndex],
                $"combat_profile.effect_defs[{effectIndex}]",
                skillDef
            );
        AppendChainDamageLevelWindowValidationErrors(
            errors,
            skillId,
            combatProfile.EffectDefinitions,
            "combat_profile.effect_defs"
        );

        if (
            combatProfile.PassiveEffectDefinitions != null
            && combatProfile.PassiveEffectDefinitions.Count > 0
        )
        {
            for (
                int passiveIndex = 0;
                passiveIndex < combatProfile.PassiveEffectDefinitions.Count;
                passiveIndex++
            )
            {
                CombatEffectDefinition passiveEffect = combatProfile.PassiveEffectDefinitions[passiveIndex];
                if (
                    passiveEffect != null
                    && passiveEffect.EffectKind == BattleEffectKind.Execute
                )
                {
                    errors.Add(
                        $"Skill {skillId} passive_effect_defs[{passiveIndex}] uses effect_type 'execute', which is not allowed in passive effects."
                    );
                    continue;
                }
                AppendEffectValidationErrors(
                    errors,
                    skillId,
                    passiveEffect,
                    $"combat_profile.passive_effect_defs[{passiveIndex}]",
                    skillDef
                );
            }
        }

        var seenOptionIds = new HashSet<StringName>();
        for (int optionIndex = 0; optionIndex < combatProfile.CastVariants.Count; optionIndex++)
        {
            CombatCastVariantDefinition castVariant = combatProfile.CastVariants[optionIndex];
            if (castVariant == null)
            {
                errors.Add(
                    $"Skill {skillId} combat_profile.cast_variants[{optionIndex}] failed to cast to CombatCastVariantDef."
                );
                continue;
            }
            if (castVariant.VariantId == "")
                errors.Add($"Skill {skillId} has a cast option without variant_id.");
            else if (!seenOptionIds.Add(castVariant.VariantId))
                errors.Add(
                    $"Skill {skillId} declares duplicate cast option {castVariant.VariantId}."
                );
            if (castVariant.ProjectileKindOverrideTyped == CombatProjectileKind.Unknown)
            {
                errors.Add(
                    $"Skill {skillId} cast option {castVariant.VariantId} uses unsupported projectile_kind_override {castVariant.ProjectileKindOverride}; expected {CombatProjectileContentRules.ValidOverrideKindLabel()}."
                );
            }

            if (castVariant.TargetMode == "")
                errors.Add(
                    $"Skill {skillId} cast option {castVariant.VariantId} is missing target_mode."
                );
            else if (
                castVariant.TargetModeKind == BattleTargetMode.Unknown
            )
                errors.Add(
                    $"Skill {skillId} cast option {castVariant.VariantId} uses unsupported target_mode {castVariant.TargetMode}; expected one of {CombatSkillTargetingContentRules.ValidCastVariantTargetModeLabel()}."
                );

            if (
                !CombatSkillTargetingContentRules.IsValidFootprintPattern(
                    castVariant.FootprintPattern
                )
            )
                errors.Add(
                    $"Skill {skillId} cast option {castVariant.VariantId} uses unsupported footprint_pattern {castVariant.FootprintPattern}; expected one of {CombatSkillTargetingContentRules.ValidFootprintPatternLabel()}."
                );

            if (castVariant.MinSkillLevel < 0)
                errors.Add(
                    $"Skill {skillId} cast option {castVariant.VariantId} min_skill_level must be >= 0."
                );
            else if (
                skillDef != null
                && skillDef.DynamicMaxLevelStatId == ""
                && skillDef.MaxLevel >= 0
                && castVariant.MinSkillLevel > skillDef.MaxLevel
            )
                errors.Add(
                    $"Skill {skillId} cast option {castVariant.VariantId} min_skill_level must be <= max_level {skillDef.MaxLevel}."
                );

            if (castVariant.RequiredCoordCount <= 0)
                errors.Add(
                    $"Skill {skillId} cast option {castVariant.VariantId} must have required_coord_count >= 1."
                );

            for (int effectIndex = 0; effectIndex < castVariant.EffectDefinitions.Count; effectIndex++)
                AppendEffectValidationErrors(
                    errors,
                    skillId,
                    castVariant.EffectDefinitions[effectIndex],
                    $"combat_profile.cast_variants[{optionIndex}].effect_defs[{effectIndex}]",
                    skillDef
                );
            AppendChainDamageLevelWindowValidationErrors(
                errors,
                skillId,
                castVariant.EffectDefinitions,
                $"combat_profile.cast_variants[{optionIndex}].effect_defs"
            );
        }

        AppendSourceRetreatProfileValidationErrors(
            errors,
            skillId,
            skillDef,
            combatProfile
        );
        AppendAirbornePullProfileValidationErrors(
            errors,
            skillId,
            skillDef,
            combatProfile
        );
        AppendDamageSaveFollowUpValidationErrors(errors, skillId, skillDef, combatProfile);
    }

    private static void AppendDamageSaveFollowUpValidationErrors(
        ICollection<string> errors, StringName skillId,
        SkillDefinition skill, CombatSkillDefinition profile)
    {
        bool IsFollowUp(CombatEffectDefinition effect) =>
            effect?.TriggerEventKind == CombatEffectTriggerEvent.DamageSaveFailed;
        if (profile.PassiveEffectDefinitions.Any(IsFollowUp)
            || profile.CastVariants.Any(v => v.EffectDefinitions.Any(IsFollowUp)))
            errors.Add($"Skill {skillId} damage_save_failed must be a root active effect.");
        var followUps = profile.EffectDefinitions.Where(IsFollowUp).ToArray();
        if (followUps.Length == 0) return;
        var damage = profile.EffectDefinitions.Where(e => e.EffectKind == BattleEffectKind.Damage).ToArray();
        bool groundPull = profile.TargetMode == "ground"
            && followUps.All(e => e.ForcedMoveModeKind == BattleForcedMoveMode.PullTowardCoord);
        if ((!groundPull && (profile.TargetMode != "unit" || profile.TargetSelectionMode != "single_unit"))
            || profile.TargetTeamFilter != "enemy" || profile.AttackResolutionMode != "direct_effect"
            || profile.SpecialResolutionProfileId != "" || profile.Windup != null
            || skill?.ContingencyAutomationProfile?.CanBeStoredInContingency == true)
            errors.Add($"Skill {skillId} damage_save_failed requires an ordinary single enemy direct-effect skill.");
        if (followUps.Length != 1 || profile.EffectDefinitions.Count != 2
            || damage.Length != 1 || damage[0].SaveAbility == ""
            || damage[0].SaveDc <= 0 && damage[0].SaveDcModeKind != BattleSaveDcMode.CasterSpell)
            errors.Add($"Skill {skillId} damage_save_failed requires exactly one damage save and one follow-up effect.");
        foreach (var followUp in followUps)
            if (followUp.EffectKind != BattleEffectKind.ForcedMove
                || followUp.ForcedMoveModeKind is not (BattleForcedMoveMode.PullTowardSource or BattleForcedMoveMode.PullTowardCoord or BattleForcedMoveMode.Knockback)
                || followUp.ForcedMoveDistance <= 0 || followUp.SaveDc != 0 || followUp.SaveAbility != ""
                || followUp.SaveDcModeKind == BattleSaveDcMode.CasterSpell)
                errors.Add($"Skill {skillId} damage_save_failed requires a forced push/pull without a second save.");
    }

    private static void AppendDirectionalPiercingValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile,
        SkillDefinition skillDef
    )
    {
        CombatDirectionalPiercingDefinition profile = combatProfile.DirectionalPiercing;
        if (profile == null)
            return;

        if (
            combatProfile.TargetModeKind != BattleTargetMode.Ground
            || combatProfile.TargetSelectionMode != new StringName("single_unit")
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile requires ground targeting with one direction coord."
            );
        }
        if (combatProfile.TargetTeamFilter != new StringName("any"))
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile requires target_team_filter any for friendly fire."
            );
        if (
            combatProfile.CastVariants.Count > 0
            || combatProfile.CastingTimeTu != 0
            || combatProfile.Windup != null
            || combatProfile.RandomChainAttackCount > 0
            || combatProfile.SpecialResolutionProfileId != ""
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile cannot combine with cast variants, delayed casting, windup, random chain, or special profiles."
            );
        }
        if (
            skillDef?.ContingencyAutomationProfile?.CanBeStoredInContingency
            == true
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile cannot be stored in contingency."
            );
        }
        if (
            combatProfile.RequiredWeaponFamilies.Count != 1
            || combatProfile.RequiredWeaponFamilies[0] != new StringName("bow")
            || combatProfile.AllowsNaturalWeapon
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile requires exactly the bow weapon family and cannot allow natural weapons."
            );
        }
        if (
            combatProfile.ProjectileKindTyped != CombatProjectileKind.CurrentWeapon
            || !combatProfile.RequiresLos
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile requires current_weapon projectile delivery and LOS."
            );
        }
        int requiredCurveLength = Math.Max(skillDef?.MaxLevel ?? 0, 0) + 1;
        if (
            profile.BaseDamagePercentCurve == null
            || profile.BaseDamagePercentCurve.Count < requiredCurveLength
            || profile.BaseDamagePercentCurve.Any(value => value <= 0)
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile base_damage_percent_curve must cover levels 0 through max_level with positive values."
            );
        }
        if (profile.SuccessfulHitDecayPercent <= 0 || profile.SuccessfulHitDecayPercent > 100)
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile successful_hit_decay_percent must be within 1..100."
            );
        if (profile.MinimumDamagePercent <= 0 || profile.MinimumDamagePercent > 100)
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile minimum_damage_percent must be within 1..100."
            );
        if (
            profile.StaminaFlatBase < 0
            || profile.StaminaRangeSquareCoefficient < 0
            || profile.StaminaStrengthSquareScale <= 0
            || profile.MinimumStaminaCost <= 0
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile stamina parameters must be non-negative with positive scale and minimum cost."
            );
        }
        if (profile.MaximumHeightDelta < 0)
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile maximum_height_delta must be >= 0."
            );
        if (combatProfile.EffectDefinitions.Count != 1)
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile requires exactly one standard weapon damage effect."
            );
            return;
        }
        CombatEffectDefinition damage = combatProfile.EffectDefinitions[0];
        if (
            damage == null
            || damage.EffectKind != BattleEffectKind.Damage
            || !damage.AddWeaponDice
            || !damage.RequiresWeapon
            || !damage.UseWeaponPhysicalDamageTag
            || !damage.ResolveAsWeaponAttack
            || damage.Power != 0
            || damage.DiceCount != 0
            || damage.DiceSides != 0
            || damage.DiceBonus != 0
            || damage.BonusDamageDiceCount != 0
            || damage.BonusDamageDiceSides != 0
            || damage.BonusDamageDiceBonus != 0
            || damage.DrBypassTag != ""
            || damage.MitigationBypassDamageTags.Count != 0
            || damage.MitigationBypassTiers.Count != 0
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.directional_piercing_profile damage must be one ordinary current-weapon attack without fixed damage or mitigation bypass."
            );
        }
    }

    private static void AppendApproachAttackValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile,
        SkillDefinition skillDef
    )
    {
        CombatApproachAttackDefinition profile = combatProfile.ApproachAttack;
        if (profile == null)
            return;

        if (
            combatProfile.TargetModeKind != BattleTargetMode.Unit
            || combatProfile.TargetFilterKind != BattleTargetFilter.Enemy
            || combatProfile.TargetSelectionMode != new StringName("single_unit")
            || combatProfile.MinTargetCount != 1
            || combatProfile.MaxTargetCount != 1
            || combatProfile.AllowRepeatTarget
            || combatProfile.MaxHitsPerTarget != 1
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile requires exactly one enemy unit target."
            );
        }
        if (
            combatProfile.WeaponRangePolicyKind
                != CombatWeaponRangePolicy.CurrentWeaponPlusConfigured
            || !combatProfile.RequiresLos
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile requires current_weapon_plus_configured range and LOS."
            );
        }
        int maxLevel = Math.Max(skillDef?.MaxLevel ?? 0, 0);
        for (int level = 0; level <= maxLevel; level++)
        {
            if (combatProfile.GetEffectiveRangeValue(level) > 0)
                continue;
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile requires a positive configured approach distance at every level."
            );
            break;
        }
        if (
            combatProfile.RequiredWeaponFamilies.Count != 0
            || combatProfile.RequiredWeaponTypeIds.Count == 0
            || combatProfile.AllowsNaturalWeapon
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile requires explicit equipped weapon type ids and cannot allow natural weapons."
            );
        }
        if (
            combatProfile.CastVariants.Count > 0
            || combatProfile.PassiveEffectDefinitions.Count > 0
            || combatProfile.CastingTimeTu != 0
            || combatProfile.Windup != null
            || combatProfile.DirectionalPiercing != null
            || combatProfile.SpellReaction != null
            || combatProfile.RandomChainAttackCount > 0
            || combatProfile.SpecialResolutionProfileId != ""
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile cannot combine with passive effects, cast variants, delayed casting, windup, directional piercing, spell reactions, random chain, or special profiles."
            );
        }
        if (
            skillDef?.ContingencyAutomationProfile?.CanBeStoredInContingency
            == true
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile cannot be stored in contingency."
            );
        }
        if (profile.MaximumPathHeightDeltaFromOrigin < 0)
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile maximum_path_height_delta_from_origin must be >= 0."
            );
        }
        if (combatProfile.EffectDefinitions.Count != 1)
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile requires exactly one standard weapon damage effect."
            );
            return;
        }

        CombatEffectDefinition damage = combatProfile.EffectDefinitions[0];
        if (
            damage == null
            || damage.EffectKind != BattleEffectKind.Damage
            || !damage.AddWeaponDice
            || !damage.RequiresWeapon
            || !damage.UseWeaponPhysicalDamageTag
            || !damage.ResolveAsWeaponAttack
            || damage.Power != 0
            || damage.DiceCount != 0
            || damage.DiceSides != 0
            || damage.DiceBonus != 0
            || damage.BonusDamageDiceCount != 0
            || damage.BonusDamageDiceSides != 0
            || damage.BonusDamageDiceBonus != 0
            || damage.DrBypassTag != ""
            || damage.MitigationBypassDamageTags.Count != 0
            || damage.MitigationBypassTiers.Count != 0
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.approach_attack_profile damage must be one ordinary current-weapon attack without fixed damage or mitigation bypass."
            );
        }
    }

    private static void AppendSpellReactionValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile,
        SkillDefinition skillDef
    )
    {
        CombatSpellReactionDefinition reaction = combatProfile?.SpellReaction;
        if (reaction == null)
            return;
        if (reaction.TriggerDeliveryCategory == "")
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile requires trigger_delivery_category."
            );
        if (reaction.ReactionSkillId == "")
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile requires reaction_skill_id."
            );
        if (reaction.ReadinessStatusId == "")
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile requires readiness_status_id."
            );
        else if (!HasStatusEffect(combatProfile.EffectDefinitions, reaction.ReadinessStatusId))
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile readiness_status_id must match a status effect in combat_profile.effect_defs."
            );
        if (reaction.RequiredWeaponFamily == "")
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile requires required_weapon_family."
            );
        else if (!combatProfile.RequiredWeaponFamilies.Contains(reaction.RequiredWeaponFamily))
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile required_weapon_family must also be present in combat_profile.required_weapon_families."
            );
        if (!BattleSaveContentRules.IsValidSaveAbility(reaction.SaveAbility))
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile uses unsupported save_ability {reaction.SaveAbility}."
            );
        if (reaction.SaveTag == "")
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile requires save_tag."
            );
        if (reaction.BaseSaveDc <= 0 || reaction.HpDamageDivisor <= 0)
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile base_save_dc and hp_damage_divisor must be > 0."
            );
        int requiredCurveLength = Math.Max(skillDef?.MaxLevel ?? 0, 0) + 1;
        if (
            reaction.AttackRollBonusBySkillLevel == null
            || reaction.AttackRollBonusBySkillLevel.Count < requiredCurveLength
        )
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile attack roll curve must cover levels 0 through max_level."
            );
        if (
            reaction.SaveDcBonusBySkillLevel == null
            || reaction.SaveDcBonusBySkillLevel.Count < requiredCurveLength
        )
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile save DC curve must cover levels 0 through max_level."
            );
        if (
            reaction.AttackRollBonusBySkillLevel != null
            && reaction.AttackRollBonusBySkillLevel.Any(value => value < 0)
        )
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile attack roll bonuses must be >= 0."
            );
        if (
            reaction.SaveDcBonusBySkillLevel != null
            && reaction.SaveDcBonusBySkillLevel.Any(value => value < 0)
        )
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile save DC bonuses must be >= 0."
            );
    }

    private static void AppendRangedWeaponReactionValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile,
        SkillDefinition skillDef
    )
    {
        CombatRangedWeaponReactionDefinition reaction =
            combatProfile?.RangedWeaponReaction;
        if (reaction == null)
            return;

        const string profilePath = "combat_profile.ranged_weapon_reaction_profile";
        if (
            combatProfile.TargetModeKind != BattleTargetMode.Unit
            || combatProfile.TargetFilterKind != BattleTargetFilter.Self
            || combatProfile.TargetSelectionModeKind != BattleTargetSelectionMode.Self
            || combatProfile.RangeValue != 0
        )
        {
            errors.Add(
                $"Skill {skillId} {profilePath} requires a range-0 self unit target."
            );
        }
        if (
            combatProfile.AttackResolutionModeKind
            != CombatSkillAttackResolutionMode.DirectEffect
        )
        {
            errors.Add(
                $"Skill {skillId} {profilePath} requires attack_resolution_mode=direct_effect on the arming cast."
            );
        }
        if (
            combatProfile.SpellReaction != null
            || combatProfile.Windup != null
            || combatProfile.DirectionalPiercing != null
            || combatProfile.ApproachAttack != null
            || combatProfile.LineThroughAttack != null
            || combatProfile.SequentialLineHit != null
            || combatProfile.SpecialResolutionProfileId != ""
            || combatProfile.RandomChainAttackCount > 0
            || combatProfile.CastVariants.Count > 0
            || combatProfile.PassiveEffectDefinitions.Count > 0
        )
        {
            errors.Add(
                $"Skill {skillId} {profilePath} cannot combine with another special resolution profile, cast variants, or passive effects."
            );
        }
        if (reaction.ReadinessStatusId == "")
            errors.Add($"Skill {skillId} {profilePath} requires readiness_status_id.");
        if (
            reaction.TriggerWeaponFamilies == null
            || reaction.TriggerWeaponFamilies.Count == 0
        )
        {
            errors.Add($"Skill {skillId} {profilePath} requires trigger_weapon_families.");
        }
        else
        {
            var seenFamilies = new HashSet<StringName>();
            foreach (StringName family in reaction.TriggerWeaponFamilies)
            {
                if (family == "" || !seenFamilies.Add(family))
                {
                    errors.Add(
                        $"Skill {skillId} {profilePath} trigger_weapon_families must be non-empty and unique."
                    );
                    break;
                }
            }
        }
        if (DamageTagContentRules.ToDamageTagKind(reaction.DamageTag) == DamageTagKind.Unknown)
        {
            errors.Add(
                $"Skill {skillId} {profilePath} uses unsupported damage_tag {reaction.DamageTag}; expected one of {DamageTagContentRules.ValidDamageTagLabel()}."
            );
        }
        if (
            CombatSkillContentRules.ToAttackDefenseMode(reaction.AttackDefenseMode)
            == CombatSkillAttackDefenseMode.Unknown
        )
        {
            errors.Add(
                $"Skill {skillId} {profilePath} uses unsupported attack_defense_mode {reaction.AttackDefenseMode}."
            );
        }
        else if (
            CombatSkillContentRules.ToAttackDefenseMode(reaction.AttackDefenseMode)
            != combatProfile.AttackDefenseModeKind
        )
        {
            errors.Add(
                $"Skill {skillId} {profilePath} attack_defense_mode must match combat_profile.attack_defense_mode."
            );
        }
        if (!reaction.TriggerOnHit && !reaction.TriggerOnMiss)
            errors.Add($"Skill {skillId} {profilePath} must trigger on hit, miss, or both.");
        if (reaction.ConsumeStatusStacks <= 0)
            errors.Add($"Skill {skillId} {profilePath} consume_status_stacks must be > 0.");

        int maxLevel = Math.Max(skillDef?.MaxLevel ?? 0, 0);
        int requiredCurveLength = maxLevel + 1;
        if (
            reaction.AttackRollBonusBySkillLevel == null
            || reaction.AttackRollBonusBySkillLevel.Count < requiredCurveLength
        )
        {
            errors.Add(
                $"Skill {skillId} {profilePath} attack roll curve must cover levels 0 through max_level."
            );
        }
        else if (
            reaction.AttackRollBonusBySkillLevel.Any(value => value < 0)
        )
        {
            errors.Add($"Skill {skillId} {profilePath} attack roll bonuses must be >= 0.");
        }

        for (int level = 0; level <= maxLevel; level++)
        {
            int activeReadinessCount = 0;
            foreach (CombatEffectDefinition effect in combatProfile.EffectDefinitions)
            {
                bool active = effect != null
                    && level >= Math.Max(effect.MinSkillLevel, 0)
                    && (effect.MaxSkillLevel < 0 || level <= effect.MaxSkillLevel);
                if (!active)
                    continue;
                if (
                    effect.EffectKind != BattleEffectKind.Status
                    || effect.StatusId != reaction.ReadinessStatusId
                )
                {
                    errors.Add(
                        $"Skill {skillId} {profilePath} may only arm its readiness status at level {level}."
                    );
                    continue;
                }
                activeReadinessCount++;
                if (
                    effect.StackBehavior != new StringName("add")
                    || effect.Power < reaction.ConsumeStatusStacks
                    || effect.StackLimit < effect.Power
                    || effect.DurationTu <= 0
                )
                {
                    errors.Add(
                        $"Skill {skillId} {profilePath} readiness status at level {level} requires add stacking, positive consumable power, stack_limit >= power, and duration_tu > 0."
                    );
                }
            }
            if (activeReadinessCount != 1)
            {
                errors.Add(
                    $"Skill {skillId} {profilePath} must resolve to exactly one readiness status at level {level}; found {activeReadinessCount}."
                );
            }
        }
    }

    private static void AppendSourceRetreatProfileValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skillDef,
        CombatSkillDefinition combatProfile
    )
    {
        if (combatProfile == null)
            return;

        int baseEffectCount = CountEffectsOfKind(
            combatProfile.EffectDefinitions,
            BattleEffectKind.SourceRetreat
        );
        int passiveEffectCount = CountEffectsOfKind(
            combatProfile.PassiveEffectDefinitions,
            BattleEffectKind.SourceRetreat
        );
        int variantEffectCount = 0;
        foreach (
            CombatCastVariantDefinition castVariant
            in combatProfile.CastVariants ?? new List<CombatCastVariantDefinition>()
        )
        {
            variantEffectCount += CountEffectsOfKind(
                castVariant?.EffectDefinitions,
                BattleEffectKind.SourceRetreat
            );
        }
        int totalEffectCount = baseEffectCount + passiveEffectCount + variantEffectCount;
        if (totalEffectCount == 0)
            return;

        if (baseEffectCount != 1 || totalEffectCount != 1)
            errors.Add(
                $"Skill {skillId} source_retreat must appear exactly once in combat_profile.effect_defs."
            );
        if (
            combatProfile.TargetModeKind != BattleTargetMode.Unit
            || combatProfile.TargetSelectionModeKind
                != BattleTargetSelectionMode.SingleUnit
            || combatProfile.MinTargetCount != 1
            || combatProfile.MaxTargetCount != 1
        )
            errors.Add(
                $"Skill {skillId} source_retreat requires one single_unit unit target."
            );
        if (combatProfile.CastingTimeTu != 0 || combatProfile.Windup != null)
            errors.Add(
                $"Skill {skillId} source_retreat cannot be combined with casting_time_tu or windup_profile because the chosen direction must execute immediately."
            );
        if (combatProfile.CastVariants.Count > 0)
            errors.Add(
                $"Skill {skillId} source_retreat cannot be placed behind cast_variants."
            );
        if (
            combatProfile.SpecialResolutionProfileId != ""
            || combatProfile.RandomChainAttackCount > 0
        )
            errors.Add(
                $"Skill {skillId} source_retreat cannot use special or random-chain resolution."
            );
        if (
            skillDef?.ContingencyAutomationProfile?.CanBeStoredInContingency
            == true
        )
            errors.Add(
                $"Skill {skillId} source_retreat cannot be stored in contingency because automatic execution has no selected direction."
            );
    }

    private static int CountEffectsOfKind(
        IReadOnlyList<CombatEffectDefinition> effects,
        BattleEffectKind expectedKind
    )
    {
        int count = 0;
        foreach (
            CombatEffectDefinition effect
            in effects ?? new List<CombatEffectDefinition>()
        )
        {
            if (effect?.EffectKind == expectedKind)
                count++;
        }
        return count;
    }

    private static void AppendAirbornePullProfileValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skillDef,
        CombatSkillDefinition combatProfile
    )
    {
        if (combatProfile == null)
            return;
        var airborneEffects = new List<CombatEffectDefinition>();
        foreach (CombatEffectDefinition effect in combatProfile.EffectDefinitions)
        {
            if (IsAirbornePullEffect(effect))
                airborneEffects.Add(effect);
        }
        bool misplaced = false;
        foreach (CombatEffectDefinition effect in combatProfile.PassiveEffectDefinitions)
            misplaced |= IsAirbornePullEffect(effect);
        foreach (CombatCastVariantDefinition variant in combatProfile.CastVariants)
        {
            foreach (
                CombatEffectDefinition effect
                in variant?.EffectDefinitions
                    ?? System.Array.Empty<CombatEffectDefinition>()
            )
                misplaced |= IsAirbornePullEffect(effect);
        }
        if (airborneEffects.Count == 0 && !misplaced)
            return;
        if (airborneEffects.Count == 0 || misplaced)
        {
            errors.Add(
                $"Skill {skillId} airborne_pull effects must be authored only in combat_profile.effect_defs."
            );
        }
        if (
            combatProfile.TargetModeKind != BattleTargetMode.Unit
            || combatProfile.TargetFilterKind != BattleTargetFilter.Enemy
            || combatProfile.TargetSelectionModeKind
                != BattleTargetSelectionMode.SingleUnit
            || combatProfile.MinTargetCount != 1
            || combatProfile.MaxTargetCount != 1
            || combatProfile.AllowRepeatTarget
        )
        {
            errors.Add(
                $"Skill {skillId} airborne_pull requires exactly one enemy unit target."
            );
        }
        if (
            combatProfile.AttackResolutionModeKind
            != CombatSkillAttackResolutionMode.DirectEffect
        )
        {
            errors.Add(
                $"Skill {skillId} airborne_pull must use attack_resolution_mode = direct_effect because it does not roll against AC."
            );
        }
        if (
            combatProfile.CastingTimeTu != 0
            || combatProfile.Windup != null
            || combatProfile.CastVariants.Count > 0
            || combatProfile.SpecialResolutionProfileId != ""
            || combatProfile.RandomChainAttackCount > 0
        )
        {
            errors.Add(
                $"Skill {skillId} airborne_pull cannot use delayed casting, windup, cast variants, special resolution, or random-chain resolution because it requires an explicit destination."
            );
        }
        if (
            skillDef?.ContingencyAutomationProfile?.CanBeStoredInContingency
            == true
        )
        {
            errors.Add(
                $"Skill {skillId} airborne_pull cannot be stored in contingency because automatic execution has no selected destination."
            );
        }
        int maxLevel = Math.Max(skillDef?.MaxLevel ?? 0, 0);
        for (int level = 0; level <= maxLevel; level++)
        {
            int activeCount = 0;
            foreach (CombatEffectDefinition effect in airborneEffects)
            {
                if (
                    level >= Math.Max(effect.MinSkillLevel, 0)
                    && (effect.MaxSkillLevel < 0 || level <= effect.MaxSkillLevel)
                )
                {
                    activeCount++;
                }
            }
            if (activeCount == 1)
                continue;
            errors.Add(
                $"Skill {skillId} airborne_pull must resolve to exactly one active forced_move effect at level {level}; found {activeCount}."
            );
        }
        foreach (CombatEffectDefinition effect in combatProfile.EffectDefinitions)
        {
            if (
                !IsAirbornePullEffect(effect)
                && effect?.TriggerEventKind
                    != CombatEffectTriggerEvent.ForcedMoveApplied
            )
            {
                errors.Add(
                    $"Skill {skillId} airborne_pull is pure control and cannot include independently resolved {effect?.EffectType} effects."
                );
            }
            if (
                effect?.TriggerEventKind == CombatEffectTriggerEvent.ForcedMoveApplied
                && effect.EffectKind
                    is not BattleEffectKind.Status
                    and not BattleEffectKind.ApplyStatus
                    and not BattleEffectKind.EraseStatus
            )
            {
                errors.Add(
                    $"Skill {skillId} forced_move_applied currently supports only status, apply_status, or erase_status follow-up effects."
                );
            }
        }
    }

    private static bool IsAirbornePullEffect(CombatEffectDefinition effect) =>
        effect?.EffectKind == BattleEffectKind.ForcedMove
        && effect.ForcedMoveModeKind == BattleForcedMoveMode.AirbornePull;

    private static bool HasStatusEffect(
        IReadOnlyList<CombatEffectDefinition> effects,
        StringName statusId
    )
    {
        foreach (
            CombatEffectDefinition effect
            in effects ?? new List<CombatEffectDefinition>()
        )
        {
            if (
                effect != null
                && (
                    effect.EffectKind == BattleEffectKind.Status
                    || effect.EffectKind == BattleEffectKind.ApplyStatus
                )
                && effect.StatusId == statusId
            )
            {
                return true;
            }
        }
        return false;
    }

    private void AppendSpellFateValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile
    )
    {
        if (combatProfile == null)
            return;
        if (combatProfile.SpellFateModeKind == CombatSpellFateMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported spell_fate_mode {combatProfile.SpellFateMode}."
            );
        if (combatProfile.SpellCriticalModeKind == CombatSpellCriticalMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported spell_critical_mode {combatProfile.SpellCriticalMode}."
            );
        if (combatProfile.BacklashModeKind == CombatSkillBacklashMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported backlash_mode {combatProfile.BacklashMode}."
            );
        if (
            combatProfile.SpellCriticalModeKind != CombatSpellCriticalMode.None
            && combatProfile.SpellFateModeKind == CombatSpellFateMode.None
        )
            errors.Add(
                $"Skill {skillId} combat_profile spell_critical_mode requires spell_fate_mode."
            );
        if (
            combatProfile.BacklashModeKind != CombatSkillBacklashMode.None
            && combatProfile.SpellFateModeKind == CombatSpellFateMode.None
        )
            errors.Add($"Skill {skillId} combat_profile backlash_mode requires spell_fate_mode.");
        if (combatProfile.AreaOriginModeKind == CombatAreaOriginMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported area_origin_mode {combatProfile.AreaOriginMode}."
            );
        if (combatProfile.AreaDirectionModeKind == CombatAreaDirectionMode.Unknown)
            errors.Add(
                $"Skill {skillId} combat_profile uses unsupported area_direction_mode {combatProfile.AreaDirectionMode}."
            );
        foreach (int protectionValue in combatProfile.FumbleProtectionCurve)
        {
            if (protectionValue < 0)
            {
                errors.Add(
                    $"Skill {skillId} combat_profile fumble_protection_curve values must be >= 0."
                );
                break;
            }
        }
        if (combatProfile.BacklashOffsetRadius < 0)
            errors.Add($"Skill {skillId} combat_profile backlash_offset_radius must be >= 0.");
        if (combatProfile.BacklashModeKind == CombatSkillBacklashMode.GroundAnchorDrift)
        {
            if (combatProfile.TargetModeKind != BattleTargetMode.Ground)
                errors.Add(
                    $"Skill {skillId} combat_profile ground_anchor_drift requires target_mode ground."
                );
            if (combatProfile.BacklashOffsetRadius <= 0)
                errors.Add(
                    $"Skill {skillId} combat_profile ground_anchor_drift requires backlash_offset_radius >= 1."
                );
        }
    }

    internal void AppendEffectValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatEffectDefinition effectDef,
        string contextLabel,
        SkillDefinition skillDef = null
    )
    {
        if (effectDef == null)
        {
            errors.Add($"Skill {skillId} has a null effect in {contextLabel}.");
            return;
        }
        if (effectDef.EffectType == "")
        {
            errors.Add($"Skill {skillId} has an effect without effect_type in {contextLabel}.");
            return;
        }
        BattleEffectKind effectKind = effectDef.EffectKind;
        if (effectDef.JumpMaxHeightDelta < 0 || (effectDef.JumpMaxHeightDelta != 0
            && (effectKind != BattleEffectKind.ForcedMove || effectDef.ForcedMoveModeKind != BattleForcedMoveMode.Jump)))
            errors.Add($"Skill {skillId} effect {contextLabel} jump_max_height_delta must be nonnegative and belongs only to jump.");
        SkillAccuracyModifierDefinitionValidationRules.AppendValidationErrors(errors, skillId, effectDef, contextLabel);
        if (effectDef.IncomingAttackRollDisadvantage
            && (effectKind is not BattleEffectKind.Status and not BattleEffectKind.ApplyStatus
                || effectDef.DurationTu <= 0))
            errors.Add($"Skill {skillId} effect {contextLabel} incoming_attack_roll_disadvantage requires a timed status effect.");
        if (effectKind == BattleEffectKind.Unknown)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported effect_type {effectDef.EffectType}."
            );
        if (effectDef.MinSkillLevel < 0)
            errors.Add($"Skill {skillId} effect {contextLabel} min_skill_level must be >= 0.");
        if (effectDef.MaxSkillLevel >= 0 && effectDef.MaxSkillLevel < effectDef.MinSkillLevel)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} max_skill_level must be >= min_skill_level or -1."
            );
        if (effectDef.TriggerEventKind == CombatEffectTriggerEvent.Unknown)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported trigger_event {effectDef.TriggerEvent}."
            );
        if (
            effectDef.TriggerEventKind == CombatEffectTriggerEvent.ForcedMoveApplied
            && effectKind
                is not BattleEffectKind.Status
                and not BattleEffectKind.ApplyStatus
                and not BattleEffectKind.EraseStatus
        )
        {
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses forced_move_applied on an unsupported effect type."
            );
        }
        if (effectDef.TriggerConditionKind == CombatEffectTriggerCondition.Unknown)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported trigger_condition {effectDef.TriggerCondition}."
            );
        if (
            !CombatTargetTeamContentRules.IsValidEffectTargetTeamFilter(
                effectDef.EffectTargetTeamFilter
            )
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported effect_target_team_filter {effectDef.EffectTargetTeamFilter}; expected one of {CombatTargetTeamContentRules.ValidEffectTargetTeamFilterLabel()}."
            );
        if (effectDef.MaxAffectedTargets < 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} max_affected_targets must be >= 0."
            );
        if (effectDef.TargetOrderKind == CombatEffectTargetOrder.Unknown)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} target_order must be empty or lowest_hp_percent_then_unit_id."
            );
        if (
            effectDef.MaxAffectedTargets > 0
            && effectDef.TargetOrderKind is not (CombatEffectTargetOrder.LowestHpPercentThenUnitId
                or CombatEffectTargetOrder.FrightenedThenLowestHpPercentThenUnitId)
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} max_affected_targets requires target_order lowest_hp_percent_then_unit_id."
            );
        if (effectDef.TargetOrder != "" && effectDef.MaxAffectedTargets <= 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} target_order requires max_affected_targets >= 1."
            );
        bool hasTargetLimiter =
            effectDef.MaxAffectedTargets != 0
            || effectDef.ExcludeSource
            || effectDef.TargetOrder != "";
        if (hasTargetLimiter && !BattleTypedNames.IsUnitPayloadEffect(effectKind))
            errors.Add(
                $"Skill {skillId} effect {contextLabel} target limiting is only supported for unit payload effects."
            );
        if (
            hasTargetLimiter
            && (
                effectKind == BattleEffectKind.ChainDamage
                || effectKind == BattleEffectKind.SourceRetreat
            )
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} target limiting is not supported by specialized chain_damage or source_retreat resolution."
            );
        if (
            hasTargetLimiter
            && skillDef?.CombatProfile?.TargetSelectionModeKind
                == BattleTargetSelectionMode.RandomChain
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} target limiting is not supported by random_chain target selection."
            );
        if (effectDef.HealToHpPercentFloor < 0 || effectDef.HealToHpPercentFloor > 100)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} heal_to_hp_percent_floor must be between 0 and 100."
            );
        if (
            effectDef.HealToHpPercentFloor != 0
            && effectKind != BattleEffectKind.Heal
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} heal_to_hp_percent_floor is only supported on heal effects."
            );
        if (effectDef.HealMissingHpPercent < 0 || effectDef.HealMissingHpPercent > 100)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} heal_missing_hp_percent must be between 0 and 100."
            );
        if (
            effectDef.HealMissingHpPercent != 0
            && effectKind != BattleEffectKind.Heal
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} heal_missing_hp_percent is only supported on heal effects."
            );
        AppendUniqueStringNameArrayValidationErrors(errors, skillId,
            $"{contextLabel}.cleanse_allowed_status_ids", effectDef.CleanseAllowedStatusIds);
        AppendUniqueStringNameArrayValidationErrors(errors, skillId,
            $"{contextLabel}.required_target_creature_type_tags", effectDef.RequiredTargetCreatureTypeTags);
        if (effectDef.RequiredTargetCreatureTypeTag != "" && effectDef.RequiredTargetCreatureTypeTags.Count > 0)
            errors.Add($"Skill {skillId} effect {contextLabel} must use singular or plural creature requirement, not both.");
        if (effectDef.HealWillpowerModifierCoefficient < 0 || effectDef.HealWillpowerModifierCoefficient > 100
            || (effectDef.HealWillpowerModifierCoefficient > 0 && (effectKind != BattleEffectKind.Heal
                || effectDef.HealMaxHpPercent <= 0 || effectDef.HealMissingHpPercent != 0 || effectDef.HealToHpPercentFloor != 0)))
            errors.Add($"Skill {skillId} effect {contextLabel} heal_willpower_modifier_coefficient requires max-HP heal and a coefficient from 0 to 100.");
        if (effectDef.CleanseExactStatusIds && (effectKind != BattleEffectKind.CleanseHarmful
            || effectDef.CleanseAllowedStatusIds.Count == 0 || effectDef.CleanseMaxStatusKinds != 0))
            errors.Add($"Skill {skillId} effect {contextLabel} cleanse_exact_status_ids requires cleanse_harmful, explicit ids and no kind limit.");
        if (effectDef.CleanseMaxStatusKinds < 0
            || ((effectDef.CleanseAllowedStatusIds.Count > 0 || effectDef.CleanseMaxStatusKinds > 0) && effectKind != BattleEffectKind.CleanseHarmful))
            errors.Add($"Skill {skillId} effect {contextLabel} cleanse selector requires cleanse_harmful and nonnegative limit.");
        if (effectDef.MovePointCapacityDelta != 0 && effectKind is not (BattleEffectKind.Status or BattleEffectKind.ApplyStatus))
            errors.Add($"Skill {skillId} effect {contextLabel} move_point_capacity_delta requires a status effect.");
        if (effectDef.HealFatalDeadOnly && effectKind != BattleEffectKind.HealFatal)
            errors.Add($"Skill {skillId} effect {contextLabel} heal_fatal_dead_only requires heal_fatal.");
        if (effectDef.HealMaxHpPercent < 0 || effectDef.HealMaxHpPercent > 100)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} heal_max_hp_percent must be between 0 and 100."
            );
        if (effectDef.HealMaxHpPercent != 0 && effectKind != BattleEffectKind.Heal)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} heal_max_hp_percent is only supported on heal effects."
            );
        if (
            effectDef.MitigationBypassRequiredTraitId != ""
            && (
                effectDef.MitigationBypassDamageTags.Count == 0
                || effectDef.MitigationBypassTiers.Count == 0
            )
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} mitigation_bypass_required_trait_id requires bypass damage tags and tiers."
            );
        if (
            effectDef.RequiredActualHpLossDamageTag != ""
            && effectKind is not (BattleEffectKind.Status or BattleEffectKind.ApplyStatus)
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} required_actual_hp_loss_damage_tag is only supported on status effects."
            );
        if (
            effectDef.DispelRequiredSaveTag != ""
            && effectKind != BattleEffectKind.DispelMagic
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} dispel_required_save_tag is only supported on dispel_magic effects."
            );
        if (effectDef.DispelRequiredStatusId != "" && effectKind != BattleEffectKind.DispelMagic)
            errors.Add($"Skill {skillId} effect {contextLabel} dispel_required_status_id is only supported on dispel_magic effects.");
        if (
            effectDef.AdditionalStatusApplications.Count > 0
            && effectKind is not (BattleEffectKind.Status or BattleEffectKind.ApplyStatus)
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} additional_status_applications are only supported on status effects."
            );
        foreach (CombatAdditionalStatusApplicationDefinition additional in effectDef.AdditionalStatusApplications)
        {
            if (additional == null || additional.StatusId == "")
                errors.Add($"Skill {skillId} effect {contextLabel} additional status_id is required.");
            if (!SkillDefinitionValidationRules.IsValidTuValue(additional?.DurationTu ?? -1))
                errors.Add($"Skill {skillId} effect {contextLabel} additional status duration_tu must be a valid TU value.");
        }
        if (
            effectDef.RequiredTargetCreatureTypeTag != ""
            && string.IsNullOrWhiteSpace(effectDef.RequiredTargetCreatureTypeTag.ToString())
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} required_target_creature_type_tag must not be whitespace."
            );
        if (!SkillDefinitionValidationRules.IsValidTuValue(effectDef.DurationTu))
            errors.Add(
                $"Skill {skillId} effect {contextLabel} duration_tu must be 0 or a multiple of {SkillDefinitionValidationRules.TuGranularity}."
            );
        if (!SkillDefinitionValidationRules.IsValidTuValue(effectDef.TickIntervalTu))
            errors.Add(
                $"Skill {skillId} effect {contextLabel} tick_interval_tu must be 0 or a multiple of {SkillDefinitionValidationRules.TuGranularity}."
            );

        if (
            effectDef.EffectKind != BattleEffectKind.Shield
            && (
                effectDef.ShieldFamily != ""
                || effectDef.ShieldAttributeModifierId != ""
                || effectDef.ShieldRollPerTarget
            )
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} shield fields are only supported on shield effects."
            );
        AppendSaveValidationErrors(errors, skillId, effectDef, contextLabel);
        SaveTagListDefinitionValidationRules.AppendValidationErrors(
            errors,
            $"Skill {skillId} effect {contextLabel}.save_advantage_tags",
            effectDef.SaveAdvantageTags
        );
        SaveTagListDefinitionValidationRules.AppendValidationErrors(
            errors,
            $"Skill {skillId} effect {contextLabel}.save_disadvantage_tags",
            effectDef.SaveDisadvantageTags
        );
        SaveTagListDefinitionValidationRules.AppendValidationErrors(
            errors,
            $"Skill {skillId} effect {contextLabel}.save_immunity_tags",
            effectDef.SaveImmunityTags
        );

        AppendPayloadCompatibilityErrors(errors, skillId, effectDef, contextLabel);
        if (effectDef.EffectKind == BattleEffectKind.AdvanceStatusTicks)
        {
            if (effectDef.Payload is not AdvanceStatusTicksEffectPayloadDefinition advance
                || advance.MaxTicks is < 1 or > 32 || advance.MaxSources is < 1 or > 8
                || string.IsNullOrWhiteSpace(advance.RequiredSourceTag.ToString())
                || CombatStatusSourceContentRules.GetStackingScope(effectDef.StatusId) != BattleStatusStackingScope.SourceDefinition)
                errors.Add($"Skill {skillId} advance_status_ticks requires a source-scoped status, max_ticks 1..32, max_sources 1..8 and a source tag.");
            if (effectDef.Power != 0 || effectDef.DiceCount != 0 || effectDef.SaveDc > 0
                || effectDef.SaveAbility != "" || effectDef.RequiresWeapon || effectDef.AddWeaponDice
                || effectDef.DurationTu != 0 || effectDef.TickIntervalTu != 0
                || effectDef.DamageTag != "" || effectDef.DamageRatioPercent != 100
                || effectDef.SaveFailureStatusOutcomes.Count != 0)
                errors.Add($"Skill {skillId} advance_status_ticks cannot add base damage, saves, weapon dice or a new duration.");
            if (effectDef.RequiredTargetStatusId != effectDef.StatusId
                || effectDef.RequiredTargetStatusMinStacks != 1
                || effectDef.EffectTargetTeamFilter != "enemy")
                errors.Add($"Skill {skillId} advance_status_ticks requires its own status at one stack and enemy effect filtering.");
        }
        AppendStringNameArrayValidationErrors(
            errors,
            skillId,
            $"effect {contextLabel} effect_tags",
            effectDef.EffectTags
        );
        AppendStringNameArrayValidationErrors(
            errors,
            skillId,
            $"effect {contextLabel} effect_categories",
            effectDef.EffectCategories
        );
        AppendProjectileCategoryOwnershipErrors(
            errors,
            skillId,
            $"effect {contextLabel} effect_categories",
            effectDef.EffectCategories
        );
        foreach (
            StringName requiredCategory in CombatEffectCategoryContentRules.RequiredEffectCategories(
                effectDef.DamageTag,
                effectDef.SaveTag,
                effectDef.EffectKind
            )
        )
        {
            if (!effectDef.EffectCategories.Contains(requiredCategory))
                errors.Add(
                    $"Skill {skillId} effect {contextLabel}.effect_categories must explicitly include {requiredCategory}."
                );
        }
        _executeEffectValidator.AppendSaveBonusByTagValidationErrors(errors, skillId, effectDef, contextLabel);
        _executeEffectValidator.AppendTemporalStatusEffectValidationErrors(errors, skillId, effectDef, contextLabel);
        AppendChainDamageValidationErrors(errors, skillId, effectDef, contextLabel);
        AppendAttributeScaledDiceValidationErrors(errors, skillId, effectDef, contextLabel);
        if (
            effectKind == BattleEffectKind.FixedRepeatAttack
            && effectDef.FixedAttackCount < 2
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} fixed_repeat_attack must set fixed_attack_count >= 2."
            );
        if (
            effectKind != BattleEffectKind.FixedRepeatAttack
            && effectDef.FixedAttackCount != 0
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} fixed_attack_count is only supported on fixed_repeat_attack."
            );
        bool isRepeatAttack =
            effectKind == BattleEffectKind.FixedRepeatAttack
            || effectKind == BattleEffectKind.RepeatAttackUntilFail;
        if (!isRepeatAttack && effectDef.FollowUpDamageMultiplierPercent != 100)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} follow_up_damage_multiplier_percent is only supported on repeat attacks."
            );
        if (isRepeatAttack && effectDef.FollowUpDamageMultiplierPercent <= 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} follow_up_damage_multiplier_percent must be > 0."
            );
        if (
            !isRepeatAttack
            && effectDef.FollowUpAttackRollBonusCurve != null
            && effectDef.FollowUpAttackRollBonusCurve.Count > 0
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} follow_up_attack_roll_bonus_curve is only supported on repeat attacks."
            );
        if (
            effectDef.FollowUpAttackRollBonusCurve != null
            && effectDef.FollowUpAttackRollBonusCurve.Any(value => value < 0)
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} follow_up_attack_roll_bonus_curve values must be >= 0."
            );
        if (
            effectKind != BattleEffectKind.SourceRetreat
            && effectDef.SourceRetreatDistance != 0
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} source_retreat_distance is only supported on source_retreat."
            );
        if (
            effectKind != BattleEffectKind.ForcedMove
            && effectDef.ForcedMoveMaxTargetBodySize != 0
        )
        {
            errors.Add(
                $"Skill {skillId} effect {contextLabel} forced_move_max_target_body_size is only supported on forced_move."
            );
        }

        // Direct damage can attach a typed skip-turn status through its failed-save branch.
        bool attachedDamageControl = effectKind == BattleEffectKind.Damage && effectDef.SaveFailureStatusId != "";
        bool hasStatusLifecycleConfiguration =
            (effectDef.SkipTurn && !attachedDamageControl)
            || effectDef.LockFacing
            || effectDef.ConsumeAfterNormalTurn
            || effectDef.StatusReapplicationPolicy != CombatStatusReapplicationPolicy.Refresh
            || effectDef.BreakOnPositiveDamage
            || SkillContentNameRules.Normalize(effectDef.OnRemovedStatusId) != ""
            || effectDef.OnRemovedStatusDurationTu != 0
            || effectDef.OnRemovedStatusNaturalExpireOnly
            || (effectDef.OnRemovedStatusSaveImmunityTags?.Count ?? 0) > 0
            || effectDef.OnRemovedStatusUndispellable
            || effectDef.OnRemovedStatusConsumeAfterNormalTurn
            || effectDef.ForcedWeaponConfusion
            || effectDef.ForcedWeaponConfusionActivationDamageDiceCount != 0
            || effectDef.ForcedWeaponConfusionActivationDamageDiceSides != 0
            || effectDef.ForcedWeaponConfusionActivationDamageMaxTriggers != 0
            || (effectDef.GrantsNonlethalDefeatEligibility && !attachedDamageControl);
        bool isStatusEffect =
            effectKind == BattleEffectKind.Status
            || effectKind == BattleEffectKind.ApplyStatus;
        if (hasStatusLifecycleConfiguration && !isStatusEffect)
        {
            errors.Add(
                $"Skill {skillId} effect {contextLabel} status lifecycle fields are only supported on status effects."
            );
        }
        if (!Enum.IsDefined(effectDef.StatusReapplicationPolicy))
            errors.Add($"Skill {skillId} effect {contextLabel} has invalid status_reapplication_policy.");

        if (
            effectKind != BattleEffectKind.Damage
            && (
                effectDef.BonusConditionTargetStatusId != ""
                || effectDef.BonusConditionTargetStatusMinStacks != 0
            )
        )
        {
            errors.Add(
                $"Skill {skillId} effect {contextLabel} bonus_condition_target_status fields are only supported on damage effects."
            );
        }

        if (effectKind == BattleEffectKind.Damage)
        {
            _damageEffectValidator.AppendDamageEffectValidationErrors(errors, skillId, effectDef, contextLabel);
        }
        else if (
            effectKind == BattleEffectKind.Status
            || effectKind == BattleEffectKind.ApplyStatus
        )
        {
            if (effectDef.StatusId == "")
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} is missing status_id."
                );
            if (effectDef.SkipTurn && effectDef.DurationTu <= 0)
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} skip_turn requires positive duration_tu."
                );
            StringName onRemovedStatusId = SkillContentNameRules.Normalize(
                effectDef.OnRemovedStatusId
            );
            bool hasOnRemovedStatusConfiguration =
                onRemovedStatusId != ""
                || effectDef.OnRemovedStatusDurationTu != 0
                || effectDef.OnRemovedStatusNaturalExpireOnly
                || (effectDef.OnRemovedStatusSaveImmunityTags?.Count ?? 0) > 0
                || effectDef.OnRemovedStatusUndispellable
                || effectDef.OnRemovedStatusConsumeAfterNormalTurn;
            if (hasOnRemovedStatusConfiguration && onRemovedStatusId == "")
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} on-removed status configuration requires on_removed_status_id."
                );
            if (
                effectDef.OnRemovedStatusDurationTu < 0
                || (
                    effectDef.OnRemovedStatusDurationTu > 0
                    && !SkillDefinitionValidationRules.IsValidTuValue(
                        effectDef.OnRemovedStatusDurationTu
                    )
                )
            )
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} on_removed_status_duration_tu must be zero or a positive TU value."
                );
            if (
                effectDef.OnRemovedStatusNaturalExpireOnly
                && effectDef.DurationTu <= 0
            )
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} on_removed_status_natural_expire_only requires positive duration_tu."
                );
            if (
                onRemovedStatusId != ""
                && onRemovedStatusId
                    == SkillContentNameRules.Normalize(effectDef.StatusId)
            )
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} on_removed_status_id must differ from status_id."
                );
            AppendStringNameArrayValidationErrors(
                errors,
                skillId,
                $"status effect in {contextLabel} on_removed_status_save_immunity_tags",
                effectDef.OnRemovedStatusSaveImmunityTags
            );
            foreach (
                StringName saveImmunityTag in
                    effectDef.OnRemovedStatusSaveImmunityTags
                        ?? new List<StringName>()
            )
            {
                if (!BattleSaveContentRules.IsValidSaveTag(saveImmunityTag))
                    errors.Add(
                        $"Skill {skillId} status effect in {contextLabel} on_removed_status_save_immunity_tags contains unsupported save tag {saveImmunityTag}."
                    );
            }
            bool hasForcedWeaponConfusionDamage =
                effectDef.ForcedWeaponConfusionActivationDamageDiceCount != 0
                || effectDef.ForcedWeaponConfusionActivationDamageDiceSides != 0
                || effectDef.ForcedWeaponConfusionActivationDamageMaxTriggers != 0;
            if (hasForcedWeaponConfusionDamage && !effectDef.ForcedWeaponConfusion)
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} forced weapon confusion damage fields require forced_weapon_confusion=true."
                );
            if (
                effectDef.ForcedWeaponConfusion && hasForcedWeaponConfusionDamage
                && (
                    effectDef.ForcedWeaponConfusionActivationDamageDiceCount <= 0
                    || effectDef.ForcedWeaponConfusionActivationDamageDiceSides <= 0
                    || effectDef.ForcedWeaponConfusionActivationDamageMaxTriggers <= 0
                )
            )
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} forced_weapon_confusion requires positive activation damage dice and max triggers."
                );
            bool hasSourceBoundWeaponBonusDice =
                effectDef.SourceBoundWeaponBonusDamageDiceCount > 0
                || effectDef.SourceBoundWeaponBonusDamageDiceSides > 0
                || effectDef.SourceBoundWeaponBonusDamageDiceBonus != 0;
            if (hasSourceBoundWeaponBonusDice)
            {
                if (effectDef.SourceBoundWeaponBonusDamageDiceCount < 1)
                    errors.Add(
                        $"Skill {skillId} status effect in {contextLabel} source_bound_weapon_bonus_damage_dice_count must be positive."
                    );
                if (effectDef.SourceBoundWeaponBonusDamageDiceSides < 1)
                    errors.Add(
                        $"Skill {skillId} status effect in {contextLabel} source_bound_weapon_bonus_damage_dice_sides must be positive."
                    );
            }
            StringName comboAttackStatusId = SkillContentNameRules.Normalize(
                effectDef.ComboAttackBonusStatusId
            );
            if (
                (comboAttackStatusId == "")
                != (effectDef.ComboAttackBonusStackDivisor <= 0)
            )
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} combo_attack_bonus_status_id and positive combo_attack_bonus_stack_divisor must be configured together."
                );
            }
            StringName upkeepResource = SkillContentNameRules.Normalize(
                effectDef.UpkeepResource
            );
            bool hasUpkeep = upkeepResource != "";
            if (
                hasUpkeep
                && CombatResourceKindUtils.FromStringName(upkeepResource)
                    == CombatResourceKind.None
            )
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} upkeep_resource is unsupported."
                );
            }
            if (hasUpkeep && effectDef.UpkeepIntervalTu <= 0)
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} upkeep_interval_tu must be positive."
                );
            }
            if (
                effectDef.UpkeepIntervalTu > 0
                && effectDef.UpkeepIntervalTu % SkillDefinitionValidationRules.TuGranularity != 0
            )
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} upkeep_interval_tu must be a multiple of {SkillDefinitionValidationRules.TuGranularity}."
                );
            }
            if (hasUpkeep && effectDef.UpkeepBaseCost <= 0)
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} upkeep_base_cost must be positive."
                );
            }
            if (
                hasUpkeep
                && (
                    effectDef.UpkeepEscalationIntervalTu <= 0
                    || effectDef.UpkeepEscalationIntervalTu
                        % System.Math.Max(effectDef.UpkeepIntervalTu, 1) != 0
                )
            )
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} upkeep_escalation_interval_tu must be a positive multiple of upkeep_interval_tu."
                );
            }
            if (hasUpkeep && effectDef.UpkeepCostMultiplier < 2)
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} upkeep_cost_multiplier must be >= 2."
                );
            }
            if (
                (hasUpkeep || effectDef.BreakOnHardControl)
                && (
                    SkillContentNameRules.Normalize(effectDef.TerminationStatusId) == ""
                    || effectDef.TerminationStatusDurationTu <= 0
                    || effectDef.TerminationAttackRollPenalty <= 0
                    || effectDef.TerminationCooldownTu <= 0
                )
            )
            {
                errors.Add(
                    $"Skill {skillId} status effect in {contextLabel} maintained status termination must configure status id, duration, attack penalty, and cooldown."
                );
            }
            _damageEffectValidator.AppendStatusDamageFilterValidationErrors(
                errors,
                skillId,
                effectDef,
                contextLabel
            );
        }
        else if (effectKind == BattleEffectKind.Shield)
        {
            bool hasFixedDiceKeys = _has_fixed_dice_fields(effectDef);
            bool hasValidFixedDiceConfig = _has_valid_fixed_dice_config(effectDef);
            bool hasValidDynamicDiceConfig = _has_valid_attribute_scaled_dice_config(effectDef);
            if (effectDef.Power <= 0 && !hasValidFixedDiceConfig && !hasValidDynamicDiceConfig)
                errors.Add(
                    $"Skill {skillId} shield effect in {contextLabel} must have power >= 1, a valid dice_count/dice_sides config, or a valid attribute-scaled dice config."
                );
            if (hasFixedDiceKeys && !hasValidFixedDiceConfig)
                errors.Add(
                    $"Skill {skillId} shield effect in {contextLabel} must set dice_count and dice_sides >= 1 together."
                );
            if (
                effectDef.DurationTu <= 0
            )
                errors.Add(
                    $"Skill {skillId} shield effect in {contextLabel} must have positive duration_tu in {SkillDefinitionValidationRules.TuGranularity} TU steps."
                );
            AttributeSnapshotIdKind shieldModifierKind =
                effectDef.ShieldAttributeModifierKind;
            if (
                effectDef.ShieldFamily != ""
                && string.IsNullOrWhiteSpace(effectDef.ShieldFamily.ToString())
            )
                errors.Add(
                    $"Skill {skillId} shield effect in {contextLabel} shield_family must not be whitespace."
                );
            if (
                effectDef.ShieldAttributeModifierId != ""
                && !AttributeSnapshot.IsAbilityModifierKind(shieldModifierKind)
            )
                errors.Add(
                    $"Skill {skillId} shield effect in {contextLabel} shield_attribute_modifier_id must name a base ability modifier."
                );
            if (
                effectDef.ShieldRollPerTarget
                && !hasValidFixedDiceConfig
                && !hasValidDynamicDiceConfig
            )
                errors.Add(
                    $"Skill {skillId} shield effect in {contextLabel} shield_roll_per_target requires a valid dice config."
                );
        }
        else if (
            effectKind == BattleEffectKind.Heal
            || effectKind == BattleEffectKind.StaminaRestore
        )
        {
            bool hasFixedDiceKeys = _has_fixed_dice_fields(effectDef);
            bool hasHpPercentFloor =
                effectKind == BattleEffectKind.Heal
                && effectDef.HealToHpPercentFloor > 0;
            bool hasMissingHpPercent =
                effectKind == BattleEffectKind.Heal
                && effectDef.HealMissingHpPercent > 0;
            bool hasMaxHpPercent =
                effectKind == BattleEffectKind.Heal
                && effectDef.HealMaxHpPercent > 0;
            if (hasFixedDiceKeys && !_has_valid_fixed_dice_config(effectDef))
                errors.Add(
                    $"Skill {skillId} {effectDef.EffectType} effect in {contextLabel} must set dice_count and dice_sides >= 1 together."
                );
            if (
                effectKind == BattleEffectKind.StaminaRestore
                && effectDef.Power <= 0
                && !_has_valid_fixed_dice_config(effectDef)
                && !_has_valid_attribute_scaled_dice_config(effectDef)
            )
                errors.Add(
                    $"Skill {skillId} stamina_restore effect in {contextLabel} must have power >= 1, a valid dice_count/dice_sides config, or a valid attribute-scaled dice config."
                );
            if (
                (hasHpPercentFloor || hasMissingHpPercent || hasMaxHpPercent)
                && (
                    effectDef.Power != 0
                    || hasFixedDiceKeys
                    || _has_attribute_scaled_dice_fields(effectDef)
                )
            )
                errors.Add(
                    $"Skill {skillId} heal effect in {contextLabel} percentage-based healing cannot be combined with power or dice healing."
                );
            if (
                (hasHpPercentFloor ? 1 : 0)
                + (hasMissingHpPercent ? 1 : 0)
                + (hasMaxHpPercent ? 1 : 0) > 1
            )
                errors.Add(
                    $"Skill {skillId} heal effect in {contextLabel} percentage-based healing modes are mutually exclusive."
                );
        }
        else if (effectKind == BattleEffectKind.TerrainEffect)
        {
            if (effectDef.TerrainEffectId == "")
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} is missing terrain_effect_id."
                );
            if (effectDef.LifetimePolicyKind == CombatEffectLifetimePolicy.Unknown)
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} lifetime_policy must be battle or timed."
                );
            if (effectDef.MoveCostDelta < 0)
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} move_cost_delta must be >= 0."
                );
            if (effectDef.OverlayPriority < 0)
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} overlay_priority must be >= 0."
                );
            if (effectDef.TerrainContactModeKind == CombatTerrainContactMode.Unknown)
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} uses unsupported terrain_contact_mode {effectDef.TerrainContactMode}."
                );
            if (
                effectDef.TerrainContactModeKind
                == CombatTerrainContactMode.InterruptMovementOnFailedSave
            )
            {
                if (effectDef.SaveDc <= 0 || effectDef.SaveAbility == "")
                    errors.Add(
                        $"Skill {skillId} terrain_effect in {contextLabel} movement interruption requires positive save_dc and save_ability."
                    );
                if (effectDef.TerrainEffectiveTriggerCount <= 0)
                    errors.Add(
                        $"Skill {skillId} terrain_effect in {contextLabel} movement interruption requires terrain_effective_trigger_count >= 1."
                    );
                if (!effectDef.TerrainRecheckFromInside)
                    errors.Add(
                        $"Skill {skillId} terrain_effect in {contextLabel} movement interruption must enable terrain_recheck_from_inside."
                    );
                if (
                    effectDef.StatusId != ""
                    || effectDef.SaveFailureStatusId != ""
                    || effectDef.SaveFailureStatusOutcomes.Count > 0
                    || effectDef.Power != 0
                    || effectDef.DiceCount != 0
                    || effectDef.DiceSides != 0
                )
                    errors.Add(
                        $"Skill {skillId} terrain_effect in {contextLabel} movement interruption cannot also author damage or status payloads."
                    );
            }
            if (effectDef.TerrainMaxActiveInstancesPerSource < 0)
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} terrain_max_active_instances_per_source must be >= 0."
                );
            if (
                effectDef.TerrainReplaceExistingFromSource
                && effectDef.TerrainMaxActiveInstancesPerSource != 1
            )
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} source replacement currently requires terrain_max_active_instances_per_source=1."
                );
            AppendStringNameArrayValidationErrors(
                errors,
                skillId,
                $"terrain_effect in {contextLabel} does_not_stack_with_status_ids",
                effectDef.DoesNotStackWithStatusIds
            );
            if (effectDef.DurationTu > 0 && effectDef.TickIntervalTu <= 0)
                errors.Add(
                    $"Skill {skillId} terrain_effect in {contextLabel} must have positive tick_interval_tu in {SkillDefinitionValidationRules.TuGranularity} TU steps."
                );
            if (effectDef.TerrainTickEffectKind == BattleTerrainEffectRuntimeKind.Status)
            {
                if (effectDef.StatusId == "")
                    errors.Add(
                        $"Skill {skillId} terrain_effect in {contextLabel} with tick_effect_type=status is missing status_id."
                    );
                if (!SkillDefinitionValidationRules.IsValidTuValue(effectDef.AppliedStatusDurationTu) || effectDef.AppliedStatusDurationTu <= 0)
                    errors.Add(
                        $"Skill {skillId} terrain_effect in {contextLabel} with tick_effect_type=status must set positive applied_status_duration_tu in {SkillDefinitionValidationRules.TuGranularity} TU steps."
                    );
            }
        }
        else if (
            effectKind == BattleEffectKind.Terrain
            || effectKind == BattleEffectKind.TerrainReplace
            || effectKind == BattleEffectKind.TerrainReplaceTo
        )
        {
            if (effectDef.TerrainReplaceTo == "")
                errors.Add(
                    $"Skill {skillId} terrain_replace effect in {contextLabel} is missing terrain_replace_to."
                );
        }
        else if (
            effectKind == BattleEffectKind.Height
            || effectKind == BattleEffectKind.HeightDelta
        )
        {
            if (effectDef.HeightDelta == 0)
                errors.Add(
                    $"Skill {skillId} height effect in {contextLabel} must have non-zero height_delta."
                );
        }
        else if (effectKind == BattleEffectKind.BodySizeCategoryOverride)
        {
            if (effectDef.StatusId == "")
                errors.Add(
                    $"Skill {skillId} body_size_category_override effect in {contextLabel} is missing status_id."
                );
            if (effectDef.BodySizeCategory == "")
                errors.Add(
                    $"Skill {skillId} body_size_category_override effect in {contextLabel} is missing body_size_category."
                );
            else if (
                !BodySizeContentRules.IsValidBodySizeCategory(effectDef.BodySizeCategory)
            )
                errors.Add(
                    $"Skill {skillId} body_size_category_override effect in {contextLabel} uses unsupported body_size_category {effectDef.BodySizeCategory}."
                );
            if (effectDef.DurationTu <= 0)
                errors.Add(
                    $"Skill {skillId} body_size_category_override effect in {contextLabel} must have positive duration_tu."
                );
        }
        else if (effectKind == BattleEffectKind.PositionSwap)
        {
            CombatSkillDefinition profile = skillDef?.CombatProfile;
            if (contextLabel.Contains("passive_effect_defs", StringComparison.Ordinal))
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} cannot be passive."
                );
            if (profile?.TargetModeKind != BattleTargetMode.Unit)
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} requires target_mode unit."
                );
            if (profile?.TargetSelectionModeKind != BattleTargetSelectionMode.SingleUnit)
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} requires target_selection_mode single_unit."
                );
            if (profile?.TargetTeamFilter != "any")
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} requires target_team_filter any."
                );
            if (profile?.RequiresLos != true)
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} requires requires_los=true."
                );
            if (effectDef.EffectTargetTeamFilter != "any")
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} requires effect_target_team_filter any."
                );
            if (!effectDef.ExcludeSource)
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} requires exclude_source=true."
                );
            if (effectDef.SaveDcModeKind != BattleSaveDcMode.CasterSpell)
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} requires save_dc_mode caster_spell for hostile targets."
                );
            if (effectDef.TriggerEventKind != CombatEffectTriggerEvent.None)
                errors.Add(
                    $"Skill {skillId} position_swap effect in {contextLabel} must resolve directly and cannot have trigger_event."
                );
        }
        else if (effectKind == BattleEffectKind.ForcedMove)
        {
            if (effectDef.ForcedMoveMode == "")
                errors.Add(
                    $"Skill {skillId} forced_move effect in {contextLabel} is missing forced_move_mode."
                );
            else if (effectDef.ForcedMoveModeKind == BattleForcedMoveMode.Unknown)
                errors.Add(
                    $"Skill {skillId} forced_move effect in {contextLabel} uses unsupported forced_move_mode {effectDef.ForcedMoveMode}."
                );
            else if (effectDef.ForcedMoveModeKind == BattleForcedMoveMode.Jump)
                _damageEffectValidator.AppendJumpEffectValidationErrors(errors, skillId, effectDef, contextLabel);
            else if (effectDef.ForcedMoveModeKind == BattleForcedMoveMode.GrappleAscent)
            {
                if (effectDef.ForcedMoveDistance != 1)
                    errors.Add(
                        $"Skill {skillId} grapple_ascent effect in {contextLabel} must have forced_move_distance = 1."
                    );
                if (effectDef.GrappleMaxHeightGain < 2)
                    errors.Add(
                        $"Skill {skillId} grapple_ascent effect in {contextLabel} must have grapple_max_height_gain >= 2."
                    );
            }
            else if (effectDef.ForcedMoveModeKind == BattleForcedMoveMode.AirbornePull)
            {
                if (effectDef.ForcedMoveDistance <= 0)
                    errors.Add(
                        $"Skill {skillId} airborne_pull effect in {contextLabel} must have forced_move_distance >= 1."
                    );
                if (
                    effectDef.ForcedMoveMaxTargetBodySize < 1
                    || effectDef.ForcedMoveMaxTargetBodySize > 4
                )
                {
                    errors.Add(
                        $"Skill {skillId} airborne_pull effect in {contextLabel} forced_move_max_target_body_size must be between 1 and 4."
                    );
                }
                if (effectDef.RequiredTargetStatusId == "")
                    errors.Add(
                        $"Skill {skillId} airborne_pull effect in {contextLabel} requires required_target_status_id."
                    );
                if (
                    effectDef.SaveDc != 0
                    || effectDef.SaveAbility != ""
                    || effectDef.SaveTag != ""
                )
                {
                    errors.Add(
                        $"Skill {skillId} airborne_pull effect in {contextLabel} cannot declare a saving throw."
                    );
                }
                if (effectDef.TriggerEventKind != CombatEffectTriggerEvent.None)
                    errors.Add(
                        $"Skill {skillId} airborne_pull effect in {contextLabel} must resolve directly and cannot have trigger_event."
                    );
            }
            else if (effectDef.ForcedMoveModeKind == BattleForcedMoveMode.WindPush)
            {
                if (effectDef.ForcedMoveDistance <= 0)
                    errors.Add(
                        $"Skill {skillId} wind_push effect in {contextLabel} must have forced_move_distance >= 1."
                    );
                if (
                    effectDef.ForcedMoveMaxTargetBodySize < 1
                    || effectDef.ForcedMoveMaxTargetBodySize > 4
                )
                {
                    errors.Add(
                        $"Skill {skillId} wind_push effect in {contextLabel} forced_move_max_target_body_size must be between 1 and 4."
                    );
                }
                if (
                    effectDef.SaveDc <= 0
                    && effectDef.SaveDcModeKind != BattleSaveDcMode.CasterSpell
                )
                {
                    errors.Add(
                        $"Skill {skillId} wind_push effect in {contextLabel} requires a saving throw."
                    );
                }
            }
            else if (effectDef.ForcedMoveDistance <= 0)
                errors.Add(
                    $"Skill {skillId} forced_move effect in {contextLabel} must have forced_move_distance >= 1."
                );
        }
        else if (effectKind == BattleEffectKind.SourceRetreat)
        {
            if (effectDef.SourceRetreatDistance <= 0)
                errors.Add(
                    $"Skill {skillId} source_retreat effect in {contextLabel} must have source_retreat_distance >= 1."
                );
        }
        else if (effectKind == BattleEffectKind.Charge)
        {
            if (effectDef.ChargeTrapImmunityMinSkillLevel < -1)
            {
                errors.Add(
                    $"Skill {skillId} charge effect in {contextLabel} charge_trap_immunity_min_skill_level must be -1 or a non-negative skill level."
                );
            }
            else if (
                skillDef != null
                && effectDef.ChargeTrapImmunityMinSkillLevel > skillDef.MaxLevel
            )
            {
                errors.Add(
                    $"Skill {skillId} charge effect in {contextLabel} charge_trap_immunity_min_skill_level must not exceed max_level {skillDef.MaxLevel}."
                );
            }
        }
        else if (effectKind == BattleEffectKind.PathStepAoe)
        {
            _damageEffectValidator.AppendPathStepAoeValidationErrors(errors, skillId, effectDef, contextLabel);
        }
        else if (effectKind == BattleEffectKind.EquipmentDurabilityDamage)
        {
            _damageEffectValidator.AppendEquipmentDurabilityDamageValidationErrors(
                errors,
                skillId,
                effectDef,
                contextLabel
            );
        }
        else if (effectKind == BattleEffectKind.Execute)
        {
            _executeEffectValidator.AppendExecuteEffectValidationErrors(errors, skillId, effectDef, contextLabel);
        }
        else if (effectKind == BattleEffectKind.GradedSaveExecute)
        {
            _executeEffectValidator.AppendGradedSaveExecuteValidationErrors(errors, skillId, effectDef, contextLabel);
        }
    }

    internal void AppendPhantasmalKillLevelDescriptionValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skillDef
    )
    {
        if (skillId != "mage_phantasmal_kill" || skillDef == null)
            return;

        var coveredLevels = new HashSet<int>(skillDef.LevelDescriptionConfigs.Keys);

        for (int level = 0; level <= 9; level++)
        {
            if (!coveredLevels.Contains(level))
                errors.Add(
                    $"Skill {skillId} level_description_configs must include level {level}."
                );
        }
    }

    internal void AppendPhantasmalKillCombatProfileValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skillDef
    )
    {
        if (skillId != "mage_phantasmal_kill" || skillDef?.CombatProfile == null)
            return;

        CombatSkillDefinition combatProfile = skillDef.CombatProfile;
        SkillDefinitionValidationRules.RequireStringName(
            errors,
            skillId,
            "combat_profile.target_mode",
            combatProfile.TargetMode,
            "ground"
        );
        SkillDefinitionValidationRules.RequireStringName(
            errors,
            skillId,
            "combat_profile.target_team_filter",
            combatProfile.TargetTeamFilter,
            "any"
        );
        SkillDefinitionValidationRules.RequireStringName(
            errors,
            skillId,
            "combat_profile.target_selection_mode",
            combatProfile.TargetSelectionMode,
            "single_coord"
        );
        SkillDefinitionValidationRules.RequireStringName(
            errors,
            skillId,
            "combat_profile.area_pattern",
            combatProfile.AreaPattern,
            "square"
        );
        SkillDefinitionValidationRules.RequireInt(errors, skillId, "combat_profile.area_value", combatProfile.AreaValue, 3);
        SkillDefinitionValidationRules.RequireStringName(
            errors,
            skillId,
            "combat_profile.special_resolution_profile_id",
            combatProfile.SpecialResolutionProfileId,
            ""
        );
    }

    private void AppendSaveValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatEffectDefinition effectDef,
        string contextLabel
    )
    {
        if (effectDef == null)
            return;
        int saveDc = effectDef.SaveDc;
        BattleSaveDcMode saveDcMode = effectDef.SaveDcModeKind;
        bool dynamicSaveDc = saveDcMode == BattleSaveDcMode.CasterSpell;
        bool hasSaveDc = saveDc > 0 || dynamicSaveDc;
        var saveAbility = SkillContentNameRules.Normalize(effectDef.SaveAbility);
        var saveDcSourceAbility = SkillContentNameRules.Normalize(
            effectDef.SaveDcSourceAbility
        );
        var saveTag = SkillContentNameRules.Normalize(effectDef.SaveTag);
        bool hasWeightedFailureOutcomes =
            effectDef.SaveFailureStatusOutcomes != null
            && effectDef.SaveFailureStatusOutcomes.Count > 0;
        if (saveDcMode == BattleSaveDcMode.Unknown)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported save_dc_mode {effectDef.SaveDcMode}."
            );
        if (saveDcMode == BattleSaveDcMode.CharacterLevel
            ? saveDc <= 0 || effectDef.SaveDcLevel11 <= 0 || effectDef.SaveDcLevel17 <= 0
            : effectDef.SaveDcLevel11 != 0 || effectDef.SaveDcLevel17 != 0)
            errors.Add($"Skill {skillId} effect {contextLabel} has invalid character-level save DC ladder.");
        if (saveDc < 0)
            errors.Add($"Skill {skillId} effect {contextLabel} save_dc must be >= 0.");
        if (effectDef.SaveDcBonus < 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} save_dc_bonus must be >= 0."
            );
        if (dynamicSaveDc && saveDc > 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} caster_spell save_dc_mode must leave static save_dc at 0."
            );
        if (effectDef.SaveDcBonus > 0 && !dynamicSaveDc)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} save_dc_bonus requires caster_spell save_dc_mode."
            );
        if (!dynamicSaveDc && saveDcSourceAbility != "")
            errors.Add(
                $"Skill {skillId} effect {contextLabel} save_dc_source_ability requires caster_spell save_dc_mode."
            );
        if (dynamicSaveDc && !BattleSaveContentRules.IsValidSaveAbility(saveDcSourceAbility))
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported save_dc_source_ability {saveDcSourceAbility}."
            );

        if (!hasSaveDc)
        {
            bool immunityOnlyStatus = effectDef.LockFacing
                && effectDef.EffectKind is BattleEffectKind.Status or BattleEffectKind.ApplyStatus;
            if (saveAbility != "")
                errors.Add(
                    $"Skill {skillId} effect {contextLabel} save_ability requires save_dc >= 1 or caster_spell save_dc_mode."
                );
            if (saveTag != "" && !immunityOnlyStatus)
                errors.Add(
                    $"Skill {skillId} effect {contextLabel} save_tag requires save_dc >= 1 or caster_spell save_dc_mode."
                );
            if (immunityOnlyStatus && saveTag != "" && !BattleSaveContentRules.IsValidSaveTag(saveTag))
                errors.Add($"Skill {skillId} effect {contextLabel} uses unsupported save_tag {saveTag}.");
            if (effectDef.SaveFailureStatusId != "")
                errors.Add(
                    $"Skill {skillId} effect {contextLabel} save_failure_status_id requires save_dc >= 1 or caster_spell save_dc_mode."
                );
            if (hasWeightedFailureOutcomes)
                errors.Add(
                    $"Skill {skillId} effect {contextLabel} save_failure_status_outcomes requires save_dc >= 1 or caster_spell save_dc_mode."
                );
            AppendWeightedSaveFailureOutcomeValidationErrors(
                errors,
                skillId,
                effectDef,
                contextLabel
            );
            if (effectDef.SavePartialOnSuccess)
                errors.Add(
                    $"Skill {skillId} effect {contextLabel} save_partial_on_success requires save_dc >= 1 or caster_spell save_dc_mode."
                );
            return;
        }

        if (!BattleSaveContentRules.IsValidSaveAbility(saveAbility))
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported save_ability {saveAbility}."
            );
        if (!BattleSaveContentRules.IsValidSaveTag(saveTag))
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses unsupported save_tag {saveTag}."
            );
        BattleEffectKind effectKind = effectDef.EffectKind;
        if (effectDef.SavePartialOnSuccess && effectKind != BattleEffectKind.Damage)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} save_partial_on_success is only supported on damage effects."
            );
        if (
            effectDef.SaveFailureStatusId != ""
            && effectKind != BattleEffectKind.Status
            && effectKind != BattleEffectKind.ApplyStatus
            && effectKind != BattleEffectKind.Damage
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} save_failure_status_id is only supported on status or damage effects."
            );
        AppendWeightedSaveFailureOutcomeValidationErrors(
            errors,
            skillId,
            effectDef,
            contextLabel
        );
    }

    private void AppendWeightedSaveFailureOutcomeValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatEffectDefinition effectDef,
        string contextLabel
    )
    {
        if (
            effectDef?.SaveFailureStatusOutcomes == null
            || effectDef.SaveFailureStatusOutcomes.Count == 0
        )
        {
            return;
        }
        if (effectDef.EffectKind != BattleEffectKind.Damage)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} save_failure_status_outcomes is only supported on damage effects."
            );
        if (effectDef.SaveFailureStatusId != "")
            errors.Add(
                $"Skill {skillId} effect {contextLabel} cannot combine save_failure_status_id with save_failure_status_outcomes."
            );

        var outcomeIds = new System.Collections.Generic.HashSet<StringName>();
        long totalWeight = 0;
        for (int index = 0; index < effectDef.SaveFailureStatusOutcomes.Count; index++)
        {
            CombatWeightedStatusOutcomeDefinition outcome =
                effectDef.SaveFailureStatusOutcomes[index];
            string outcomeLabel =
                $"{contextLabel}.save_failure_status_outcomes[{index}]";
            if (outcome == null)
            {
                errors.Add($"Skill {skillId} effect {outcomeLabel} is null.");
                continue;
            }
            StringName outcomeId = SkillContentNameRules.Normalize(outcome.OutcomeId);
            if (outcomeId == "")
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.outcome_id must be non-empty."
                );
            else if (!outcomeIds.Add(outcomeId))
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.outcome_id {outcomeId} is duplicated."
                );
            if (outcome.Weight <= 0)
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.weight must be > 0."
                );
            else
                totalWeight += outcome.Weight;

            CombatEffectDefinition statusEffect = outcome.StatusEffect;
            if (statusEffect == null)
            {
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.status_effect must be non-null."
                );
                continue;
            }
            if (
                statusEffect.EffectKind != BattleEffectKind.Status
                && statusEffect.EffectKind != BattleEffectKind.ApplyStatus
            )
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.status_effect must be status or apply_status."
                );
            if (statusEffect.EffectTargetTeamFilter != "")
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.status_effect must inherit the already-resolved target and leave effect_target_team_filter empty."
                );
            if (statusEffect.MinSkillLevel != 0 || statusEffect.MaxSkillLevel != -1)
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.status_effect cannot define an independent level window."
                );
            if (
                (statusEffect.TriggerEvent != "" && statusEffect.TriggerEvent != "none")
                || (statusEffect.TriggerCondition != ""
                    && statusEffect.TriggerCondition != "none")
            )
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.status_effect cannot define an independent trigger."
                );
            if (
                statusEffect.SaveDc > 0
                || statusEffect.SaveDcModeKind == BattleSaveDcMode.CasterSpell
                || statusEffect.SaveAbility != ""
                || statusEffect.SaveTag != ""
                || statusEffect.SaveFailureStatusId != ""
                || statusEffect.SaveFailureStatusOutcomes.Count > 0
                || statusEffect.SavePartialOnSuccess
            )
                errors.Add(
                    $"Skill {skillId} effect {outcomeLabel}.status_effect cannot define a nested save or failure outcome."
                );

            AppendEffectValidationErrors(
                errors,
                skillId,
                statusEffect,
                $"{outcomeLabel}.status_effect"
            );
        }
        if (totalWeight > int.MaxValue)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} save_failure_status_outcomes total weight exceeds {int.MaxValue}."
            );
    }

    private static void AppendPayloadCompatibilityErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatEffectDefinition effectDef,
        string contextLabel
    )
    {
        bool compatible = effectDef.EffectKind switch
        {
            BattleEffectKind.Status or BattleEffectKind.ApplyStatus =>
                effectDef.Payload is StatusEffectPayloadDefinition,
            BattleEffectKind.Heal => effectDef.Payload is HealEffectPayloadDefinition,
            BattleEffectKind.AdvanceStatusTicks => effectDef.Payload is AdvanceStatusTicksEffectPayloadDefinition,
            BattleEffectKind.EquipmentDurabilityDamage =>
                effectDef.Payload is EquipmentDurabilityDamageEffectPayloadDefinition,
            BattleEffectKind.RepeatAttackUntilFail =>
                effectDef.Payload is RepeatAttackUntilFailEffectPayloadDefinition,
            BattleEffectKind.LayeredBarrier =>
                effectDef.Payload is LayeredBarrierEffectPayloadDefinition,
            BattleEffectKind.GradedSaveExecute =>
                effectDef.Payload is GradedSaveExecuteEffectPayloadDefinition,
            BattleEffectKind.DispelMagic =>
                effectDef.Payload is DispelMagicEffectPayloadDefinition,
            BattleEffectKind.OnKillGainResources =>
                effectDef.Payload is OnKillGainResourcesEffectPayloadDefinition,
            _ => effectDef.Payload is EmptyCombatEffectPayloadDefinition,
        };
        if (!compatible)
        {
            errors.Add(
                $"Skill {skillId} effect {contextLabel} payload {effectDef.Payload?.Kind} is incompatible with effect_type {effectDef.EffectType}."
            );
        }
    }

    private void AppendChainDamageValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatEffectDefinition effectDef,
        string contextLabel
    )
    {
        CombatChainDamageDefinition chain = effectDef.ChainDamage;
        bool hasChainFields = chain != null;
        if (effectDef.EffectKind != BattleEffectKind.ChainDamage)
        {
            if (hasChainFields)
                errors.Add(
                    $"Skill {skillId} effect {contextLabel} chain fields are only supported on chain_damage effects."
                );
            return;
        }

        int baseHopRange = chain?.BaseHopRange ?? 0;
        int conductiveHopRange = chain?.ConductiveHopRange ?? 0;
        int maxTotalTargets = chain?.MaxTotalTargets ?? 0;
        int backlashHopRangeBonus = chain?.BacklashHopRangeBonus ?? 0;
        IReadOnlyList<StringName> conductiveStatusIds =
            chain?.ConductiveStatusIds ?? System.Array.Empty<StringName>();
        IReadOnlyList<StringName> conductiveTerrainEffectIds =
            chain?.ConductiveTerrainEffectIds ?? System.Array.Empty<StringName>();

        if (baseHopRange < 1)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} chain_base_hop_range must be >= 1."
            );
        if (conductiveHopRange < baseHopRange)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} chain_conductive_hop_range must be >= chain_base_hop_range."
            );
        if (
            maxTotalTargets < 0
            || maxTotalTargets == 1
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} chain_max_total_targets must be 0 for unlimited or >= 2."
            );
        if (backlashHopRangeBonus < 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} chain_backlash_hop_range_bonus must be >= 0."
            );
        if (!effectDef.PreventRepeatTarget)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} chain_damage requires prevent_repeat_target=true."
            );

        AppendUniqueStringNameArrayValidationErrors(
            errors,
            skillId,
            $"effect {contextLabel} chain_conductive_status_ids",
            conductiveStatusIds
        );
        AppendUniqueStringNameArrayValidationErrors(
            errors,
            skillId,
            $"effect {contextLabel} chain_conductive_terrain_effect_ids",
            conductiveTerrainEffectIds
        );
    }

    private static void AppendChainDamageLevelWindowValidationErrors(
        ICollection<string> errors,
        StringName skillId,
IReadOnlyList<CombatEffectDefinition> effectDefs,
        string contextLabel
    )
    {
        var chainEffects = new System.Collections.Generic.List<CombatEffectDefinition>();
        foreach (CombatEffectDefinition effectDef in effectDefs)
        {
            if (effectDef?.EffectKind == BattleEffectKind.ChainDamage)
                chainEffects.Add(effectDef);
        }
        if (chainEffects.Count == 0)
            return;

        for (int leftIndex = 0; leftIndex < chainEffects.Count; leftIndex++)
        {
            CombatEffectDefinition left = chainEffects[leftIndex];
            int leftMax = left.MaxSkillLevel < 0 ? int.MaxValue : left.MaxSkillLevel;
            for (int rightIndex = leftIndex + 1; rightIndex < chainEffects.Count; rightIndex++)
            {
                CombatEffectDefinition right = chainEffects[rightIndex];
                int rightMax = right.MaxSkillLevel < 0 ? int.MaxValue : right.MaxSkillLevel;
                if (left.MinSkillLevel <= rightMax && right.MinSkillLevel <= leftMax)
                    errors.Add(
                        $"Skill {skillId} {contextLabel} chain_damage level windows must not overlap."
                    );
            }
        }
    }

    private void AppendAttributeScaledDiceValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatEffectDefinition effectDef,
        string contextLabel
    )
    {
        if (effectDef == null || !_has_attribute_scaled_dice_fields(effectDef))
            return;
        if (effectDef.DiceCount < 1)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} attribute-scaled dice must set dice_count >= 1."
            );
        if (effectDef.DiceSidesBase < 1)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} attribute-scaled dice must set dice_sides_base >= 1."
            );
        if (effectDef.DiceSidesPerConstitutionMod < 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} dice_sides_per_constitution_mod must be >= 0."
            );
        if (effectDef.DiceSidesPerWillpowerMod < 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} dice_sides_per_willpower_mod must be >= 0."
            );
        if (effectDef.DiceSides > 0)
            errors.Add(
                $"Skill {skillId} effect {contextLabel} cannot combine dice_sides with attribute-scaled dice_sides_base."
            );
        if (
            effectDef.Power > 0
            && (
                effectDef.EffectKind == BattleEffectKind.Heal
                || effectDef.EffectKind == BattleEffectKind.Shield
                || effectDef.EffectKind == BattleEffectKind.StaminaRestore
            )
        )
            errors.Add(
                $"Skill {skillId} effect {contextLabel} uses attribute-scaled dice; put the dice count in dice_count, not power."
            );
    }

    private void AppendStringNameArrayValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        string fieldLabel,
IReadOnlyList<StringName> values
    )
    {
        for (int index = 0; index < values.Count; index++)
        {
            var value = values[index];
            if (value == "")
                errors.Add($"Skill {skillId} {fieldLabel}[{index}] must be non-empty.");
        }
    }

    private void AppendUniqueStringNameArrayValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        string fieldLabel,
IReadOnlyList<StringName> values
    )
    {
        AppendStringNameArrayValidationErrors(errors, skillId, fieldLabel, values);
        var seen = new HashSet<StringName>();
        for (int index = 0; index < values.Count; index++)
        {
            StringName value = values[index];
            if (value != "" && !seen.Add(value))
                errors.Add(
                    $"Skill {skillId} {fieldLabel}[{index}] duplicates {value}."
                );
        }
    }

    private static void AppendProjectileCategoryOwnershipErrors(
        ICollection<string> errors,
        StringName skillId,
        string fieldLabel,
IReadOnlyList<StringName> values
    )
    {
        for (int index = 0; index < values.Count; index++)
        {
            StringName value = values[index];
            if (CombatEffectCategoryContentRules.IsDerivedProjectileCategory(value))
            {
                errors.Add(
                    $"Skill {skillId} {fieldLabel}[{index}] cannot author derived projectile category {value}; use combat_profile.projectile_kind or cast_variants[].projectile_kind_override."
                );
            }
            else if (CombatEffectCategoryContentRules.IsRemovedProjectileCategory(value))
            {
                errors.Add(
                    $"Skill {skillId} {fieldLabel}[{index}] uses removed projectile category {value}; use combat_profile.projectile_kind or cast_variants[].projectile_kind_override."
                );
            }
        }
    }

    private bool IsValidPendingCastBindingMode(StringName value)
    {
        return value == BattleTypedNames.PendingCastBindingSoftAnchor
            || value == BattleTypedNames.PendingCastBindingHardAnchor
            || value == BattleTypedNames.PendingCastBindingGroundBind;
    }

    private void AppendCastingTimeCompatibilityErrors(
        ICollection<string> errors,
        StringName skillId,
        CombatSkillDefinition combatProfile,
        SkillDefinition skillDef,
        string contextLabel = "combat_profile"
    )
    {
        if (combatProfile.SpecialResolutionProfileId != "")
            errors.Add(
                $"Skill {skillId} {contextLabel} cannot combine casting_time_tu with special_resolution_profile_id."
            );
        if (combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain)
            errors.Add(
                $"Skill {skillId} {contextLabel} cannot combine casting_time_tu with random_chain target_selection_mode."
            );
        if (
            combatProfile.FumbleProtectionCurve != null
            && combatProfile.FumbleProtectionCurve.Count > 0
        )
            errors.Add(
                $"Skill {skillId} {contextLabel} cannot combine casting_time_tu with fumble_protection_curve."
            );
        if (skillDef != null)
        {
            if (IsIdentityLearnSource(skillDef.LearnSource))
                errors.Add(
                    $"Skill {skillId} {contextLabel} cannot combine casting_time_tu with identity-granted learn_source {skillDef.LearnSource}."
                );
            if (MisfortuneContentRules.IsGatedBehavior(skillDef.RuntimeBehaviorKind))
                errors.Add(
                    $"Skill {skillId} {contextLabel} cannot combine casting_time_tu with misfortune-gated skills."
                );
        }
        if (
            skillDef?.RuntimeBehaviorKind == SkillRuntimeBehaviorKind.BlackContractPush
        )
            errors.Add(
                $"Skill {skillId} {contextLabel} cannot combine casting_time_tu with black-contract-push variants."
            );
        AppendCastingTimeEffectCompatibilityErrors(
            errors,
            skillId,
            combatProfile.EffectDefinitions,
            $"{contextLabel}.effect_defs"
        );
        for (int optionIndex = 0; optionIndex < combatProfile.CastVariants.Count; optionIndex++)
        {
            CombatCastVariantDefinition castVariant = combatProfile.CastVariants[optionIndex];
            AppendCastingTimeEffectCompatibilityErrors(
                errors,
                skillId,
                castVariant?.EffectDefinitions,
                $"{contextLabel}.cast_variants[{optionIndex}].effect_defs"
            );
        }
    }

    private void AppendCastingTimeEffectCompatibilityErrors(
        ICollection<string> errors,
        StringName skillId,
IReadOnlyList<CombatEffectDefinition> effectDefs,
        string contextLabel
    )
    {
        if (effectDefs == null)
        {
            return;
        }
        for (int effectIndex = 0; effectIndex < effectDefs.Count; effectIndex++)
        {
            CombatEffectDefinition effectDef = effectDefs[effectIndex];
            if (effectDef == null)
            {
                continue;
            }
            if (
                effectDef.EffectKind == BattleEffectKind.Charge
                || effectDef.EffectKind == BattleEffectKind.PathStepAoe
            )
            {
                errors.Add(
                    $"Skill {skillId} {contextLabel}[{effectIndex}] cannot use {effectDef.EffectType} with casting_time_tu."
                );
            }
            if (
                effectDef.EffectKind == BattleEffectKind.ForcedMove
                && (
                    effectDef.ForcedMoveModeKind == BattleForcedMoveMode.Jump
                    || effectDef.ForcedMoveModeKind == BattleForcedMoveMode.Blink
                    || effectDef.ForcedMoveModeKind == BattleForcedMoveMode.GrappleAscent
                )
                && effectDef.EffectTargetTeamFilter == "self"
            )
            {
                errors.Add(
                    $"Skill {skillId} {contextLabel}[{effectIndex}] cannot use self relocation with casting_time_tu."
                );
            }
        }
    }

    private static bool IsIdentityLearnSource(StringName learnSource)
    {
        return learnSource == "race"
            || learnSource == "subrace"
            || learnSource == "ascension"
            || learnSource == "bloodline";
    }

    private bool HasValidShieldDiceConfig(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
            return false;
        return _has_valid_fixed_dice_config(effectDef)
            || _has_valid_attribute_scaled_dice_config(effectDef);
    }

    private static bool _has_fixed_dice_fields(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
            return false;
        bool hasAttributeScaledDice = _has_attribute_scaled_dice_fields(effectDef);
        return effectDef.DiceSides > 0
            || (effectDef.DiceBonus != 0 && !hasAttributeScaledDice)
            || (effectDef.DiceCount > 0 && !hasAttributeScaledDice);
    }

    private static bool _has_valid_fixed_dice_config(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
            return false;
        return effectDef.DiceCount > 0 && effectDef.DiceSides > 0;
    }

    private static bool _has_attribute_scaled_dice_fields(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
            return false;
        return effectDef.DiceSidesBase > 0
            || effectDef.DiceSidesPerConstitutionMod != 0
            || effectDef.DiceSidesPerWillpowerMod != 0;
    }

    private static bool _has_valid_attribute_scaled_dice_config(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
            return false;
        return effectDef.DiceCount > 0 && effectDef.DiceSidesBase > 0;
    }
}
