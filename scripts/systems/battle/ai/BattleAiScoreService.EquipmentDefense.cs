using System;
using System.Collections.Generic;
using Godot;

public partial class BattleAiScoreService
{
    private void PopulateEquipmentDefenseActivationMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        BattleCommand command
    )
    {
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        BattleGridService grid = ContextGridService(context);
        if (
            scoreInput == null
            || scoreInput.preview?.allowed != true
            || state == null
            || actor?.IsAlive() != true
            || grid == null
            || skillDefinition == null
            || command == null
        )
        {
            return;
        }

        BattleAvailableSkillEntry skillEntry = ResolveEquipmentDefenseSkillEntry(
            context,
            actor,
            command.skill_entry_id,
            skillDefinition.SkillId
        );
        if (skillEntry == null)
        {
            return;
        }

        var beneficiaryIds = new HashSet<StringName>();
        int statusCount = 0;
        int incomingRelief = 0;
        foreach (BattleEquipmentDefenseSource source in BattleEquipmentDefenseRules.ActiveSources(actor))
        {
            if (!MatchesEquipmentDefenseSource(source, skillEntry, skillDefinition.SkillId))
            {
                continue;
            }

            switch (source.Profile)
            {
                case EquipmentPreparedGuardDefenseDefinition guard:
                    AddBeneficiary(beneficiaryIds, actor);
                    statusCount++;
                    incomingRelief += ScaleBasisPoints(
                        EstimateQualifyingDefenseThreat(
                            context,
                            actor,
                            actor,
                            guard.FrontOnly,
                            guard.MeleeOnly
                        ),
                        guard.SelfReductionBasisPoints
                    );
                    break;
                case EquipmentFortressFormDefenseDefinition fortress:
                    AddBeneficiary(beneficiaryIds, actor);
                    statusCount++;
                    incomingRelief += ScaleBasisPoints(
                        EstimateQualifyingDefenseThreat(
                            context,
                            actor,
                            actor,
                            fortress.FrontOnly,
                            false
                        ),
                        fortress.SelfReductionBasisPoints
                    );
                    foreach (BattleUnitState ally in EnumerateReachableAllies(
                        state,
                        grid,
                        actor,
                        fortress.AuraRadius
                    ))
                    {
                        if (AddBeneficiary(beneficiaryIds, ally))
                        {
                            statusCount++;
                        }
                    }
                    break;
                case EquipmentCoverInterceptionDefenseDefinition cover:
                {
                    BattleUnitState target = ResolveCommandTarget(state, command);
                    if (target != null && AddBeneficiary(beneficiaryIds, target))
                    {
                        statusCount++;
                        if (cover.CancelDirectHit)
                        {
                            incomingRelief += EstimateQualifyingDefenseThreat(
                                context,
                                target,
                                actor,
                                false,
                                false
                            );
                        }
                    }
                    break;
                }
                case EquipmentDamageRedirectDefenseDefinition:
                {
                    BattleUnitState target = ResolveCommandTarget(state, command);
                    if (target != null && AddBeneficiary(beneficiaryIds, target))
                    {
                        statusCount++;
                    }
                    break;
                }
                case EquipmentTemporaryAllyDefenseDefinition defense:
                    foreach (BattleUnitState ally in BattleEquipmentDefenseRules.TemporaryDefenseTargets(
                        state, grid, actor, ResolveCommandTarget(state, command), defense))
                    {
                        if (defense.DurationTu == 0 && (defense.ClearStatusIds.Count == 0
                            || BattleHealingRules.SelectCleanseStatuses(ally, defense.ClearStatusIds).Count == 0)) continue;
                        if (AddBeneficiary(beneficiaryIds, ally))
                        {
                            statusCount++;
                        }
                    }
                    break;
                case EquipmentTemporaryAllyRallyDefinition rally:
                    foreach (BattleUnitState ally in EnumerateReachableAllies(
                        state,
                        grid,
                        actor,
                        rally.Radius
                    ))
                    {
                        if (AddBeneficiary(beneficiaryIds, ally))
                        {
                            statusCount++;
                        }
                    }
                    break;
            }
        }

        if (beneficiaryIds.Count == 0)
        {
            return;
        }
        scoreInput.effective_target_count = Math.Max(
            scoreInput.effective_target_count,
            beneficiaryIds.Count
        );
        scoreInput.ally_target_count = Math.Max(
            scoreInput.ally_target_count,
            beneficiaryIds.Count
        );
        scoreInput.estimated_status_count += statusCount;
        scoreInput.estimated_incoming_attack_damage_relief += incomingRelief;
        scoreInput.hit_payoff_score +=
            statusCount * Math.Max(_scoreProfile?.StatusWeight ?? 0, 0)
            + incomingRelief * Math.Max(_scoreProfile?.DamageWeight ?? 0, 0);
    }

    private static BattleAvailableSkillEntry ResolveEquipmentDefenseSkillEntry(
        IBattleAiScoreContext context,
        BattleUnitState actor,
        StringName skillEntryId,
        StringName skillId
    )
    {
        foreach (BattleAvailableSkillEntry entry in BuildActorAvailabilityEntries(context, actor))
        {
            if (
                entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill
                && entry.EntryRef.SkillEntryId == skillEntryId
                && entry.EntryRef.SkillId == skillId
            )
            {
                return entry;
            }
        }
        return null;
    }

    private static bool MatchesEquipmentDefenseSource(
        BattleEquipmentDefenseSource source,
        BattleAvailableSkillEntry skillEntry,
        StringName skillId
    )
    {
        if (
            source?.Profile == null
            || source.BindingId != skillEntry.EquipmentBindingId
            || source.SourceEquipmentInstanceId != skillEntry.EntryRef.SourceEquipmentInstanceId
        )
        {
            return false;
        }
        return BattleEquipmentDefenseActivationRules.ActivationSkill(source.Profile) == skillId;
    }

    private int EstimateQualifyingDefenseThreat(
        IBattleAiScoreContext context,
        BattleUnitState target,
        BattleUnitState protector,
        bool frontOnly,
        bool meleeOnly
    )
    {
        BattleGridService grid = ContextGridService(context);
        if (target == null || protector == null || grid == null)
        {
            return 0;
        }
        int bestThreat = 0;
        foreach (BattleUnitState threat in GetHostileThreatUnitsForActor(context))
        {
            if (
                threat?.IsAlive() != true
                || (frontOnly && !BattleEquipmentDefenseRules.InFront(threat, protector))
            )
            {
                continue;
            }
            ThreatProfile profile = GetUnitThreatProfile(context, threat);
            int distance = BattleGridDistanceService.GetDistanceBetweenUnits(threat, target);
            if (distance < 0 || distance > profile.Range)
            {
                continue;
            }
            BattleWeaponProjectionValues weapon =
                threat.GetWeaponProjectionReadViewTyped().Values;
            if (
                meleeOnly
                && (
                    BattleWeaponRangeTypeNames.Parse(weapon.RangeType)
                        != BattleWeaponRangeTypeKind.Melee
                    || profile.WeaponRange <= 0
                    || distance > profile.WeaponRange
                )
            )
            {
                continue;
            }
            bestThreat = Math.Max(
                bestThreat,
                EstimateThreatProfileDamageAtDistance(profile, distance)
            );
        }
        return bestThreat;
    }

    private static IEnumerable<BattleUnitState> EnumerateReachableAllies(
        BattleState state,
        BattleGridService grid,
        BattleUnitState actor,
        int radius
    )
    {
        IReadOnlyList<BattleUnitState> units = state != null
            ? state.GetUnitsTyped()
            : Array.Empty<BattleUnitState>();
        foreach (BattleUnitState unit in units)
        {
            if (
                unit?.IsAlive() == true
                && unit.unit_id != actor.unit_id
                && BattleTargetTeamRules.IsUnitValidForFilter(actor, unit, "ally")
                && BattleEquipmentDefenseRules.InReach(state, grid, actor, unit, radius)
            )
            {
                yield return unit;
            }
        }
    }

    private static BattleUnitState ResolveCommandTarget(BattleState state, BattleCommand command)
    {
        StringName targetId = command?.target_unit_id ?? "";
        return targetId != "" && state.TryGetUnitTyped(targetId, out BattleUnitState target)
            ? target
            : null;
    }

    private static bool AddBeneficiary(
        HashSet<StringName> beneficiaryIds,
        BattleUnitState unit
    ) => unit?.IsAlive() == true && beneficiaryIds.Add(unit.unit_id);

    private static int ScaleBasisPoints(int value, int basisPoints) =>
        (int)Math.Clamp(
            (long)Math.Max(value, 0) * Math.Clamp(basisPoints, 0, 10000) / 10000,
            0L,
            int.MaxValue
        );
}
