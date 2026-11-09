using System;
using System.Collections.Generic;
internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentStealthProfileDefinition> ProjectStealthProfiles(IReadOnlyList<EquipmentStealthProfileImportModel> values)
    {
        var result = new List<EquipmentStealthProfileDefinition>();
        foreach (var value in values ?? Array.Empty<EquipmentStealthProfileImportModel>())
        {
            EquipmentStealthOperationKinds.TryParse(value.operation, out var operation);
            result.Add(new EquipmentStealthProfileDefinition
            {
                SmokeDurationTu = value.smoke_duration_tu,
                SmokeGroupId = value.smoke_group_id,
                SmokeSubgroupId = value.smoke_subgroup_id,
                IgnoreOwnSmokeGroupId = value.ignore_own_smoke_group_id,
                BonusStep = value.bonus_step == null ? null : new()
                {
                    MaxDistance = value.bonus_step.max_distance,
                    CooldownTu = value.bonus_step.cooldown_tu,
                    SmokeRadius = value.bonus_step.smoke_radius,
                    SmokeDurationTu = value.bonus_step.smoke_duration_tu,
                    SmokeGroupId = value.bonus_step.smoke_group_id,
                    SmokeSubgroupId = value.bonus_step.smoke_subgroup_id,
                },
                ProfileId = value.profile_id,
                SkillId = value.skill_id,
                RequiredStatusId = value.required_status_id,
                Operation = operation,
                DurationTu = value.duration_tu,
                Radius = value.radius,
                EffectGroupId = value.effect_group_id,
                PerceptionPenalty = value.perception_penalty,
                EndsAfterNextAction = value.ends_after_next_action,
                PreserveConcealment = value.preserve_concealment,
                OncePerAcceptedAction = value.once_per_accepted_action,
                UsageGroupId = value.usage_group_id,
                BlockWhileEffectActive = value.block_while_effect_active,
                ApCostOverride = value.ap_cost_override,
                IgnoreUnitObstacles = value.ignore_unit_obstacles,
                OpportunityAttackImmunity = value.opportunity_attack_immunity,
                RearAttackBonus = value.rear_attack_bonus,
                RequireUnawareTarget = value.require_unaware_target,
                TargetHpPercentExclusive = value.target_hp_percent_exclusive,
                OrdinaryExecution = value.ordinary_execution,
                RequireObservedLanding = value.require_observed_landing,
            });
        }
        return result.AsReadOnly();
    }
}
