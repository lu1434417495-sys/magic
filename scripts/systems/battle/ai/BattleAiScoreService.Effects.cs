using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class BattleAiScoreService
{
    private sealed class TargetRoleSummary
    {
        public int HealSkillCount;
        public int ControlSkillCount;
        public int BestRangedAttackRange;
        public int ThreatMultiplierBasisPoints = ThreatMultiplierBasisPointsDenominator;

        public bool HasHighThreatRole =>
            HealSkillCount > 0
            || ControlSkillCount > 0
            || BestRangedAttackRange >= MinRangedThreatRange;
    }

    private StringName ResolveMeteorUseCase(
        BattleAiScoreInput scoreInput,
        IReadOnlyList<MeteorSwarmNumericSummary> targetSummaries
    )
    {
        if (scoreInput == null)
        {
            return "";
        }
        scoreInput.low_value_penalty_reason = "";
        if (!string.IsNullOrEmpty(scoreInput.friendly_fire_reject_reason))
        {
            return "unsafe_friendly_fire";
        }
        if (HasMeteorDecapitationTarget(scoreInput, targetSummaries))
        {
            return "decapitation";
        }
        if (scoreInput.enemy_target_count >= 3)
        {
            return "cluster";
        }
        if (HasMeteorZoneDenial(scoreInput, targetSummaries))
        {
            return "zone_denial";
        }
        scoreInput.low_value_penalty_reason = "no_cluster_decapitation_or_zone_denial";
        scoreInput.hit_payoff_score -= Math.Max(_scoreProfile.TargetCountWeight, 0);
        return "impact";
    }

    private void RecordMeteorHighPriorityTarget(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        MeteorSwarmNumericSummary summary,
        int targetPriorityScore
    )
    {
        if (scoreInput == null || targetUnit == null || !IsMeteorScoreInput(scoreInput))
        {
            return;
        }
        List<string> reasons = ResolveMeteorHighPriorityReasons(
            context,
            targetUnit,
            summary,
            targetPriorityScore
        );
        if (reasons.Count == 0)
        {
            return;
        }
        AppendUniqueStringName(scoreInput.high_priority_target_ids, targetUnit.unit_id);
        scoreInput.high_priority_reasons[targetUnit.unit_id] = reasons;
    }

    private List<string> ResolveMeteorHighPriorityReasons(
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        MeteorSwarmNumericSummary summary,
        int targetPriorityScore
    )
    {
        var reasons = new List<string>();
        if (targetUnit == null)
        {
            return reasons;
        }
        if (IsMeteorEliteOrBossTarget(targetUnit))
        {
            reasons.Add("elite_or_boss");
        }
        TargetRoleSummary roleSummary = ResolveTargetRoleSummary(context, targetUnit);
        int threatMultiplier = roleSummary.ThreatMultiplierBasisPoints;
        if (
            roleSummary.HasHighThreatRole
            && threatMultiplier >= _scoreProfile.MeteorHighPriorityThreatMultiplierBp
        )
        {
            reasons.Add("role_threat_multiplier");
        }
        int centerDirectExpected = ResolveComponentExpectedDamage(
            summary.Components,
            "center_direct"
        );
        int maxHp = GetUnitMaxHp(targetUnit);
        int centerDirectHpPercent = RoundToInt(
            (double)centerDirectExpected * 100.0 / Math.Max(maxHp, 1)
        );
        if (
            centerDirectHpPercent >= _scoreProfile.MeteorHighPriorityDamageHpPercent
            && roleSummary.HasHighThreatRole
        )
        {
            reasons.Add("center_direct_high_role_damage");
        }
        if (targetPriorityScore >= _scoreProfile.MeteorHighPriorityTargetPriorityScore)
        {
            reasons.Add("target_priority_score");
        }
        int threatRank = ResolveMeteorThreatRank(context, targetUnit);
        if (threatRank > 0 && threatRank <= Math.Max(_scoreProfile.MeteorTopThreatRank, 0))
        {
            reasons.Add("top_threat_rank");
        }
        return reasons;
    }

    private static int ResolveComponentExpectedDamage(
        IEnumerable<MeteorSwarmComponentBreakdownEntry> components,
        StringName componentId
    )
    {
        foreach (
            MeteorSwarmComponentBreakdownEntry component in components
                ?? System.Array.Empty<MeteorSwarmComponentBreakdownEntry>()
        )
        {
            if (component.ComponentId == componentId)
            {
                return Math.Max(component.ExpectedDamage, 0);
            }
        }
        return 0;
    }

    private TargetRoleSummary ResolveTargetRoleSummary(
        IBattleAiScoreContext context,
        BattleUnitState targetUnit
    )
    {
        var summary = new TargetRoleSummary
        {
            ThreatMultiplierBasisPoints = ResolveTargetRoleThreatMultiplierBasisPoints(
                context,
                targetUnit
            ),
        };
        if (context == null || targetUnit == null)
        {
            return summary;
        }
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            ContextSkillDefinitions(context);
        foreach (
            StringName skillId in targetUnit.GetKnownActiveSkillsViewTyped()
        )
        {
            StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
            if (IsEmpty(normalizedSkillId))
            {
                continue;
            }
            SkillDefinition skillDefinition = GetSkillDefinition(
                skillDefinitions,
                normalizedSkillId
            );
            if (skillDefinition == null || skillDefinition.CombatProfile == null)
            {
                continue;
            }
            List<CombatEffectDefinition> roleEffectDefs = CollectRoleThreatEffectDefinitions(
                targetUnit,
                skillDefinition,
                ContextSkillCatalog(context)
            );
            if (IsHealOrSupportSkill(skillDefinition, roleEffectDefs))
            {
                summary.HealSkillCount += 1;
            }
            if (IsControlSkill(roleEffectDefs))
            {
                summary.ControlSkillCount += 1;
            }
            if (IsDamageSkill(roleEffectDefs))
            {
                int effectiveRange = BattleRangeService.GetEffectiveSkillThreatRange(
                    targetUnit,
                    skillDefinition
                );
                if (effectiveRange >= MinRangedThreatRange)
                {
                    summary.BestRangedAttackRange = Math.Max(
                        summary.BestRangedAttackRange,
                        effectiveRange
                    );
                }
            }
        }
        return summary;
    }

    private static bool IsMeteorEliteOrBossTarget(BattleUnitState targetUnit)
    {
        if (targetUnit == null || targetUnit.attribute_snapshot == null)
        {
            return false;
        }
        return targetUnit.attribute_snapshot.GetValue(BossTargetStatId) > 0
            || targetUnit.attribute_snapshot.GetValue(FortuneMarkTargetStatId)
                > 0;
    }

    private int ResolveMeteorThreatRank(IBattleAiScoreContext context, BattleUnitState targetUnit)
    {
        using BattleAiTraceSpan trace = new("_resolve_meteor_threat_rank");
        return ResolveMeteorThreatRankImpl(context, targetUnit);
    }

    private int ResolveMeteorThreatRankImpl(IBattleAiScoreContext context, BattleUnitState targetUnit)
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        if (!view.IsValid || actor == null || targetUnit == null)
        {
            return 0;
        }
        var enemies = new List<BattleUnitState>();
        foreach (BattleUnitState unitState in BattleAiSanitizedScoreBridge.GetUnits(view))
        {
            if (
                unitState == null
                || !unitState.IsAlive()
                || unitState.faction_id == actor.faction_id
            )
            {
                continue;
            }
            enemies.Add(unitState);
        }
        enemies.Sort(
            (left, right) =>
            {
                int leftMultiplier = ResolveTargetRoleThreatMultiplierBasisPoints(context, left);
                int rightMultiplier = ResolveTargetRoleThreatMultiplierBasisPoints(context, right);
                if (leftMultiplier != rightMultiplier)
                {
                    return rightMultiplier.CompareTo(leftMultiplier);
                }
                int leftBoss = IsMeteorEliteOrBossTarget(left) ? 1 : 0;
                int rightBoss = IsMeteorEliteOrBossTarget(right) ? 1 : 0;
                if (leftBoss != rightBoss)
                {
                    return rightBoss.CompareTo(leftBoss);
                }
                return string.CompareOrdinal(left.unit_id.ToString(), right.unit_id.ToString());
            }
        );
        for (int index = 0; index < enemies.Count; index += 1)
        {
            if (enemies[index] != null && enemies[index].unit_id == targetUnit.unit_id)
            {
                return index + 1;
            }
        }
        return 0;
    }

    private static bool HasMeteorDecapitationTarget(
        BattleAiScoreInput scoreInput,
        IReadOnlyList<MeteorSwarmNumericSummary> targetSummaries
    )
    {
        if (
            scoreInput == null
            || targetSummaries == null
            || targetSummaries.Count == 0
            || scoreInput.high_priority_target_ids.Count == 0
        )
        {
            return false;
        }
        foreach (MeteorSwarmNumericSummary summary in targetSummaries)
        {
            if (!summary.HasCenterDirect)
            {
                continue;
            }
            if (scoreInput.high_priority_target_ids.Contains(summary.TargetUnitId))
            {
                return true;
            }
        }
        return false;
    }

    private static List<MeteorSwarmNumericSummary> ReadTargetNumericSummaries(
        BattleSpecialProfilePreviewFacts facts
    )
    {
        if (facts is not MeteorSwarmPreviewFacts meteorFacts)
        {
            return new List<MeteorSwarmNumericSummary>();
        }
        if (meteorFacts.target_numeric_summaries.Count > 0)
        {
            return new List<MeteorSwarmNumericSummary>(meteorFacts.target_numeric_summaries);
        }
        return new List<MeteorSwarmNumericSummary>();
    }

    private static bool HasMeteorZoneDenial(
        BattleAiScoreInput scoreInput,
        IReadOnlyList<MeteorSwarmNumericSummary> targetSummaries
    )
    {
        if (scoreInput == null || scoreInput.estimated_terrain_effect_count <= 0)
        {
            return false;
        }
        return scoreInput.enemy_target_count > 0
            || targetSummaries == null
            || targetSummaries.Count == 0;
    }

    private string ResolveMeteorFriendlyFireRejectReason(
        BattleUnitState targetUnit,
        MeteorSwarmNumericSummary summary,
        int estimatedDamage,
        int worstCaseDamage,
        int statusCount
    )
    {
        if (targetUnit == null)
        {
            return "";
        }
        string targetLabel = targetUnit.unit_id.ToString();
        if (
            IsMeteorProtectedAlly(targetUnit)
            && MeteorSummaryHasAnyProtectedAllyConsequence(
                summary,
                estimatedDamage,
                worstCaseDamage,
                statusCount
            )
        )
        {
            return $"meteor_swarm_protected_ally:{targetLabel}";
        }
        int lethalProbability = summary.LethalProbabilityPercent;
        if (lethalProbability > 0 || worstCaseDamage >= Math.Max(targetUnit.GetCurrentHp(), 1))
        {
            return $"meteor_swarm_friendly_fire_lethal:{targetLabel}";
        }
        if (
            _scoreProfile != null
            && _scoreProfile.MeteorFriendlyFireProfileKind
                != BattleAiMeteorFriendlyFireProfile.Reckless
        )
        {
            if (
                summary.ExpectedDamageHpPercent
                >= _scoreProfile.MeteorFriendlyFireHardExpectedHpPercent
            )
            {
                return $"meteor_swarm_friendly_fire_expected_threshold:{targetLabel}";
            }
            if (
                summary.WorstCaseDamageHpPercent
                >= _scoreProfile.MeteorFriendlyFireHardWorstCaseHpPercent
            )
            {
                return $"meteor_swarm_friendly_fire_worst_threshold:{targetLabel}";
            }
        }
        if (summary.HardReject)
        {
            return $"meteor_swarm_friendly_fire_hard_reject:{targetLabel}";
        }
        return "";
    }

    private static bool IsMeteorProtectedAlly(BattleUnitState targetUnit)
    {
        if (targetUnit == null)
        {
            return false;
        }
        if (
            targetUnit.ai_blackboard?.meteor_protected_ally == true
            || targetUnit.ai_blackboard?.protected_ally == true
        )
        {
            return true;
        }
        return targetUnit.attribute_snapshot != null
            && targetUnit.attribute_snapshot.GetValue("protected_ally") > 0;
    }

    private static bool MeteorSummaryHasAnyProtectedAllyConsequence(
        MeteorSwarmNumericSummary summary,
        int estimatedDamage,
        int worstCaseDamage,
        int statusCount
    )
    {
        if (estimatedDamage > 0 || worstCaseDamage > 0 || statusCount > 0)
        {
            return true;
        }
        if (summary.ApPenalty > 0)
        {
            return true;
        }
        return summary.HostileTerrain?.HasProtectedAllyConsequence == true;
    }

    private static bool IsMeteorScoreInput(BattleAiScoreInput scoreInput)
    {
        if (scoreInput == null)
        {
            return false;
        }
        return scoreInput.special_profile_preview_facts?.profile_id == MeteorSwarmProfileId;
    }

    private static int GetUnitMaxHp(BattleUnitState unitState)
    {
        if (unitState == null)
        {
            return 1;
        }
        if (unitState.attribute_snapshot != null)
        {
            int maxHp = unitState.attribute_snapshot.GetValue("hp_max");
            if (maxHp > 0)
            {
                return maxHp;
            }
        }
        return Math.Max(unitState.GetCurrentHp(), 1);
    }

    private void PopulateEnemyTargetPayoff(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        int estimatedDamage,
        int estimatedHealing,
        int harmfulControlCount,
        int harmfulControlProbabilityBasisPoints,
        int beneficialControlCount,
        int estimatedTerrainEffectCount,
        int estimatedHeightDelta,
        int estimatedShieldAbsorbed,
        int estimatedEquipmentDurabilityLossBasisPoints,
        int estimatedEquipmentDestructionProbabilityBasisPoints,
        int lethalProbabilityBasisPoints,
        bool isExecute = false,
        int executeKillProbabilityBasisPoints = 0
    )
    {
        bool hasBeneficialEnemyEffect =
            estimatedDamage > 0
            || harmfulControlCount > 0
            || harmfulControlProbabilityBasisPoints > 0
            || estimatedShieldAbsorbed > 0
            || estimatedEquipmentDurabilityLossBasisPoints > 0
            || estimatedTerrainEffectCount > 0
            || estimatedHeightDelta > 0;
        if (hasBeneficialEnemyEffect)
        {
            scoreInput.effective_target_count += 1;
            scoreInput.CountedEffectiveTargetIdsTyped.Add(targetUnit.unit_id);
        }
        scoreInput.hit_payoff_score += estimatedDamage * _scoreProfile.DamageWeight;
        scoreInput.hit_payoff_score -= estimatedHealing * _scoreProfile.HealWeight;
        scoreInput.hit_payoff_score += harmfulControlCount * _scoreProfile.StatusWeight;
        scoreInput.hit_payoff_score += (int)Math.Clamp(
            (long)harmfulControlProbabilityBasisPoints * _scoreProfile.StatusWeight
                / 10000L,
            int.MinValue,
            int.MaxValue
        );
        scoreInput.hit_payoff_score +=
            estimatedShieldAbsorbed * Math.Max(_scoreProfile.ShieldAbsorbedWeight, 0);
        scoreInput.hit_payoff_score += (int)Math.Clamp(
            (long)estimatedEquipmentDurabilityLossBasisPoints
                * Math.Max(_scoreProfile.DamageWeight, 1)
                / 40000L,
            0L,
            int.MaxValue
        );
        scoreInput.hit_payoff_score += (int)Math.Clamp(
            (long)estimatedEquipmentDestructionProbabilityBasisPoints
                * Math.Max(_scoreProfile.StatusWeight, 1)
                / 10000L,
            0L,
            int.MaxValue
        );
        scoreInput.hit_payoff_score -= beneficialControlCount * _scoreProfile.StatusWeight;
        scoreInput.hit_payoff_score += estimatedTerrainEffectCount * _scoreProfile.TerrainWeight;
        scoreInput.hit_payoff_score += estimatedHeightDelta * _scoreProfile.HeightWeight;
        int targetPriorityBonus = ResolveTargetRoleThreatBonus(
            context,
            targetUnit,
            estimatedDamage,
            harmfulControlCount + (harmfulControlProbabilityBasisPoints > 0 ? 1 : 0),
            estimatedTerrainEffectCount,
            estimatedHeightDelta
        );
        scoreInput.target_priority_score += targetPriorityBonus;
        scoreInput.hit_payoff_score += targetPriorityBonus;
        int lethalBonus = ResolveExecuteLethalBonusFromBasisPoints(
            scoreInput,
            context,
            targetUnit,
            isExecute ? executeKillProbabilityBasisPoints : lethalProbabilityBasisPoints
        );
        scoreInput.hit_payoff_score += lethalBonus;
        scoreInput.target_priority_score += lethalBonus;
        if (harmfulControlCount > 0 || harmfulControlProbabilityBasisPoints > 0)
        {
            AppendUniqueStringName(scoreInput.estimated_control_target_ids, targetUnit.unit_id);
            if (IsPriorityThreatTarget(context, targetUnit))
            {
                AppendUniqueStringName(
                    scoreInput.estimated_control_threat_target_ids,
                    targetUnit.unit_id
                );
            }
        }
    }

    private void ApplyTargetExpectedOutcome(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState actor,
        BattleUnitState targetUnit,
        BattleTargetExpectedOutcome outcome,
        bool isChainTarget = false
    )
    {
        if (scoreInput == null || actor == null || targetUnit == null || outcome == null || outcome.IsEmpty)
        {
            return;
        }

        int estimatedDamage = outcome.Damage;
        int estimatedPostSaveDamage = outcome.PostSaveDamage;
        int estimatedShieldAbsorbed = outcome.ShieldAbsorbed;
        int damageLethalProbabilityBasisPoints = outcome.HasTypedLethalPreview
            ? outcome.LethalProbabilityBasisPoints
            : outcome.StableLethal
                || estimatedDamage >= Math.Max(targetUnit.GetCurrentHp(), 1)
                ? 10000
                : 0;
        int estimatedHealing = outcome.Healing;
        int estimatedShieldGainBasisPoints = outcome.ShieldGainBasisPoints;
        int estimatedEquipmentDurabilityLossBasisPoints =
            outcome.EquipmentDurabilityLossBasisPoints;
        int estimatedEquipmentDestructionProbabilityBasisPoints =
            outcome.EquipmentDestructionProbabilityBasisPoints;
        int harmfulStatusCount = outcome.HarmfulStatusCount;
        int beneficialStatusCount = outcome.BeneficialStatusCount;
        int harmfulControlCount = outcome.HarmfulControlCount;
        int beneficialControlCount = outcome.BeneficialControlCount;
        int harmfulControlProbabilityBasisPoints =
            outcome.HarmfulControlProbabilityBasisPoints;
        int estimatedTerrainEffectCount = outcome.TerrainEffectCount;
        int estimatedHeightDelta = outcome.HeightDelta;
        bool isAlly = targetUnit.faction_id == actor.faction_id;

        AppendSaveEstimatesForTarget(scoreInput, targetUnit, ToAiSaveEstimates(outcome.SaveEstimates));
        AppendDamageEstimatesForTarget(
            scoreInput,
            targetUnit,
            ToAiDamageBreakdowns(outcome.DamageEstimates)
        );

        scoreInput.estimated_damage += estimatedDamage;
        scoreInput.estimated_post_save_damage += estimatedPostSaveDamage;
        scoreInput.estimated_shield_absorbed += estimatedShieldAbsorbed;
        scoreInput.estimated_healing += estimatedHealing;
        scoreInput.estimated_shield_gain_basis_points += estimatedShieldGainBasisPoints;
        scoreInput.estimated_equipment_durability_loss_basis_points +=
            estimatedEquipmentDurabilityLossBasisPoints;
        scoreInput.estimated_equipment_destruction_probability_basis_points = Math.Max(
            scoreInput.estimated_equipment_destruction_probability_basis_points,
            estimatedEquipmentDestructionProbabilityBasisPoints
        );
        scoreInput.estimated_status_count +=
            harmfulStatusCount
            + beneficialStatusCount
            + harmfulControlCount
            + beneficialControlCount;
        scoreInput.estimated_control_count += harmfulControlCount + beneficialControlCount;
        scoreInput.estimated_control_probability_basis_points +=
            harmfulControlProbabilityBasisPoints;
        scoreInput.estimated_terrain_effect_count += estimatedTerrainEffectCount;
        scoreInput.estimated_height_delta += estimatedHeightDelta;
        if (outcome.IsExecute)
        {
            scoreInput.execute_kill_probability_basis_points = Math.Max(
                scoreInput.execute_kill_probability_basis_points,
                outcome.KillProbabilityBasisPoints
            );
            scoreInput.execute_soul_fracture_applied =
                scoreInput.execute_soul_fracture_applied || outcome.SoulFractureApplied;
        }

        if (isChainTarget)
        {
            scoreInput.estimated_chain_target_count += 1;
            if (isAlly)
            {
                scoreInput.estimated_chain_ally_target_count += 1;
            }
            else
            {
                scoreInput.estimated_chain_enemy_target_count += 1;
            }
        }

        if (isAlly)
        {
            scoreInput.ally_target_count += 1;
            scoreInput.CountedAllyTargetIdsTyped.Add(targetUnit.unit_id);
            scoreInput.estimated_ally_damage += estimatedDamage;
            scoreInput.estimated_ally_healing += estimatedHealing;
            scoreInput.estimated_ally_shield_gain_basis_points +=
                estimatedShieldGainBasisPoints;
            PopulateAllyTargetPayoff(
                scoreInput,
                targetUnit,
                estimatedDamage,
                estimatedHealing,
                estimatedShieldGainBasisPoints,
                harmfulControlCount,
                harmfulControlProbabilityBasisPoints,
                beneficialControlCount,
                damageLethalProbabilityBasisPoints,
                outcome.IsExecute,
                outcome.KillProbabilityBasisPoints
            );
            return;
        }

        scoreInput.enemy_target_count += 1;
        // Keep lethal/shield timing estimates, but do not value the source's
        // already scheduled HP damage a second time as new lifetime output.
        scoreInput.hit_payoff_score -= outcome.RetimedDamage * _scoreProfile.DamageWeight;
        scoreInput.estimated_enemy_damage += estimatedDamage;
        scoreInput.estimated_enemy_healing += estimatedHealing;
        PopulateEnemyTargetPayoff(
            scoreInput,
            context,
            targetUnit,
            estimatedDamage,
            estimatedHealing,
            harmfulControlCount,
            harmfulControlProbabilityBasisPoints,
            beneficialControlCount,
            estimatedTerrainEffectCount,
            estimatedHeightDelta,
            estimatedShieldAbsorbed,
            estimatedEquipmentDurabilityLossBasisPoints,
            estimatedEquipmentDestructionProbabilityBasisPoints,
            damageLethalProbabilityBasisPoints,
            outcome.IsExecute,
            outcome.KillProbabilityBasisPoints
        );
    }

    private void ApplyRedirectedExpectedOutcomes(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState actor,
        IReadOnlyList<BattleRedirectedDamageExpectedOutcome> redirectedOutcomes
    )
    {
        SanitizedBattleView view = ContextView(context);
        if (
            scoreInput == null
            || actor == null
            || !view.IsValid
            || redirectedOutcomes == null
            || redirectedOutcomes.Count == 0
        )
        {
            return;
        }
        foreach (BattleRedirectedDamageExpectedOutcome redirected in redirectedOutcomes)
        {
            if (redirected.RedirectedDamage <= 0)
            {
                continue;
            }
            BattleUnitState targetUnit = GetUnit(view, redirected.TargetUnitId);
            if (targetUnit == null)
            {
                continue;
            }
            AppendDamageEstimatesForTarget(
                scoreInput,
                targetUnit,
                new[]
                {
                    new DamageEstimateBreakdown
                    {
                        HpDamage = redirected.RedirectedDamage,
                        Damage = redirected.RedirectedDamage,
                        PostSaveDamage = redirected.RedirectedDamage,
                        IncomingBudgetDamage = redirected.RawRedirectedDamage,
                        StableLethal = redirected.StableLethal,
                        LethalProbabilityBasisPoints = redirected.LethalProbabilityBasisPoints,
                    },
                }
            );
            scoreInput.estimated_damage += redirected.RedirectedDamage;
            scoreInput.estimated_post_save_damage += redirected.RedirectedDamage;

            if (targetUnit.faction_id == actor.faction_id)
            {
                scoreInput.estimated_ally_damage += redirected.RedirectedDamage;
                if (!redirected.WasPlannedTarget)
                {
                    scoreInput.ally_target_count += 1;
                }
                PopulateAllyTargetPayoff(
                    scoreInput,
                    targetUnit,
                    redirected.RedirectedDamage,
                    0,
                    0,
                    0,
                    0,
                    0,
                    redirected.LethalProbabilityBasisPoints
                );
                continue;
            }

            scoreInput.estimated_enemy_damage += redirected.RedirectedDamage;
            if (!redirected.WasPlannedTarget)
            {
                scoreInput.enemy_target_count += 1;
            }
            bool alreadyLethal = ContainsUnitId(
                scoreInput.estimated_lethal_target_ids,
                targetUnit.unit_id
            );
            PopulateEnemyTargetPayoff(
                scoreInput,
                context,
                targetUnit,
                redirected.RedirectedDamage,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                alreadyLethal ? 0 : redirected.LethalProbabilityBasisPoints
            );
        }
    }

    private static List<DamageSaveEstimate> ToAiSaveEstimates(
        IReadOnlyList<BattleExpectedSaveEstimate> source
    )
    {
        var result = new List<DamageSaveEstimate>();
        if (source == null || source.Count == 0)
        {
            return result;
        }
        foreach (BattleExpectedSaveEstimate item in source)
        {
            if (item == null)
            {
                continue;
            }
            result.Add(
                new DamageSaveEstimate
                {
                    HasSave = item.HasSave,
                    DamageBeforeSave = item.DamageBeforeSave,
                    DamageAfterSaveEstimate = item.DamageAfterSaveEstimate,
                    DamageOnSaveFailure = item.DamageOnSaveFailure,
                    DamageOnSaveSuccess = item.DamageOnSaveSuccess,
                    SavePartialOnSuccess = item.SavePartialOnSuccess,
                    SaveSuccessProbabilityBasisPoints = item.SaveSuccessProbabilityBasisPoints,
                    SaveSuccessRatePercent = item.SaveSuccessRatePercent,
                    SaveFailureProbabilityBasisPoints = item.SaveFailureProbabilityBasisPoints,
                    Dc = item.Dc,
                    Ability = item.Ability,
                    SaveTag = item.SaveTag,
                    AdvantageState = item.AdvantageState,
                    AbilityValue = item.AbilityValue,
                    AbilityModifier = item.AbilityModifier,
                    Bonus = item.Bonus,
                    Immune = item.Immune,
                    HitCount = item.HitCount,
                }
            );
        }
        return result;
    }

    private static List<DamageEstimateBreakdown> ToAiDamageBreakdowns(
        IReadOnlyList<BattleExpectedDamageBreakdown> source
    )
    {
        var result = new List<DamageEstimateBreakdown>();
        if (source == null || source.Count == 0)
        {
            return result;
        }
        foreach (BattleExpectedDamageBreakdown item in source)
        {
            if (item == null)
            {
                continue;
            }
            result.Add(
                new DamageEstimateBreakdown
                {
                    PeriodicHealingDenied = item.PeriodicHealingDenied,
                    HpDamage = item.HpDamage,
                    Damage = item.Damage,
                    PostSaveDamage = item.PostSaveDamage,
                    IncomingBudgetDamage = item.IncomingBudgetDamage,
                    ShieldAbsorbed = item.ShieldAbsorbed,
                    ShieldBroken = item.ShieldBroken,
                    StableLethal = item.StableLethal,
                    LethalProbabilityBasisPoints = item.LethalProbabilityBasisPoints,
                    SaveEstimates = ToAiSaveEstimates(item.SaveEstimates),
                    DamageEvents = CloneTraceObjectList(item.DamageEvents),
                    Diagnostics = CloneTraceObjectList(item.Diagnostics),
                }
            );
        }
        return result;
    }

    private void PopulateEquipmentRangedDamageMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        BattleEquipmentRangedDamagePreview rangedPreview =
            scoreInput?.preview?.EquipmentRangedDamagePreviewTyped;
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        if (
            rangedPreview == null
            || !view.IsValid
            || actor == null
            || rangedPreview.Targets == null
        )
        {
            return;
        }

        int payoffProbabilityBasisPoints = ResolveHitPayoffProbabilityBasisPoints(
            scoreInput.preview?.hit_preview,
            scoreInput.estimated_hit_rate_percent
        );
        foreach (BattleEquipmentRangedTargetDamagePreview targetPreview in rangedPreview.Targets)
        {
            int incrementalDamage = Math.Max(
                targetPreview?.IncrementalExpectedHpDamage ?? 0,
                0
            );
            if (
                targetPreview == null
                || targetPreview.TargetUnitId == ""
                || incrementalDamage <= 0
            )
            {
                continue;
            }
            BattleUnitState targetUnit = GetUnit(view, targetPreview.TargetUnitId);
            if (targetUnit == null)
                continue;

            bool wasPlannedTarget = ContainsUnitId(
                scoreInput.target_unit_ids,
                targetUnit.unit_id
            );
            int existingDamage = SumExpectedHpDamage(
                scoreInput.damage_estimates_by_target_id,
                targetUnit.unit_id
            );
            AppendDamageEstimatesForTarget(
                scoreInput,
                targetUnit,
                new[]
                {
                    new DamageEstimateBreakdown
                    {
                        HpDamage = incrementalDamage,
                        Damage = incrementalDamage,
                        PostSaveDamage = incrementalDamage,
                        IncomingBudgetDamage = incrementalDamage,
                        StableLethal =
                            existingDamage + targetPreview.IncrementalMinimumHpDamage
                            >= Math.Max(targetUnit.GetCurrentHp(), 1),
                    },
                }
            );
            scoreInput.estimated_damage += incrementalDamage;
            scoreInput.estimated_post_save_damage += incrementalDamage;

            int payoffBefore = scoreInput.hit_payoff_score;
            int effectiveTargetsBefore = scoreInput.effective_target_count;
            bool effectiveTargetTrackedBefore =
                scoreInput.CountedEffectiveTargetIdsTyped.Contains(targetUnit.unit_id);
            if (targetUnit.faction_id == actor.faction_id)
            {
                scoreInput.estimated_ally_damage += incrementalDamage;
                if (!wasPlannedTarget)
                {
                    scoreInput.ally_target_count += 1;
                    scoreInput.CountedAllyTargetIdsTyped.Add(targetUnit.unit_id);
                }
                PopulateAllyTargetPayoff(
                    scoreInput,
                    targetUnit,
                    incrementalDamage,
                    0,
                    0,
                    0,
                    0,
                    0,
                    existingDamage + incrementalDamage
                        >= Math.Max(targetUnit.GetCurrentHp(), 1)
                            ? 10000
                            : 0
                );
            }
            else
            {
                scoreInput.estimated_enemy_damage += incrementalDamage;
                if (!wasPlannedTarget)
                    scoreInput.enemy_target_count += 1;
                bool alreadyLethal = ContainsUnitId(
                    scoreInput.estimated_lethal_target_ids,
                    targetUnit.unit_id
                );
                PopulateEnemyTargetPayoff(
                    scoreInput,
                    context,
                    targetUnit,
                    incrementalDamage,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    alreadyLethal
                        ? 0
                        : existingDamage + incrementalDamage
                            >= Math.Max(targetUnit.GetCurrentHp(), 1)
                                ? 10000
                                : 0
                );
            }
            if (wasPlannedTarget)
            {
                scoreInput.effective_target_count = effectiveTargetsBefore;
                if (!effectiveTargetTrackedBefore)
                {
                    scoreInput.CountedEffectiveTargetIdsTyped.Remove(
                        targetUnit.unit_id
                    );
                }
            }
            scoreInput.hit_payoff_score = payoffBefore + RoundToInt(
                (scoreInput.hit_payoff_score - payoffBefore)
                    * (double)payoffProbabilityBasisPoints
                    / 10000.0
            );
            if (!wasPlannedTarget)
                scoreInput.target_unit_ids.Add(targetUnit.unit_id);
        }
        scoreInput.target_count = scoreInput.target_unit_ids.Count;
    }

    private static int SumExpectedHpDamage(
        IReadOnlyDictionary<StringName, List<DamageEstimateBreakdown>> estimatesByTargetId,
        StringName targetUnitId
    )
    {
        if (
            estimatesByTargetId == null
            || !estimatesByTargetId.TryGetValue(targetUnitId, out List<DamageEstimateBreakdown> estimates)
            || estimates == null
        )
        {
            return 0;
        }
        int result = 0;
        foreach (DamageEstimateBreakdown estimate in estimates)
            result = checked(result + Math.Max(estimate?.HpDamage ?? 0, 0));
        return result;
    }

    private void PopulateAllyTargetPayoff(
        BattleAiScoreInput scoreInput,
        BattleUnitState targetUnit,
        int estimatedDamage,
        int estimatedHealing,
        int estimatedShieldGainBasisPoints,
        int harmfulControlCount,
        int harmfulControlProbabilityBasisPoints,
        int beneficialControlCount,
        int damageLethalProbabilityBasisPoints,
        bool isExecute = false,
        int executeKillProbabilityBasisPoints = 0
    )
    {
        bool hasAllyBenefit =
            estimatedHealing > 0
            || estimatedShieldGainBasisPoints > 0
            || beneficialControlCount > 0;
        if (hasAllyBenefit)
        {
            scoreInput.effective_target_count += 1;
            scoreInput.CountedEffectiveTargetIdsTyped.Add(targetUnit.unit_id);
            scoreInput.hit_payoff_score += estimatedHealing * _scoreProfile.HealWeight;
            scoreInput.hit_payoff_score += (int)Math.Clamp(
                (long)estimatedShieldGainBasisPoints * _scoreProfile.HealWeight / 10000L,
                int.MinValue,
                int.MaxValue
            );
            scoreInput.hit_payoff_score += beneficialControlCount * _scoreProfile.StatusWeight;
        }
        if (
            estimatedDamage <= 0
            && harmfulControlCount <= 0
            && harmfulControlProbabilityBasisPoints <= 0
        )
        {
            return;
        }
        scoreInput.estimated_friendly_fire_target_count += 1;
        scoreInput.estimated_friendly_fire_damage += estimatedDamage;
        if (harmfulControlCount > 0 || harmfulControlProbabilityBasisPoints > 0)
        {
            scoreInput.estimated_friendly_control_target_count += 1;
        }
        int penalty =
            estimatedDamage * _scoreProfile.FriendlyFireDamageWeight
            + _scoreProfile.FriendlyFireTargetWeight
            + harmfulControlCount * _scoreProfile.FriendlyControlTargetWeight
            + (int)Math.Clamp(
                (long)harmfulControlProbabilityBasisPoints
                    * _scoreProfile.FriendlyControlTargetWeight
                    / 10000L,
                int.MinValue,
                int.MaxValue
            );
        bool isFriendlyLethal =
            isExecute
                ? Mathf.Clamp(executeKillProbabilityBasisPoints, 0, 10000) > 0
                : Mathf.Clamp(damageLethalProbabilityBasisPoints, 0, 10000) >= 10000;
        if (isFriendlyLethal)
        {
            scoreInput.estimated_friendly_lethal_target_count += 1;
            penalty += _scoreProfile.FriendlyLethalTargetWeight;
        }
        scoreInput.friendly_fire_penalty_score += penalty;
        scoreInput.hit_payoff_score -= penalty;
    }

    private static int CountHostileSpellReactionThreats(
        IBattleAiScoreContext context,
        BattleUnitState sourceUnit,
        CombatSpellReactionDefinition reaction
    )
    {
        SanitizedBattleView view = ContextView(context);
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            ContextSkillDefinitions(context);
        if (!view.IsValid || sourceUnit == null || reaction == null)
            return 0;
        int reactionRange = Math.Max(BattleRangeService.GetWeaponAttackRange(sourceUnit), 0);
        int count = 0;
        foreach (BattleUnitState candidate in BattleAiSanitizedScoreBridge.GetUnits(view))
        {
            if (
                candidate?.IsAlive() != true
                || candidate.faction_id == sourceUnit.faction_id
                || BattleGridDistanceService.GetDistanceBetweenUnits(sourceUnit, candidate)
                    > reactionRange
            )
            {
                continue;
            }
            foreach (StringName skillId in candidate.GetKnownActiveSkillIdsTyped())
            {
                SkillDefinition candidateSkill = GetSkillDefinition(skillDefinitions, skillId);
                if (
                    candidateSkill?.CombatProfile != null
                    && ContainsCategory(
                        candidateSkill.CombatProfile.DeliveryCategories,
                        reaction.TriggerDeliveryCategory
                    )
                )
                {
                    count++;
                    break;
                }
            }
        }
        return count;
    }

    private void PopulateSpellReactionThreatMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition
    )
    {
        CombatSpellReactionDefinition reaction = skillDefinition?.CombatProfile?.SpellReaction;
        BattleUnitState actor = ContextUnitState(context);
        if (
            scoreInput == null
            || actor == null
            || reaction == null
            || CountHostileSpellReactionThreats(context, actor, reaction) <= 0
        )
        {
            return;
        }
        scoreInput.estimated_status_count += 1;
        scoreInput.estimated_control_count += 1;
        scoreInput.ally_target_count += 1;
        PopulateAllyTargetPayoff(
            scoreInput,
            actor,
            estimatedDamage: 0,
            estimatedHealing: 0,
            estimatedShieldGainBasisPoints: 0,
            harmfulControlCount: 0,
            harmfulControlProbabilityBasisPoints: 0,
            beneficialControlCount: 1,
            damageLethalProbabilityBasisPoints: 0
        );
    }

    private static bool ContainsCategory(
        IReadOnlyList<StringName> categories,
        StringName expected
    )
    {
        if (expected == "")
            return false;
        foreach (StringName category in categories ?? Array.Empty<StringName>())
        {
            if (category == expected)
                return true;
        }
        return false;
    }

    private static List<CombatEffectDefinition> RepeatEffectDefinitions(
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        int hitCount
    )
    {
        var repeated = new List<CombatEffectDefinition>();
        int safeHitCount = Math.Max(hitCount, 1);
        for (int i = 0; i < safeHitCount; i += 1)
        {
            foreach (
                CombatEffectDefinition effectDefinition in effectDefinitions
                    ?? System.Array.Empty<CombatEffectDefinition>()
            )
            {
                if (effectDefinition != null)
                {
                    repeated.Add(effectDefinition);
                }
            }
        }
        return repeated;
    }

    private static StringName ResolveEffectTargetFilter(
        SkillDefinition skillDefinition,
        CombatEffectDefinition effectDefinition
    )
    {
        StringName resolved =
            effectDefinition != null && !IsEmpty(effectDefinition.EffectTargetTeamFilter)
                ? effectDefinition.EffectTargetTeamFilter
                : skillDefinition?.CombatProfile?.TargetTeamFilter ?? new StringName("");
        if (!IsEmpty(resolved))
        {
            return resolved;
        }
        BattleEffectKind effectKind = effectDefinition?.EffectKind ?? BattleEffectKind.Unknown;
        if (
            effectKind == BattleEffectKind.Heal
            || effectKind == BattleEffectKind.Shield
            || effectKind == BattleEffectKind.LayeredBarrier
            || effectKind == BattleEffectKind.StaminaRestore
        )
        {
            return "ally";
        }
        return "enemy";
    }

    private static bool IsUnitValidForEffect(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        StringName targetFilter,
        CombatEffectDefinition effectDefinition = null
    )
    {
        return BattleTargetTeamRules.IsUnitValidForFilter(
                sourceUnit,
                targetUnit,
                targetFilter,
                new BattleTargetTeamRules.TargetFilterOptions(
                    AllowDeadTargets: BattleEffectTargetRequirementRules.AllowsDeadUnitTarget(effectDefinition))
            )
            && BattleEffectTargetRequirementRules.IsSatisfied(
                effectDefinition,
                targetUnit
            );
    }

    private static bool IsBeneficialEffectFilter(StringName targetFilter)
    {
        return BattleTargetTeamRules.IsBeneficialFilter(targetFilter);
    }

    private void PopulateChainDamageMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        BattleChainDamagePreviewData preview = scoreInput?.preview?.ChainDamagePreviewTyped;
        if (scoreInput == null || !view.IsValid || actor == null || preview == null)
            return;
        foreach (BattleChainDamagePreviewHopData hop in preview.NormalHops)
        {
            if (hop.Blocked)
                break;
            BattleUnitState target = GetUnit(view, hop.TargetUnitId);
            if (target == null)
                continue;
            scoreInput.estimated_chain_target_count += 1;
            if (target.faction_id == actor.faction_id)
                scoreInput.estimated_chain_ally_target_count += 1;
            else
                scoreInput.estimated_chain_enemy_target_count += 1;
        }
    }

}
