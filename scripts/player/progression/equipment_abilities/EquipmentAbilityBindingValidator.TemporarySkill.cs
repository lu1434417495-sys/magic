using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class EquipmentAbilityBindingValidator
{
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
