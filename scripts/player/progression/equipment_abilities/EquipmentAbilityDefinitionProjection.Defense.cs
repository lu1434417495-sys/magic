using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

internal static partial class EquipmentAbilityDefinitionProjection
{
    private static IReadOnlyList<EquipmentDefenseProfileDefinition> ProjectDefenseProfiles(
        IReadOnlyList<EquipmentDefenseProfileImportModel> values
    )
    {
        var result = new List<EquipmentDefenseProfileDefinition>();
        foreach (EquipmentDefenseProfileImportModel value in values ?? Array.Empty<EquipmentDefenseProfileImportModel>())
        {
            if (value != null)
                result.Add(ProjectDefenseProfile(value));
        }
        return new ReadOnlyCollection<EquipmentDefenseProfileDefinition>(result);
    }

    private static EquipmentDefenseProfileDefinition ProjectDefenseProfile(
        EquipmentDefenseProfileImportModel value
    )
    {
        EquipmentDefenseProfileDefinition projected = value switch
        {
            EquipmentAdjacentArmorClassDefenseImportModel v => new EquipmentAdjacentArmorClassDefenseDefinition
            {
                TeamFilter = EquipmentDefenseProfileRules.TryParseTeamFilter(v.team_filter, out var team)
                    ? team
                    : EquipmentDefenseTeamFilterKind.Ally,
                Radius = v.radius,
                MinUnitCount = v.min_unit_count,
                MaxUnitCount = v.max_unit_count,
                BonusPerUnit = v.bonus_per_unit,
                MaximumBonus = v.maximum_bonus,
            },
            EquipmentRangedWeaponArmorClassDefenseImportModel v => new EquipmentRangedWeaponArmorClassDefenseDefinition
            {
                ArmorClassBonus = v.armor_class_bonus,
            },
            EquipmentStationaryDefenseImportModel v => new EquipmentStationaryDefenseDefinition
            {
                ArmorClassBonus = v.armor_class_bonus,
                ForcedMoveImmune = v.forced_move_immune,
                ProneImmune = v.prone_immune,
            },
            EquipmentControlImmunityDefenseImportModel v => new EquipmentControlImmunityDefenseDefinition
            {
                ForcedMoveImmune = v.forced_move_immune,
                ProneImmune = v.prone_immune,
                ShoveOnly = v.shove_only,
            },
            EquipmentControlSaveBonusDefenseImportModel v => new EquipmentControlSaveBonusDefenseDefinition
            {
                Bonus = v.bonus,
                ForcedMove = v.forced_move,
                Prone = v.prone,
            },
            EquipmentCriticalDowngradeDefenseImportModel v => new EquipmentCriticalDowngradeDefenseDefinition
            {
                ChanceBasisPoints = v.chance_basis_points,
            },
            EquipmentPreparedGuardDefenseImportModel v => new EquipmentPreparedGuardDefenseDefinition
            {
                ActivationSkillId = v.activation_skill_id,
                SelfReductionBasisPoints = v.self_reduction_basis_points,
                AllyReductionBasisPoints = v.ally_reduction_basis_points,
                AllyRadius = v.ally_radius,
                MaxAllies = v.max_allies,
                FrontOnly = v.front_only,
                MeleeOnly = v.melee_only,
                OpportunityGroupId = v.opportunity_group_id,
                CooldownTu = v.cooldown_tu,
            },
            EquipmentFortressFormDefenseImportModel v => new EquipmentFortressFormDefenseDefinition
            {
                ActivationSkillId = v.activation_skill_id,
                AuraReplacementGroupId = v.aura_replacement_group_id,
                DurationTu = v.duration_tu,
                AuraRadius = v.aura_radius,
                AllyArmorClassBonus = v.ally_armor_class_bonus,
                ForcedMoveImmune = v.forced_move_immune,
                ProneImmune = v.prone_immune,
                AutoGuardIntervalTu = v.auto_guard_interval_tu,
                SelfReductionBasisPoints = v.self_reduction_basis_points,
                AllyReductionBasisPoints = v.ally_reduction_basis_points,
                MaxAllies = v.max_allies,
                FrontOnly = v.front_only,
                CriticalDowngradeChanceBasisPoints = v.critical_downgrade_chance_basis_points,
            },
            EquipmentCoverInterceptionDefenseImportModel v => new EquipmentCoverInterceptionDefenseDefinition
            {
                ActivationSkillId = v.activation_skill_id,
                TargetRadius = v.target_radius,
                CancelDirectHit = v.cancel_direct_hit,
            },
            EquipmentDamageRedirectDefenseImportModel v => new EquipmentDamageRedirectDefenseDefinition
            {
                ActivationSkillId = v.activation_skill_id,
                TargetRadius = v.target_radius,
                AttackBonusOnHpLoss = v.attack_bonus_on_hp_loss,
            },
            EquipmentTemporaryAllyDefenseImportModel v => new EquipmentTemporaryAllyDefenseDefinition
            {
                ActivationSkillId = v.activation_skill_id,
                StatusId = v.status_id,
                Radius = v.radius,
                DurationTu = v.duration_tu,
                ArmorClassBonus = v.armor_class_bonus,
                ForcedMoveImmune = v.forced_move_immune,
                ProneImmune = v.prone_immune,
                ShoveOnly = v.shove_only,
                IncludeSource = v.include_source,
                SingleTarget = v.single_target,
                SourceBound = v.source_bound,
                ClearStatusIds = CopyStringNames(v.clear_status_ids),
                StatusImmunityIds = CopyStringNames(v.status_immunity_ids),
                MovementCapacityBonus = v.movement_capacity_bonus,
                OpportunityAttackImmunity = v.opportunity_attack_immunity,
            },
            EquipmentTemporaryAllyRallyImportModel v => new EquipmentTemporaryAllyRallyDefinition
            {
                ActivationSkillId = v.activation_skill_id,
                StatusId = v.status_id,
                Radius = v.radius,
                DurationTu = v.duration_tu,
                AttackBonus = v.attack_bonus,
                SaveBonus = v.save_bonus,
            },
            EquipmentLowHpRecoveryDefenseImportModel v => new EquipmentLowHpRecoveryDefenseDefinition
            {
                ThresholdPercent = v.threshold_percent,
                RecoveryDice = ProjectDice(v.recovery_dice),
                UsagePeriodKind = v.usage_period_kind,
                MaxUsesPerPeriod = v.max_uses_per_period,
                UsageKey = v.usage_key,
                ExternalPositiveDamageOnly = v.external_positive_damage_only,
                RequireSurviving = v.require_surviving,
            },
            _ => throw new InvalidOperationException(
                $"Unsupported equipment defense profile import type {value.GetType().Name}."
            ),
        };

        return projected with
        {
            ProfileId = value.profile_id,
            ReplacementGroupId = value.replacement_group_id,
            ReplacementPriority = value.replacement_priority,
        };
    }
}
