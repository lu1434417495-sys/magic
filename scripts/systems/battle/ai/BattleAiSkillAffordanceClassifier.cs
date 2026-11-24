using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleAiSkillAffordanceClassifier
{
    private static readonly StringName MeteorSwarmProfileId = "meteor_swarm";

    internal BattleAiSkillAffordanceRecord ClassifySkill(
        SkillDefinition skillDefinition,
        int skill_level = 1,
        ISkillCatalog skillCatalog = null,
        BattleUnitState unitState = null,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            equipmentAbilityBindings = null
    )
    {
        BattleAiSkillAffordanceRecord record =
            BattleAiSkillAffordanceRecord.Empty(
                skillDefinition != null ? skillDefinition.SkillId : ""
            );
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            skillDefinition == null
            || combatProfile == null
            || skillDefinition.SkillTypeKind != SkillTypeKind.Active
        )
        {
            record.skip_reason = "passive_or_no_combat";
            return record;
        }

        record.target_mode = combatProfile.TargetModeKind;
        record.target_filter = combatProfile.TargetFilterKind;
        record.selection_mode = combatProfile.TargetSelectionModeKind;
        record.team_intent = ResolveTeamIntent(skillDefinition, combatProfile, skill_level);

        ClassifyOptions(record, combatProfile, combatProfile.GetUnlockedCastVariants(skill_level));
        ClassifySelectionMode(record, combatProfile);
        ClassifyEffectsAndTargetMode(record, skillDefinition, combatProfile, skill_level);
        ClassifyEquipmentDefenseActivation(record, unitState, skillDefinition.SkillId);
        ClassifyEquipmentGrantedSkillActivation(
            record,
            unitState,
            skillDefinition.SkillId,
            equipmentAbilityBindings
        );
        foreach (var source in BattleEquipmentStealthRules.ForSkill(unitState, skillDefinition.SkillId))
            if (source.Profile.Operation is EquipmentStealthOperationKind.Hide or EquipmentStealthOperationKind.SmokeHide
                or EquipmentStealthOperationKind.Invisibility)
            {
                record.AddEffectRole("equipment_stealth_activation");
                record.AddAffordance("self_or_ally_buff");
                record.AddActionFamily("use_unit_skill");
            }

        if (record.affordances.Count > 0 && record.action_families.Count > 0)
        {
            record.is_generatable = true;
            record.skip_reason = "";
        }
        else
        {
            record.is_generatable = false;
            record.skip_reason = "unsupported_or_special";
        }
        record.requires_positioning_action = RequiresPositioningAction(record);
        return record;
    }

    private static void ClassifyEquipmentGrantedSkillActivation(
        BattleAiSkillAffordanceRecord record,
        BattleUnitState unitState,
        StringName skillId,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            equipmentAbilityBindings
    )
    {
        if (
            record == null
            || unitState == null
            || skillId == ""
            || equipmentAbilityBindings == null
        )
        {
            return;
        }

        foreach (
            BattleEquipmentAbilitySourceReadView source
            in unitState.GetEquipmentAbilitySourcesReadViewTyped()
        )
        {
            if (source?.AbilityIds == null)
            {
                continue;
            }
            foreach (StringName bindingId in source.AbilityIds)
            {
                if (
                    !equipmentAbilityBindings.TryGetValue(
                        bindingId,
                        out EquipmentAbilityBindingDefinition binding
                    )
                    || binding == null
                )
                {
                    continue;
                }
                foreach (
                    EquipmentGrantedActionDefinition grant
                    in binding.GrantedActions
                        ?? System.Array.Empty<EquipmentGrantedActionDefinition>()
                )
                {
                    if (
                        grant?.GrantedKind != EquipmentGrantedActionKind.Skill
                        || grant.SkillId != skillId
                    )
                    {
                        continue;
                    }

                    if (BattleEquipmentSummonAvailabilityRules.FindSummonPayload(binding, skillId) != null)
                    {
                        record.AddEffectRole("equipment_summon");
                        record.AddAffordance("self_or_ally_buff");
                        record.AddActionFamily("use_unit_skill");
                        return;
                    }

                    if (binding.GetProfiles<EquipmentHealingAreaDefinition>().Any(area => area.ActivationSkillId == skillId))
                    {
                        record.AddEffectRole("equipment_healing_area");
                        record.AddAffordance("self_or_ally_buff");
                        record.AddActionFamily("use_unit_skill");
                        return;
                    }

                    if (BattleAmbushPreparationRules.FindPreparation(binding, skillId) != null
                        || BattleTemporarySkillRules.TryGetPreparation(binding, grant.GrantedActionId, out _, out _)
                        || HasGrantedResourceRecovery(binding, grant.GrantedActionId))
                    {
                        record.AddEffectRole("equipment_skill_preparation");
                        record.AddAffordance("self_or_ally_buff");
                        record.AddActionFamily("use_unit_skill");
                        return;
                    }

                    if (HasGrantedTargetedMovementPreparation(binding, skillId))
                    {
                        record.AddEffectRole("equipment_movement_preparation");
                        record.AddAffordance("self_or_ally_buff");
                        record.AddActionFamily("use_unit_skill");
                        // The chosen enemy is an approach anchor. The granted opportunity benefits allies.
                        if (record.affordances.Count == 1)
                            record.team_intent = "support";
                        return;
                    }

                    foreach (EquipmentBattleResourceProfileDefinition resource in binding.GetProfiles<EquipmentBattleResourceProfileDefinition>())
                        foreach (EquipmentBattleResourceActionDefinition resourceAction in resource.Actions)
                            if (resourceAction.GrantedActionId == grant.GrantedActionId
                                && resourceAction.Kind != EquipmentBattleResourceActionKind.Damage)
                            {
                                record.AddEffectRole("equipment_battle_resource");
                                record.AddAffordance("self_or_ally_buff");
                                record.AddActionFamily("use_unit_skill");
                                return;
                            }

                    foreach (var hunt in binding.GetProfiles<EquipmentHuntProfileDefinition>())
                        if (hunt.DesignateSkillId == skillId.ToString())
                        {
                            record.AddEffectRole("equipment_hunt_designation");
                            record.AddAffordance("unit_hostile.control");
                            record.AddActionFamily("use_unit_skill");
                            return;
                        }

                    bool grantsTemporaryHitPoints = false;
                    foreach (
                        EquipmentTemporaryHitPointDefinition profile
                        in binding.GetProfiles<EquipmentTemporaryHitPointDefinition>()
                            ?? System.Array.Empty<EquipmentTemporaryHitPointDefinition>()
                    )
                    {
                        if (
                            profile?.Trigger
                                == EquipmentTemporaryHitPointTriggerKind.GrantedAction
                            && profile.GrantedActionId == grant.GrantedActionId
                        )
                        {
                            grantsTemporaryHitPoints = true;
                            break;
                        }
                    }

                    bool appliesBeneficialSourceStatus = false;
                    foreach (
                        EquipmentAbilityReactionDefinition reaction
                        in binding.Reactions
                            ?? System.Array.Empty<EquipmentAbilityReactionDefinition>()
                    )
                    {
                        if (
                            reaction?.Trigger
                                != EquipmentAbilityTriggerKind.OnGrantedSkillUsed
                            || reaction.ConditionGroup != null
                            || reaction.RollGate != null
                            || reaction.OutcomeTable != null
                        )
                        {
                            continue;
                        }
                        foreach (
                            EquipmentAbilityActionDefinition action
                            in reaction.Actions
                                ?? System.Array.Empty<EquipmentAbilityActionDefinition>()
                        )
                        {
                            if (
                                action?.Kind == EquipmentAbilityActionKind.ApplyStatus
                                && action.ConditionGroup == null
                                && action.RollGate == null
                                && action.PayloadDefinition
                                    is ApplyStatusActionPayloadDefinition payload
                                && payload.TargetSelector == "source"
                                && payload.CountsAsDebuffOverride
                                && !payload.CountsAsDebuff
                            )
                            {
                                appliesBeneficialSourceStatus = true;
                                break;
                            }
                        }
                        if (appliesBeneficialSourceStatus)
                        {
                            break;
                        }
                    }

                    if (!grantsTemporaryHitPoints && !appliesBeneficialSourceStatus)
                    {
                        continue;
                    }
                    if (grantsTemporaryHitPoints)
                    {
                        record.AddEffectRole(
                            new StringName("equipment_temporary_hit_points")
                        );
                    }
                    if (appliesBeneficialSourceStatus)
                    {
                        record.AddEffectRole(
                            new StringName("equipment_beneficial_status_activation")
                        );
                    }
                    record.AddAffordance(new StringName("self_or_ally_buff"));
                    record.AddActionFamily(record.target_mode == BattleTargetMode.Ground
                        ? new StringName("use_ground_skill") : new StringName("use_unit_skill"));
                    return;
                }
            }
        }
    }

    private static bool HasGrantedResourceRecovery(EquipmentAbilityBindingDefinition binding, StringName grantedActionId)
    {
        foreach (EquipmentGrantedResourceRecoveryDefinition recovery in binding.GetProfiles<EquipmentGrantedResourceRecoveryDefinition>())
            if (recovery.GrantedActionId == grantedActionId)
                return true;
        return false;
    }

    internal static bool HasGrantedTargetedMovementPreparation(
        EquipmentAbilityBindingDefinition binding, StringName skillId)
    {
        // An unqualified granted-skill reaction can only identify its skill unambiguously
        // when the binding owns one grant. Multi-grant bindings require an explicit future contract.
        if (binding == null
            || binding.GrantedActions.Count(grant => grant.GrantedKind == EquipmentGrantedActionKind.Skill) != 1
            || !binding.GrantedActions.Any(grant => grant.GrantedKind == EquipmentGrantedActionKind.Skill
                && grant.SkillId == skillId)) return false;
        return binding.Reactions.Any(reaction => reaction.Trigger == EquipmentAbilityTriggerKind.OnGrantedSkillUsed
            && reaction.Timing == EquipmentAbilityTimingKind.AfterSkill
            && reaction.ConditionGroup == null && reaction.RollGate == null && reaction.OutcomeTable == null
            && reaction.Actions.Any(action => action.Kind == EquipmentAbilityActionKind.PrepareTargetedMovement
                && action.ConditionGroup == null && action.RollGate == null
                && action.PayloadDefinition is PrepareTargetedMovementActionPayloadDefinition));
    }

    private static void ClassifyEquipmentDefenseActivation(
        BattleAiSkillAffordanceRecord record,
        BattleUnitState unitState,
        StringName skillId
    )
    {
        if (record == null || unitState == null || skillId == "")
        {
            return;
        }
        foreach (BattleEquipmentDefenseSource source in BattleEquipmentDefenseRules.ActiveSources(unitState))
        {
            if (
                source?.Profile == null
                || BattleEquipmentDefenseActivationRules.ActivationSkill(source.Profile) != skillId
            )
            {
                continue;
            }
            record.AddEffectRole(new StringName("equipment_defense_activation"));
            record.AddAffordance(new StringName("self_or_ally_buff"));
            record.AddActionFamily(new StringName("use_unit_skill"));
            return;
        }
    }

    private static void ClassifyOptions(
        BattleAiSkillAffordanceRecord record,
        CombatSkillDefinition combatProfile,
        IReadOnlyList<CombatCastVariantDefinition> unlockedCastVariants
    )
    {
        if (Normalize(combatProfile.SpecialResolutionProfileId) == MeteorSwarmProfileId)
        {
            record.AddAffordance(new StringName("special_ground"));
            record.AddAffordance(new StringName("ground_hostile.aoe"));
            record.AddActionFamily(new StringName("use_ground_skill"));
        }

        foreach (CombatCastVariantDefinition option in unlockedCastVariants)
        {
            if (option == null)
            {
                continue;
            }
            if (option.VariantId != "")
            {
                record.AddVariantId(option.VariantId);
            }
            bool hasCharge = OptionHasEffect(option, BattleEffectKind.Charge);
            bool hasPathAoe = OptionHasEffect(option, BattleEffectKind.PathStepAoe);
            if (hasCharge && hasPathAoe)
            {
                record.AddEffectRole(new StringName("charge"));
                record.AddEffectRole(BattleTypedNames.EffectPathStepAoe);
                record.AddAffordance(new StringName("charge_path_aoe"));
                record.AddActionFamily(new StringName("use_charge_path_aoe"));
            }
            else if (hasCharge)
            {
                record.AddEffectRole(new StringName("charge"));
                record.AddAffordance(new StringName("charge_engage"));
                record.AddActionFamily(new StringName("use_charge"));
            }
        }
    }

    private static void ClassifySelectionMode(
        BattleAiSkillAffordanceRecord record,
        CombatSkillDefinition combatProfile
    )
    {
        BattleTargetSelectionMode selectionMode = combatProfile.TargetSelectionModeKind;
        if (selectionMode == BattleTargetSelectionMode.RandomChain)
        {
            record.AddAffordance(new StringName("random_chain"));
            record.AddActionFamily(new StringName("use_random_chain_skill"));
            record.AddActionFamily(new StringName("move_to_range"));
        }
        else if (selectionMode == BattleTargetSelectionMode.MultiUnit)
        {
            record.AddAffordance(new StringName("multi_unit"));
            record.AddActionFamily(new StringName("use_multi_unit_skill"));
            record.AddActionFamily(new StringName("move_to_multi_unit_skill_position"));
        }
        else if (selectionMode == BattleTargetSelectionMode.NearbyUnits)
        {
            // Nearby-unit commands still use the ordinary unit-skill evaluator for
            // positioning. Canonical preview/execution replaces its seed target with
            // the complete deterministic nearby target set.
            record.AddAffordance(new StringName("nearby_units"));
        }
    }

    private static void ClassifyEffectsAndTargetMode(
        BattleAiSkillAffordanceRecord record,
        SkillDefinition skillDef,
        CombatSkillDefinition combatProfile,
        int skillLevel
    )
    {
        BattleTargetMode targetMode = combatProfile.TargetModeKind;
        bool hasHostileDamage = false;
        bool hasSupportHeal = false;
        bool hasSupportShield = false;
        bool hasHostileControl = false;
        bool hasSupportControl = false;
        bool hasGroundControl = false;
        bool hasHostileReposition = false;
        bool hasSupportReposition = false;

        foreach (CombatEffectDefinition effectDef in CollectEffectDefs(combatProfile, skillLevel))
        {
            if (effectDef == null)
            {
                continue;
            }
            BattleEffectKind effectKind = effectDef.EffectKind;
            StringName effectTargetFilter = BattleTargetTeamRules.ResolveEffectTargetFilter(
                skillDef,
                effectDef
            );
            bool canTargetHostile = CanTargetHostile(effectTargetFilter);
            bool canTargetSupport = CanTargetSupport(effectTargetFilter);
            if (IsDamageEffect(effectDef))
            {
                hasHostileDamage |= canTargetHostile;
                record.AddEffectRole(new StringName("damage"));
            }
            if (IsHealEffect(effectDef))
            {
                hasSupportHeal |= canTargetSupport;
                record.AddEffectRole(new StringName("heal"));
            }
            if (effectKind == BattleEffectKind.Shield)
            {
                hasSupportShield |= canTargetSupport;
                record.AddEffectRole(new StringName("shield"));
            }
            if (IsControlEffect(effectDef))
            {
                hasHostileControl |= canTargetHostile;
                hasSupportControl |= canTargetSupport;
                record.AddEffectRole(new StringName("control"));
            }
            if (IsExecuteEffect(effectDef))
            {
                record.AddEffectRole(new StringName("execute"));
            }
            if (IsGroundControlEffect(effectDef))
            {
                hasGroundControl = true;
                record.AddEffectRole(new StringName("ground_control"));
            }
            if (
                effectKind == BattleEffectKind.ForcedMove
                || effectKind == BattleEffectKind.PositionSwap
            )
            {
                hasHostileReposition |= canTargetHostile;
                hasSupportReposition |= canTargetSupport;
                record.AddEffectRole(
                    effectKind == BattleEffectKind.PositionSwap
                        ? new StringName("position_swap")
                        : new StringName("forced_move")
                );
            }
        }

        if (targetMode == BattleTargetMode.Ground)
        {
            if (hasHostileDamage)
            {
                record.AddAffordance(new StringName("ground_hostile.aoe"));
            }
            if (hasSupportHeal)
            {
                record.AddAffordance(new StringName("ally_heal"));
            }
            if (hasSupportShield || hasSupportControl || hasSupportReposition)
            {
                record.AddAffordance(new StringName("self_or_ally_buff"));
            }
            if (hasGroundControl || hasHostileControl || hasSupportControl)
            {
                record.AddAffordance(new StringName("ground_control"));
                record.AddAffordance(new StringName("terrain_control"));
            }
            if (!record.HasActionFamily("use_charge_path_aoe"))
            {
                record.AddActionFamily(new StringName("use_ground_skill"));
            }
            return;
        }

        if (targetMode == BattleTargetMode.Unit)
        {
            if (hasSupportHeal)
            {
                record.AddAffordance(new StringName("ally_heal"));
            }
            if (hasSupportShield || hasSupportControl || hasSupportReposition)
            {
                record.AddAffordance(new StringName("self_or_ally_buff"));
            }
            if (hasHostileDamage)
            {
                record.AddAffordance(new StringName("unit_hostile.damage"));
            }
            if (hasHostileControl || hasHostileReposition)
            {
                record.AddAffordance(new StringName("unit_hostile.control"));
                if (hasHostileReposition)
                {
                    record.AddAffordance(new StringName("displacement_control"));
                }
            }
            if (
                !record.HasAnyActionFamily(
                    new[]
                    {
                        new StringName("use_charge"),
                        new StringName("use_charge_path_aoe"),
                        new StringName("use_random_chain_skill"),
                        new StringName("use_multi_unit_skill"),
                    }
                )
            )
            {
                record.AddActionFamily(new StringName("use_unit_skill"));
            }
        }
    }

    private static StringName ResolveTeamIntent(
        SkillDefinition skillDef,
        CombatSkillDefinition combatProfile,
        int skillLevel = -1
    )
    {
        if (skillDef == null || combatProfile == null)
        {
            return "";
        }
        bool hasHostileTarget = false;
        bool hasSupportTarget = false;
        bool sawEffect = false;
        foreach (CombatEffectDefinition effectDef in CollectEffectDefs(combatProfile, skillLevel))
        {
            if (effectDef == null)
            {
                continue;
            }
            sawEffect = true;
            StringName effectFilter = BattleTargetTeamRules.ResolveEffectTargetFilter(
                skillDef,
                effectDef
            );
            hasHostileTarget |= CanTargetHostile(effectFilter);
            hasSupportTarget |= CanTargetSupport(effectFilter);
        }
        if (!sawEffect)
        {
            hasHostileTarget = CanTargetHostile(combatProfile.TargetTeamFilter);
            hasSupportTarget = CanTargetSupport(combatProfile.TargetTeamFilter);
        }
        if (hasHostileTarget && hasSupportTarget)
        {
            return "mixed";
        }
        if (hasHostileTarget)
        {
            return "hostile";
        }
        if (hasSupportTarget)
        {
            return "support";
        }
        return "neutral";
    }

    private static bool CanTargetHostile(StringName targetFilter)
    {
        BattleTargetFilter filter = BattleTypedNames.ToTargetFilter(Normalize(targetFilter));
        return filter is BattleTargetFilter.Enemy or BattleTargetFilter.Any;
    }

    private static bool CanTargetSupport(StringName targetFilter)
    {
        BattleTargetFilter filter = BattleTypedNames.ToTargetFilter(Normalize(targetFilter));
        return filter is BattleTargetFilter.Self
            or BattleTargetFilter.Ally
            or BattleTargetFilter.Any;
    }

    private static List<CombatEffectDefinition> CollectEffectDefs(
        CombatSkillDefinition combatProfile,
        int skillLevel = -1
    )
    {
        var results = new List<CombatEffectDefinition>();
        if (combatProfile == null)
        {
            return results;
        }
        foreach (CombatEffectDefinition effectDef in combatProfile.EffectDefinitions)
        {
            if (effectDef != null && IsEffectUnlockedForLevel(effectDef, skillLevel))
            {
                results.Add(effectDef);
            }
        }
        foreach (CombatCastVariantDefinition option in combatProfile.CastVariants)
        {
            if (option == null)
            {
                continue;
            }
            if (skillLevel >= 0 && option.MinSkillLevel > skillLevel)
            {
                continue;
            }
            foreach (CombatEffectDefinition effectDef in option.EffectDefinitions)
            {
                if (effectDef != null && IsEffectUnlockedForLevel(effectDef, skillLevel))
                {
                    results.Add(effectDef);
                }
            }
        }
        return results;
    }

    private static bool IsEffectUnlockedForLevel(
        CombatEffectDefinition effectDef,
        int skillLevel
    )
    {
        if (effectDef == null)
        {
            return false;
        }
        if (skillLevel < 0)
        {
            return true;
        }
        int minLevel = Mathf.Max(effectDef.MinSkillLevel, 0);
        int maxLevel = effectDef.MaxSkillLevel;
        if (skillLevel < minLevel)
        {
            return false;
        }
        return maxLevel < 0 || skillLevel <= maxLevel;
    }

    private static bool IsDamageEffect(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
        {
            return false;
        }
        BattleEffectKind effectKind = effectDef.EffectKind;
        return effectKind == BattleEffectKind.Damage
            || effectKind == BattleEffectKind.AdvanceStatusTicks
            || effectKind == BattleEffectKind.ChainDamage
            || effectKind == BattleEffectKind.PathStepAoe
            || effectKind == BattleEffectKind.Execute
            || effectKind == BattleEffectKind.GradedSaveExecute;
    }

    private static bool IsHealEffect(CombatEffectDefinition effectDef)
    {
        return effectDef != null && effectDef.EffectKind == BattleEffectKind.Heal;
    }

    private static bool IsControlEffect(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
        {
            return false;
        }
        BattleEffectKind effectKind = effectDef.EffectKind;
        if (
            effectKind == BattleEffectKind.Status
            || effectKind == BattleEffectKind.ApplyStatus
            || effectKind == BattleEffectKind.GradedSaveExecute
            || effectKind == BattleEffectKind.ForcedMove
            || effectKind == BattleEffectKind.PositionSwap
            || effectKind == BattleEffectKind.Terrain
            || effectKind == BattleEffectKind.HeightDelta
        )
        {
            return true;
        }
        return effectDef.StatusId != ""
            || effectDef.SaveFailureStatusId != ""
            || (effectDef.SaveFailureStatusOutcomes?.Count ?? 0) > 0;
    }

    private static bool IsExecuteEffect(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
        {
            return false;
        }
        BattleEffectKind effectKind = effectDef.EffectKind;
        return effectKind == BattleEffectKind.Execute
            || effectKind == BattleEffectKind.GradedSaveExecute;
    }

    private static bool IsGroundControlEffect(CombatEffectDefinition effectDef)
    {
        if (effectDef == null)
        {
            return false;
        }
        BattleEffectKind effectKind = effectDef.EffectKind;
        return effectKind == BattleEffectKind.Terrain
            || effectKind == BattleEffectKind.HeightDelta
            || effectKind == BattleEffectKind.PathStepAoe
            || effectDef.TerrainEffectId != ""
            || effectDef.HeightDelta != 0;
    }

    private static bool OptionHasEffect(
        CombatCastVariantDefinition castVariant,
        BattleEffectKind effectKind
    )
    {
        if (castVariant == null)
        {
            return false;
        }
        foreach (CombatEffectDefinition effectDef in castVariant.EffectDefinitions)
        {
            if (effectDef != null && effectDef.EffectKind == effectKind)
            {
                return true;
            }
        }
        return false;
    }

    private static bool RequiresPositioningAction(BattleAiSkillAffordanceRecord record)
    {
        return record.HasActionFamily("move_to_range")
            || record.HasActionFamily("move_to_multi_unit_skill_position");
    }

    private static StringName Normalize(StringName value)
    {
        return ProgressionDataUtils.to_string_name(value);
    }
}
