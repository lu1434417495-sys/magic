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
    private sealed class TargetEffectMetrics
    {
        public BattleUnitState EquipmentMeleeSourceAfter;
        public bool IsEmpty = true;
        public int Damage;
        public int RetimedDamage;
        public int PostSaveDamage;
        public int ShieldAbsorbed;
        public bool StableLethal;
        public int LethalProbabilityBasisPoints;
        public bool HasTypedLethalPreview;
        public bool IsExecute;
        public int KillProbabilityBasisPoints;
        public bool SoulFractureApplied;
        public int Healing;
        public int ShieldGainBasisPoints;
        public int EquipmentDurabilityLossBasisPoints;
        public int EquipmentDestructionProbabilityBasisPoints;
        public int HarmfulStatusCount;
        public int BeneficialStatusCount;
        public int HarmfulControlCount;
        public int BeneficialControlCount;
        public int HarmfulControlProbabilityBasisPoints;
        public int TerrainEffectCount;
        public int HeightDelta;
        public List<DamageSaveEstimate> SaveEstimates = new();
        public List<DamageEstimateBreakdown> DamageEstimates = new();

        public TargetEffectMetrics Clone()
        {
            return new TargetEffectMetrics
            {
                IsEmpty = IsEmpty,
                Damage = Damage,
                RetimedDamage = RetimedDamage,
                PostSaveDamage = PostSaveDamage,
                ShieldAbsorbed = ShieldAbsorbed,
                StableLethal = StableLethal,
                LethalProbabilityBasisPoints = LethalProbabilityBasisPoints,
                HasTypedLethalPreview = HasTypedLethalPreview,
                IsExecute = IsExecute,
                KillProbabilityBasisPoints = KillProbabilityBasisPoints,
                SoulFractureApplied = SoulFractureApplied,
                Healing = Healing,
                ShieldGainBasisPoints = ShieldGainBasisPoints,
                EquipmentDurabilityLossBasisPoints = EquipmentDurabilityLossBasisPoints,
                EquipmentDestructionProbabilityBasisPoints =
                    EquipmentDestructionProbabilityBasisPoints,
                HarmfulStatusCount = HarmfulStatusCount,
                BeneficialStatusCount = BeneficialStatusCount,
                HarmfulControlCount = HarmfulControlCount,
                BeneficialControlCount = BeneficialControlCount,
                HarmfulControlProbabilityBasisPoints =
                    HarmfulControlProbabilityBasisPoints,
                TerrainEffectCount = TerrainEffectCount,
                HeightDelta = HeightDelta,
                SaveEstimates = CloneSaveEstimates(SaveEstimates),
                DamageEstimates = CloneDamageEstimates(DamageEstimates),
            };
        }
    }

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
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        if (state == null || actor == null || targetUnit == null)
        {
            return 0;
        }
        var enemies = new List<BattleUnitState>();
        foreach (BattleUnitState unitState in state.GetUnitsTyped())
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

    private void PopulateTargetEffectMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int hitCount = 1,
        bool isChainTarget = false,
        SkillDefinition skillDefinition = null,
        BattleUnitState sourceUnitOverride = null,
        BattleEquipmentDefenseUnitProjection defenseProjection = null
    )
    {
        using BattleAiTraceSpan trace = new("_populate_target_effect_metrics");
        PopulateTargetEffectMetricsImpl(
            scoreInput,
            context,
            targetUnit,
            effectDefinitions,
            hitCount,
            isChainTarget,
            skillDefinition,
            sourceUnitOverride,
            defenseProjection
        );
    }

    private void PopulateEquipmentRangedDamageMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        BattleEquipmentRangedDamagePreview rangedPreview =
            scoreInput?.preview?.EquipmentRangedDamagePreviewTyped;
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        if (
            rangedPreview == null
            || state == null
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
            BattleUnitState targetUnit = GetUnit(state, targetPreview.TargetUnitId);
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

    private void PopulateTargetEffectMetricsImpl(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int hitCount = 1,
        bool isChainTarget = false,
        SkillDefinition skillDefinition = null,
        BattleUnitState sourceUnitOverride = null,
        BattleEquipmentDefenseUnitProjection defenseProjection = null
    )
    {
        BattleUnitState actor = sourceUnitOverride ?? ContextUnitState(context);
        if (scoreInput == null || actor == null || targetUnit == null || hitCount <= 0)
        {
            return;
        }
        skillDefinition ??= ResolveScoreInputSkillDefinition(scoreInput, context);
        if (skillDefinition?.CombatProfile?.RearAttack != null
            && scoreInput.preview?.allowed == true
            && scoreInput.preview.resolved_anchor_coord != new Vector2I(-1, -1))
            actor = BattleRearAttackRules.ProjectSource(actor, scoreInput.preview.resolved_anchor_coord);
        if (scoreInput.command != null && (scoreInput.command.equipment_discharge_pool_id != ""
            || scoreInput.command.equipment_melee_burst_segments > 0))
        {
            if (scoreInput.EquipmentMeleeProjectionSource == null)
            {
                actor = actor.DuplicateForPreview();
                BattleEquipmentMeleeCommandRules.BeginProjectedMeleeCommand(actor,scoreInput.command,
                    ContextState(context),context.equipment_ability_bindings,out _,effectDefinitions);
                scoreInput.EquipmentMeleeProjectionSource = actor;
            }
            else actor = scoreInput.EquipmentMeleeProjectionSource;
        }
        TargetEffectMetrics targetMetrics = BuildTargetEffectMetrics(
            context,
            skillDefinition,
            actor,
            targetUnit,
            effectDefinitions,
            hitCount,
            defenseProjection
        );
        if (scoreInput.EquipmentMeleeProjectionSource != null && targetMetrics.EquipmentMeleeSourceAfter != null)
            scoreInput.EquipmentMeleeProjectionSource = targetMetrics.EquipmentMeleeSourceAfter;
        if (targetMetrics.IsEmpty)
        {
            return;
        }

        int estimatedDamage = targetMetrics.Damage;
        int estimatedPostSaveDamage = targetMetrics.PostSaveDamage;
        int estimatedShieldAbsorbed = targetMetrics.ShieldAbsorbed;
        int damageLethalProbabilityBasisPoints = targetMetrics.HasTypedLethalPreview
            ? targetMetrics.LethalProbabilityBasisPoints
            : targetMetrics.StableLethal
                || estimatedDamage >= Math.Max(targetUnit.GetCurrentHp(), 1)
                ? 10000
                : 0;
        int estimatedHealing = targetMetrics.Healing;
        int estimatedShieldGainBasisPoints = targetMetrics.ShieldGainBasisPoints;
        int estimatedEquipmentDurabilityLossBasisPoints =
            targetMetrics.EquipmentDurabilityLossBasisPoints;
        int estimatedEquipmentDestructionProbabilityBasisPoints =
            targetMetrics.EquipmentDestructionProbabilityBasisPoints;
        int harmfulStatusCount = targetMetrics.HarmfulStatusCount;
        int beneficialStatusCount = targetMetrics.BeneficialStatusCount;
        int harmfulControlCount = targetMetrics.HarmfulControlCount;
        int beneficialControlCount = targetMetrics.BeneficialControlCount;
        int harmfulControlProbabilityBasisPoints =
            targetMetrics.HarmfulControlProbabilityBasisPoints;
        int estimatedTerrainEffectCount = targetMetrics.TerrainEffectCount;
        int estimatedHeightDelta = targetMetrics.HeightDelta;
        bool isAlly = targetUnit.faction_id == actor.faction_id;
        AppendSaveEstimatesForTarget(scoreInput, targetUnit, targetMetrics.SaveEstimates);
        AppendDamageEstimatesForTarget(scoreInput, targetUnit, targetMetrics.DamageEstimates);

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
        if (targetMetrics.IsExecute)
        {
            scoreInput.execute_kill_probability_basis_points = Math.Max(
                scoreInput.execute_kill_probability_basis_points,
                targetMetrics.KillProbabilityBasisPoints
            );
            scoreInput.execute_soul_fracture_applied =
                scoreInput.execute_soul_fracture_applied || targetMetrics.SoulFractureApplied;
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
                targetMetrics.IsExecute,
                targetMetrics.KillProbabilityBasisPoints
            );
            return;
        }

        scoreInput.enemy_target_count += 1;
        // Keep lethal/shield timing estimates, but do not value the source's
        // already scheduled HP damage a second time as new lifetime output.
        scoreInput.hit_payoff_score -= targetMetrics.RetimedDamage * _scoreProfile.DamageWeight;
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
            targetMetrics.IsExecute,
            targetMetrics.KillProbabilityBasisPoints
        );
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

    private TargetEffectMetrics BuildTargetEffectMetrics(
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int hitCount = 1,
        BattleEquipmentDefenseUnitProjection defenseProjection = null
    )
    {
        using BattleAiTraceSpan trace = new("_build_target_effect_metrics");
        TargetEffectMetrics result;
        if (
            defenseProjection == null
            && _decisionScopeActive
            && sourceUnit?.EquipmentChargeState.CurrentCommand == null
        )
        {
            TargetEffectMetricsCacheKey cacheKey = BuildTargetEffectMetricsCacheKey(
                context,
                skillDefinition,
                sourceUnit,
                targetUnit,
                effectDefinitions,
                hitCount
            );
            if (_targetEffectMetricsCache.TryGetValue(cacheKey, out TargetEffectMetrics cached))
            {
                return cached.Clone();
            }
            result = BuildTargetEffectMetricsImpl(
                context,
                skillDefinition,
                sourceUnit,
                targetUnit,
                effectDefinitions,
                hitCount,
                defenseProjection
            );
            _targetEffectMetricsCache[cacheKey] = result.Clone();
        }
        else
        {
            result = BuildTargetEffectMetricsImpl(
                context,
                skillDefinition,
                sourceUnit,
                targetUnit,
                effectDefinitions,
                hitCount,
                defenseProjection
            );
        }
        return result;
    }

    private static TargetEffectMetricsCacheKey BuildTargetEffectMetricsCacheKey(
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int hitCount
    )
    {
        return new TargetEffectMetricsCacheKey(
            ResolveSkillId(skillDefinition),
            ProgressionDataUtils.to_string_name(sourceUnit?.unit_id ?? ""),
            ProgressionDataUtils.to_string_name(targetUnit?.unit_id ?? ""),
            Math.Max(hitCount, 1),
            BuildCombatEffectSignature(effectDefinitions),
            HashCode.Combine(
                BuildUnitEffectSignature(sourceUnit),
                BuildEquipmentSpellCastSignature(sourceUnit?.EquipmentSpellCast),
                BuildHuntEffectSignature(ContextState(context), sourceUnit)
            ),
            HashCode.Combine(BuildUnitEffectSignature(targetUnit),
                targetUnit == null ? 0 : ResolveThreatReadyInTu(ContextState(context), targetUnit))
        );
    }

    private static int BuildHuntEffectSignature(BattleState state, BattleUnitState owner)
    {
        if (state == null || owner == null) return 0;
        unchecked
        {
            int hash = 17;
            foreach (BattleHuntProfileSource source in BattleEquipmentHuntRules.GetActiveProfiles(state, owner))
            {
                hash = hash * 31 + source.BindingId.GetHashCode();
                hash = hash * 31 + source.SourceKey.GetHashCode();
                hash = hash * 31 + source.Profile.GetHashCode();
                var mark = BattleEquipmentHuntRules.GetActiveMark(state, owner, source.Profile.LogicalGroupId);
                hash = hash * 31 + (mark?.TargetUnitId.GetHashCode() ?? 0);
                hash = hash * 31 + (mark?.ExpiresAtTu ?? 0);
                BattleHuntProgressView progress = BattleEquipmentHuntRules.GetProgress(state, owner, source.Profile.LogicalGroupId);
                hash = hash * 31 + progress.Points;
                hash = hash * 31 + progress.MarkEpoch.GetHashCode();
            }
            return hash;
        }
    }

    private static int BuildCombatEffectSignature(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        unchecked
        {
            int hash = 17;
            int count = 0;
            foreach (
                CombatEffectDefinition effectDefinition in effectDefinitions
                    ?? System.Array.Empty<CombatEffectDefinition>()
            )
            {
                count += 1;
                hash = hash * 31 + (int)(effectDefinition?.EffectKind ?? BattleEffectKind.Unknown);
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.EffectType ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.EffectTargetTeamFilter ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.StatusId ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.SaveFailureStatusId ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.TerrainEffectId ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.TerrainReplaceTo ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.DamageTag ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.DamageCategory ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.DrBypassTag ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.SaveAbility ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.SaveTag ?? "").GetHashCode();
                hash = hash * 31 + (effectDefinition?.Power ?? 0);
                hash = hash * 31 + (int)(effectDefinition?.BonusConditionKind ?? BattleDamageBonusConditionKind.Unknown);
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.BonusConditionCreatureTypeTag ?? "").GetHashCode();
                hash = hash * 31 + ProgressionDataUtils.to_string_name(effectDefinition?.BonusConditionTargetStatusId ?? "").GetHashCode();
                hash = hash * 31 + (effectDefinition?.BonusConditionTargetStatusMinStacks ?? 0);
                hash = hash * 31 + (effectDefinition?.BonusDamageDiceCount ?? 0);
                hash = hash * 31 + (effectDefinition?.BonusDamageDiceSides ?? 0);
                hash = hash * 31 + (effectDefinition?.BonusDamageDiceBonus ?? 0);
                hash = hash * 31 + (effectDefinition?.DurationTu ?? 0);
                hash = hash * 31 + (effectDefinition?.SkipTurn == true ? 1 : 0);
                hash = hash * 31 + (effectDefinition?.LockCounterattack == true ? 1 : 0);
                hash = hash * 31 + (effectDefinition?.TickIntervalTu ?? 0);
                hash = hash * 31 + (effectDefinition?.HealToHpPercentFloor ?? 0);
                hash = hash * 31 + (effectDefinition?.HealMissingHpPercent ?? 0);
                hash = hash * 31 + (effectDefinition?.HealMaxHpPercent ?? 0);
                hash = hash * 31 + (effectDefinition?.HealWillpowerModifierCoefficient ?? 0);
                hash = hash * 31 + (effectDefinition?.HealFatalDeadOnly == true ? 1 : 0);
                hash = hash * 31 + (effectDefinition?.CleanseMaxStatusKinds ?? 0);
                hash = hash * 31 + (effectDefinition?.CleanseExactStatusIds == true ? 1 : 0);
                hash = hash * 31 + BuildStringNameListSignature(effectDefinition?.CleanseAllowedStatusIds);
                hash = hash * 31 + BuildStringNameListSignature(effectDefinition?.RequiredTargetCreatureTypeTags);
                hash = hash * 31 + (effectDefinition?.MaxAffectedTargets ?? 0);
                hash = hash * 31 + (effectDefinition?.ExcludeSource == true ? 1 : 0);
                hash = hash * 31 + ProgressionDataUtils.to_string_name(
                    effectDefinition?.TargetOrder ?? ""
                ).GetHashCode();
                hash = hash * 31 + (effectDefinition?.DiceCount ?? 0);
                hash = hash * 31 + (effectDefinition?.DiceSides ?? 0);
                hash = hash * 31 + (effectDefinition?.DiceBonus ?? 0);
                hash = hash * 31 + (effectDefinition?.DamageRatioPercent ?? 0);
                hash = hash * 31 + (effectDefinition?.HeightDelta ?? 0);
                hash = hash * 31 + (effectDefinition?.SaveDc ?? 0);
                hash = hash * 31 + (effectDefinition?.SaveDcLevel11 ?? 0);
                hash = hash * 31 + (effectDefinition?.SaveDcLevel17 ?? 0);
                hash = hash * 31 + (effectDefinition?.SaveDcMode.GetHashCode() ?? 0);
                hash = hash * 31 + (effectDefinition?.SaveDcBonus ?? 0);
                hash = hash * 31 + (effectDefinition?.SavePartialOnSuccess == true ? 1 : 0);
                hash = hash * 31 + BuildStringNameListSignature(effectDefinition?.EffectTags);
                hash = hash * 31 + BuildWeightedStatusOutcomeSignature(
                    effectDefinition?.SaveFailureStatusOutcomes
                );
            }
            return hash * 31 + count;
        }
    }

    private static int BuildUnitEffectSignature(BattleUnitState unitState)
    {
        if (unitState == null)
        {
            return 0;
        }
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + ProgressionDataUtils.to_string_name(unitState.unit_id).GetHashCode();
            hash = hash * 31 + unitState.GetAnchorCoord().GetHashCode();
            hash = hash * 31 + (int)unitState.Facing;
            hash = hash * 31 + unitState.CharacterLevel;
            hash = hash * 31 + unitState.GetCurrentHp();
            hash = hash * 31 + unitState.GetShieldStateTyped().CurrentHp;
            hash = hash * 31 + unitState.GetCurrentStamina();
            hash = hash * 31 + unitState.GetCurrentMp();
            foreach (StringName statusId in unitState.GetSortedStatusEffectIdsTyped())
            {
                BattleStatusEffectState status = unitState.GetStatusEffect(statusId);
                hash = hash * 31 + ProgressionDataUtils.to_string_name(statusId).GetHashCode();
                hash = hash * 31 + (status?.power ?? 0);
                hash = hash * 31 + (status?.incoming_attack_roll_disadvantage == true ? 1 : 0);
                hash = hash * 31 + (status?.lock_facing == true ? 1 : 0);
                hash = hash * 31 + (status?.skip_turn == true ? 1 : 0);
                hash = hash * 31 + (status?.duration ?? 0);
                hash = hash * 31 + (status?.stacks ?? 0);
                hash = hash * 31 + (status?.range_bonus ?? 0);
                hash = hash * 31 + (status?.death_prevention_priority ?? 0);
                hash = hash * 31 + (status?.save_bonus ?? 0);
                hash = hash * 31 + (status?.control_save_bonus ?? 0);
                foreach (
                    BattleStatusSourceContributionState contribution
                    in status?.GetSourceContributionsTyped()
                        ?? Array.Empty<BattleStatusSourceContributionState>()
                )
                {
                    hash = hash * 31 + contribution.Identity.StableKey.GetHashCode();
                    hash = hash * 31 + contribution.Power;
                    hash = hash * 31 + contribution.Stacks;
                    hash = hash * 31 + contribution.DurationTu;
                    hash = hash * 31 + contribution.TickIntervalTu;
                    hash = hash * 31 + contribution.NextTickAtTu;
                }
                hash = hash * 31 + BuildStringNameListSignature(status?.save_advantage_tags);
                hash = hash * 31 + BuildStringNameListSignature(status?.save_disadvantage_tags);
                hash = hash * 31 + BuildStringNameListSignature(status?.save_immunity_tags);
            }
            BattleUnitSaveModifierReadView saveModifiers =
                unitState.GetSaveModifiersReadViewTyped();
            hash = hash * 31 + BuildStringNameArraySignature(
                saveModifiers.AdvantageTags
            );
            hash = hash * 31 + BuildStringNameArraySignature(
                saveModifiers.DisadvantageTags
            );
            hash = hash * 31 + BuildStringNameArraySignature(
                saveModifiers.ImmunityTags
            );
            return hash;
        }
    }

    private static int BuildEquipmentSpellCastSignature(BattleEquipmentSpellCast cast)
    {
        if (cast == null)
            return 0;
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + cast.SkillId.GetHashCode();
            hash = hash * 31 + (cast.IsSpell ? 1 : 0);
            hash = hash * 31 + (cast.IsDirectSpell ? 1 : 0);
            hash = hash * 31 + cast.OptionalModifierId.GetHashCode();
            hash = hash * 31 + cast.PreparedModifierId.GetHashCode();
            hash = hash * 31 + cast.PreparedBaseMpCost;
            hash = hash * 31 + BuildStringNameArraySignature(cast.DirectTags);
            hash = hash * 31 + BuildStringNameArraySignature(cast.ReadySources);
            hash = hash * 31 + BuildStringNameArraySignature(cast.BonusTargets);
            foreach (BattleEquipmentSpellSource source in cast.Sources)
            {
                EquipmentSpellModifierDefinition modifier = source.Modifier;
                hash = hash * 31 + source.BindingId.GetHashCode();
                hash = hash * 31 + source.InstanceId.GetHashCode();
                hash = hash * 31 + source.EffectiveInstanceKey.GetHashCode();
                hash = hash * 31 + (modifier?.ModifierId.GetHashCode() ?? 0);
                hash = hash * 31 + (modifier?.DamageTag.GetHashCode() ?? 0);
                hash = hash * 31 + (modifier?.DamagePercentBonus ?? 0);
                hash = hash * 31 + (modifier?.MainDamageFlatBonus ?? 0);
                hash = hash * 31 + (modifier?.MainDamageDiceCount ?? 0);
                hash = hash * 31 + (modifier?.MainDamageDiceSides ?? 0);
                hash = hash * 31 + (modifier?.FollowupDamageDiceCount ?? 0);
                hash = hash * 31 + (modifier?.FollowupDamageDiceSides ?? 0);
                hash = hash * 31 + (modifier?.OptionalDamageDiceCount ?? 0);
                hash = hash * 31 + (modifier?.OptionalDamageDiceSides ?? 0);
                hash = hash * 31 + (modifier?.IgnoreHalfResistance == true ? 1 : 0);
                hash = hash * 31 + (modifier?.PreparedMpCostReductionPercent ?? 0);
            }
            return hash;
        }
    }

    private static int BuildStringNameArraySignature(IEnumerable<StringName> values)
    {
        unchecked
        {
            int hash = 17;
            if (values == null)
            {
                return hash;
            }
            foreach (StringName value in values)
            {
                hash = hash * 31 + ProgressionDataUtils.to_string_name(value).GetHashCode();
            }
            return hash;
        }
    }

    private static int BuildStringNameArraySignature(
        BattleSaveModifierTagReadView values
    )
    {
        unchecked
        {
            int hash = 17;
            List<StringName>.Enumerator enumerator =
                values.GetEnumerator();
            while (enumerator.MoveNext())
                hash = hash * 31 + enumerator.Current.GetHashCode();
            return hash;
        }
    }

    private static int BuildStringNameListSignature(IReadOnlyList<StringName> values)
    {
        unchecked
        {
            int hash = 17;
            if (values == null)
            {
                return hash;
            }
            foreach (StringName value in values)
            {
                hash = hash * 31 + ProgressionDataUtils.to_string_name(value).GetHashCode();
            }
            return hash;
        }
    }

    private static int BuildWeightedStatusOutcomeSignature(
        IReadOnlyList<CombatWeightedStatusOutcomeDefinition> outcomes
    )
    {
        unchecked
        {
            int hash = 17;
            foreach (
                CombatWeightedStatusOutcomeDefinition outcome in
                    outcomes ?? Array.Empty<CombatWeightedStatusOutcomeDefinition>()
            )
            {
                CombatEffectDefinition status = outcome?.StatusEffect;
                hash = hash * 31 + ProgressionDataUtils.to_string_name(
                    outcome?.OutcomeId ?? ""
                ).GetHashCode();
                hash = hash * 31 + (outcome?.Weight ?? 0);
                hash = hash * 31 + ProgressionDataUtils.to_string_name(
                    status?.StatusId ?? ""
                ).GetHashCode();
                hash = hash * 31 + (status?.DurationTu ?? 0);
                hash = hash * 31 + (status?.Power ?? 0);
                hash = hash * 31 + (status?.AttackRollPenalty ?? 0);
                hash = hash * 31 + (status?.LockCounterattack == true ? 1 : 0);
                hash = hash * 31 + (status?.LockCrit == true ? 1 : 0);
            }
            return hash;
        }
    }

    private TargetEffectMetrics BuildTargetEffectMetricsImpl(
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        int hitCount = 1,
        BattleEquipmentDefenseUnitProjection defenseProjection = null
    )
    {
        var metrics = new TargetEffectMetrics();
        if (sourceUnit == null || targetUnit == null || hitCount <= 0)
        {
            return metrics;
        }
        if (defenseProjection?.SuppressedByDefense == true && defenseProjection.ResolvedAttackOccurrences == 0)
            return metrics;
        var damageEffects = new List<CombatEffectDefinition>();
        BattleDamagePreviewWorkingSet advanceWorkingSet = null;
        BattleDamagePreviewWorkingSet advanceMinimumSet = null;
        using var advanceFallback = _damageResolver == null
            && effectDefinitions?.Any(e => e?.EffectKind == BattleEffectKind.AdvanceStatusTicks) == true
                ? new BattleDamageResolver() : null;
        advanceFallback?.SetSkillDefinitions(context?.skill_definitions);
        BattleDamageResolver advanceResolver = _damageResolver ?? advanceFallback;
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? System.Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition == null
                || effectDefinition.EffectKind == BattleEffectKind.ChainDamage
                || !BattleDamageResolver.TargetStatusRequirementPasses(sourceUnit, targetUnit, effectDefinition)
            )
            {
                continue;
            }
            StringName targetFilter = ResolveEffectTargetFilter(skillDefinition, effectDefinition);
            if (
                !IsUnitValidForEffect(
                    sourceUnit,
                    targetUnit,
                    targetFilter,
                    effectDefinition
                )
            )
            {
                continue;
            }
            BattleEffectKind effectKind = effectDefinition.EffectKind;
            if (effectKind == BattleEffectKind.AdvanceStatusTicks && advanceResolver != null)
            {
                advanceWorkingSet ??= BattleDamagePreviewWorkingSet.CreateDetached(sourceUnit, targetUnit, ContextState(context));
                advanceMinimumSet ??= BattleDamagePreviewWorkingSet.CreateDetached(sourceUnit, targetUnit, ContextState(context));
                for (int hit = 0; hit < hitCount; hit++)
                {
                    var advance = advanceResolver.PreviewStatusTickAdvanceOnWorkingSetTyped(advanceWorkingSet, effectDefinition);
                    metrics.IsEmpty &= advance.TickCount == 0;
                    metrics.Damage += advance.HpDamage;
                    metrics.PostSaveDamage += advance.IncomingDamage;
                    metrics.RetimedDamage += advance.HpDamage;
                    metrics.ShieldAbsorbed +=
                        advance.ShieldAbsorbed + advance.TemporaryHpAbsorbed;
                    var minimum = advanceResolver.PreviewStatusTickAdvanceOnWorkingSetTyped(
                        advanceMinimumSet, effectDefinition, BattleStatusTickAdvancePreviewMode.Minimum);
                    metrics.StableLethal |= minimum.TargetDefeated && minimum.HpDamage > 0;
                    metrics.HasTypedLethalPreview = true;
                    metrics.LethalProbabilityBasisPoints = metrics.StableLethal ? 10000 : 0;
                }
            }
            else if (effectKind == BattleEffectKind.Damage)
            {
                metrics.IsEmpty = false;
                damageEffects.Add(effectDefinition);
                StringName failureStatusId = ProgressionDataUtils.to_string_name(
                    effectDefinition.SaveFailureStatusId
                );
                if (
                    failureStatusId != ""
                    && BattleStatusSemanticTable.UsesSourceDefinitionStacking(
                        failureStatusId
                    )
                    && BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                        sourceUnit,
                        targetUnit,
                        effectDefinition,
                        BuildAiSaveContext(
                            ContextState(context),
                            ResolveSkillId(skillDefinition),
                            sourceUnit
                        )
                    ).FailureProbabilityBasisPoints > 0
                    && WouldAddSourceScopedStatusContribution(
                        skillDefinition,
                        sourceUnit,
                        targetUnit,
                        effectDefinition,
                        failureStatusId
                    )
                )
                {
                    metrics.HarmfulStatusCount += 1;
                }
            }
            else if (effectKind == BattleEffectKind.Execute)
            {
                TargetEffectMetrics executeMetrics = EstimateExecuteForTargetResult(
                    skillDefinition,
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    hitCount,
                    ContextState(context)
                );
                if (!executeMetrics.IsEmpty)
                {
                    return executeMetrics;
                }
            }
            else if (effectKind == BattleEffectKind.GradedSaveExecute)
            {
                TargetEffectMetrics executeMetrics = EstimateGradedSaveExecuteForTargetResult(
                    skillDefinition,
                    sourceUnit,
                    targetUnit,
                    effectDefinition,
                    hitCount,
                    ContextState(context)
                );
                if (!executeMetrics.IsEmpty)
                {
                    return executeMetrics;
                }
            }
            else if (effectKind == BattleEffectKind.Heal)
            {
                metrics.IsEmpty = false;
                metrics.Healing += BattleHealingRules.ResolveEffectiveDirectHealing(sourceUnit, targetUnit,
                    EstimateRecoveryAmount(effectDefinition, sourceUnit, targetUnit)) * hitCount;
            }
            else if (effectKind == BattleEffectKind.HealFatal && effectDefinition.HealFatalDeadOnly)
            {
                if (BattleRevivalRules.CanRevive(ContextState(context), targetUnit))
                {
                    metrics.IsEmpty = false;
                    metrics.Healing += 1;
                }
            }
            else if (effectKind == BattleEffectKind.CleanseHarmful)
            {
                int cleansed = BattleHealingRules.SelectCleanseStatuses(targetUnit, effectDefinition).Count;
                metrics.IsEmpty &= cleansed == 0;
                metrics.BeneficialControlCount += cleansed;
            }
            else if (
                effectKind == BattleEffectKind.Status
                || effectKind == BattleEffectKind.ApplyStatus
            )
            {
                if (effectDefinition.LockFacing
                    || effectDefinition.HealMultiplierPercent < 100
                    || effectDefinition.MitigationTier == new StringName("double"))
                {
                    metrics.IsEmpty = false;
                    continue;
                }
                if (skillDefinition?.CombatProfile?.SpellReaction != null)
                {
                    continue;
                }
                StringName statusId = ProgressionDataUtils.to_string_name(
                    effectDefinition.StatusId
                );
                if (effectDefinition.IncomingAttackRollDisadvantage || IsDedicatedThreatMitigationStatus(statusId))
                {
                    continue;
                }
                if (IsTauntProtectionStatus(statusId))
                {
                    continue;
                }
                if (BattleStatusSemanticTable.UsesSourceDefinitionStacking(statusId))
                {
                    if (
                        !WouldAddSourceScopedStatusContribution(
                            skillDefinition,
                            sourceUnit,
                            targetUnit,
                            effectDefinition,
                            statusId
                        )
                    )
                    {
                        continue;
                    }
                    metrics.IsEmpty = false;
                    if (IsBeneficialEffectFilter(targetFilter))
                        metrics.BeneficialStatusCount += 1;
                    else
                        metrics.HarmfulStatusCount += 1;
                    continue;
                }
                if (IsBeneficialEffectFilter(targetFilter))
                {
                    if (BattleStatusSemanticTable.IsHarmfulStatus(statusId))
                    {
                        continue;
                    }
                    metrics.IsEmpty = false;
                    metrics.BeneficialControlCount += hitCount;
                }
                else
                {
                    int marginalControlBasisPoints =
                        EstimateAggregateRefreshStatusMarginalControlBasisPoints(
                            sourceUnit,
                            targetUnit,
                            effectDefinition,
                            statusId
                        );
                    BattleSaveProbabilityResult saveProbability =
                        BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                            sourceUnit,
                            targetUnit,
                            effectDefinition,
                            BuildAiSaveContext(
                                ContextState(context),
                                ResolveSkillId(skillDefinition),
                                sourceUnit
                            )
                        );
                    if (saveProbability.HasSave)
                    {
                        marginalControlBasisPoints = (int)Math.Clamp(
                            (long)marginalControlBasisPoints
                                * Math.Clamp(
                                    saveProbability.FailureProbabilityBasisPoints,
                                    0,
                                    10000
                                )
                                / 10000L,
                            0L,
                            10000L
                        );
                    }
                    if (marginalControlBasisPoints <= 0)
                    {
                        continue;
                    }
                    metrics.IsEmpty = false;
                    if (marginalControlBasisPoints >= 10000)
                    {
                        metrics.HarmfulControlCount += hitCount;
                    }
                    else
                    {
                        metrics.HarmfulControlProbabilityBasisPoints = (int)Math.Clamp(
                            (long)metrics.HarmfulControlProbabilityBasisPoints
                                + (long)marginalControlBasisPoints * hitCount,
                            0L,
                            int.MaxValue
                        );
                    }
                }
            }
            else if (effectKind == BattleEffectKind.ForcedMove)
            {
                if (
                    BattleKnockbackDistanceRules.ResolveEffectiveDistance(
                        sourceUnit,
                        targetUnit,
                        effectDefinition.ForcedMoveModeKind,
                        effectDefinition.ForcedMoveDistance
                    ) <= 0
                )
                {
                    continue;
                }
                if (IsBeneficialEffectFilter(targetFilter))
                {
                    metrics.IsEmpty = false;
                    metrics.BeneficialControlCount += hitCount;
                }
                else
                {
                    metrics.IsEmpty = false;
                    metrics.HarmfulControlCount += hitCount;
                }
            }
            else if (
                effectKind == BattleEffectKind.LayeredBarrier
            )
            {
                BattleAiLayeredBarrierProjection projection =
                    BattleAiLayeredBarrierProjection.Build(
                        context,
                        sourceUnit,
                        targetUnit,
                        effectDefinition
                    );
                if (projection.utility_control_count > 0)
                {
                    metrics.IsEmpty = false;
                    metrics.BeneficialControlCount +=
                        projection.utility_control_count * hitCount;
                }
            }
            else if (effectKind == BattleEffectKind.Shield)
            {
                metrics.IsEmpty = false;
                BattleShieldValueRange range = BattleShieldPreviewRules.BuildValueRange(
                    sourceUnit,
                    skillDefinition,
                    effectDefinition
                );
                metrics.ShieldGainBasisPoints +=
                    BattleShieldPreviewRules.EstimateExpectedNetGainBasisPoints(
                        targetUnit,
                        range
                    );
            }
            else if (effectKind == BattleEffectKind.EquipmentDurabilityDamage)
            {
                BattleEquipmentDurabilityPreviewData durabilityPreview =
                    new BattleEquipmentDurabilityResolver().BuildPreview(
                        sourceUnit,
                        targetUnit,
                        effectDefinition,
                        skillDefinition?.SkillId ?? "",
                        context?.item_definitions
                    );
                if (durabilityPreview?.HasMatchingEquipment == true)
                {
                    metrics.IsEmpty = false;
                    metrics.EquipmentDurabilityLossBasisPoints +=
                        durabilityPreview.ExpectedDurabilityLossBasisPoints * hitCount;
                    metrics.EquipmentDestructionProbabilityBasisPoints = Math.Max(
                        metrics.EquipmentDestructionProbabilityBasisPoints,
                        durabilityPreview.DestructionProbabilityBasisPoints
                    );
                }
            }
            else if (
                effectKind == BattleEffectKind.StaminaRestore
                || effectKind == BattleEffectKind.BodySizeCategoryOverride
            )
            {
                metrics.IsEmpty = false;
                metrics.BeneficialControlCount += hitCount;
            }
            else if (
                effectKind == BattleEffectKind.Terrain
                || effectKind == BattleEffectKind.TerrainEffect
            )
            {
                if (!IsMarginalTerrainField(effectDefinition))
                {
                    metrics.IsEmpty = false;
                    metrics.TerrainEffectCount += hitCount;
                }
            }
            else if (
                effectKind == BattleEffectKind.Height
                || effectKind == BattleEffectKind.HeightDelta
            )
            {
                metrics.IsEmpty = false;
                metrics.HeightDelta += Math.Abs(effectDefinition.HeightDelta) * hitCount;
            }
        }
        if (damageEffects.Count > 0)
        {
            DamageEstimateResult estimateResult = defenseProjection == null
                ? EstimateDamageForTargetResult(
                    sourceUnit,
                    RepeatEffectDefinitions(damageEffects, hitCount),
                    targetUnit,
                    ResolveSkillId(skillDefinition),
                    ContextState(context)
                )
                : BuildEquipmentDefenseDirectDamageEstimate(defenseProjection);
            metrics.EquipmentMeleeSourceAfter = estimateResult.EquipmentMeleeSourceAfter;
            metrics.HarmfulControlProbabilityBasisPoints += estimateResult.EquipmentHarmfulStatusProbabilityBasisPoints;
            metrics.Healing += estimateResult.EquipmentRecoveryHealing;
            int damage = estimateResult.Damage;
            metrics.Damage += damage;
            metrics.PostSaveDamage += estimateResult.PostSaveDamage;
            metrics.ShieldAbsorbed +=
                estimateResult.ShieldAbsorbed + estimateResult.TemporaryHpAbsorbed;
            metrics.StableLethal = metrics.StableLethal || estimateResult.StableLethal;
            metrics.LethalProbabilityBasisPoints = Math.Max(
                metrics.LethalProbabilityBasisPoints,
                estimateResult.LethalProbabilityBasisPoints
            );
            metrics.HasTypedLethalPreview =
                metrics.HasTypedLethalPreview || estimateResult.HasTypedLethalPreview;
            metrics.SaveEstimates.AddRange(ScaleSaveEstimates(estimateResult.SaveEstimates, 1));
            metrics.DamageEstimates = CloneDamageEstimates(estimateResult.DamageEstimates);
            foreach (CombatEffectDefinition damageEffect in damageEffects)
            {
                if ((damageEffect.SkipTurn || damageEffect.LockCounterattack) && damageEffect.SaveFailureStatusId != ""
                    && !metrics.StableLethal
                    && BattleStatusApplicationRules.CanApply(targetUnit, damageEffect, damageEffect.SaveFailureStatusId)
                    && (!damageEffect.SkipTurn || ResolveThreatReadyInTu(ContextState(context), targetUnit) < damageEffect.DurationTu))
                {
                    int marginal = EstimateAggregateRefreshStatusMarginalControlBasisPoints(
                        sourceUnit, targetUnit, damageEffect, damageEffect.SaveFailureStatusId);
                    // Another full-duration turn lock already supplies the same protection.
                    if (damageEffect.SkipTurn && targetUnit.GetStatusEffectsTyped().Any(s => s.skip_turn && s.stacks > 0
                        && (s.duration < 0 || s.duration >= damageEffect.DurationTu))) marginal = 0;
                    var probability = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                        sourceUnit,
                        targetUnit,
                        damageEffect,
                        BuildAiSaveContext(
                            ContextState(context),
                            ResolveSkillId(skillDefinition),
                            sourceUnit
                        )
                    );
                    if (probability.HasSave)
                        metrics.HarmfulControlProbabilityBasisPoints = (int)Math.Clamp(
                            (long)metrics.HarmfulControlProbabilityBasisPoints
                                + (long)marginal * probability.FailureProbabilityBasisPoints / 10000, 0, int.MaxValue);
                }
                if ((damageEffect?.SaveFailureStatusOutcomes?.Count ?? 0) == 0)
                    continue;
                BattleSaveProbabilityResult controlProbability =
                    BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                        sourceUnit,
                        targetUnit,
                        damageEffect,
                        BuildAiSaveContext(
                            ContextState(context),
                            ResolveSkillId(skillDefinition),
                            sourceUnit
                        )
                    );
                if (!controlProbability.HasSave)
                    continue;
                metrics.HarmfulControlProbabilityBasisPoints = (int)Math.Clamp(
                    (long)metrics.HarmfulControlProbabilityBasisPoints
                        + (long)Math.Clamp(
                            controlProbability.FailureProbabilityBasisPoints,
                            0,
                            10000
                        ) * hitCount,
                    0L,
                    int.MaxValue
                );
            }
        }
        return metrics;
    }

    private static int EstimateAggregateRefreshStatusMarginalControlBasisPoints(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName statusId
    )
    {
        if (targetUnit == null || effectDefinition == null || statusId == "")
        {
            return 0;
        }
        BattleStatusEffectState existingStatus = targetUnit.GetStatusEffect(statusId);
        if (existingStatus == null)
        {
            return 10000;
        }
        BattleStatusSemantic semantic = BattleStatusSemanticTable.GetSemantic(statusId);
        if (
            !semantic.Defined
            || semantic.StackingScope != BattleStatusStackingScope.Aggregate
            || semantic.StackMode != BattleStatusSemanticTable.STACK_REFRESH
        )
        {
            return 10000;
        }
        BattleStatusEffectState mergedStatus = BattleStatusSemanticTable.MergeStatus(
            effectDefinition,
            sourceUnit?.unit_id ?? new StringName(""),
            existingStatus,
            statusId,
            progressionEligibility: sourceUnit?.CurrentSkillProgressionEligibility ?? SkillProgressionEligibility.Eligible
        );
        if (mergedStatus == null)
        {
            return 0;
        }
        if (
            mergedStatus.power > existingStatus.power
            || mergedStatus.stacks > existingStatus.stacks
            || (mergedStatus.lock_counterattack && !existingStatus.lock_counterattack)
        )
        {
            return 10000;
        }
        int incomingDurationTu = Math.Max(effectDefinition.DurationTu, 0);
        int existingDurationTu = existingStatus.duration;
        int mergedDurationTu = mergedStatus.duration;
        if (
            incomingDurationTu <= 0
            || existingDurationTu < 0
            || mergedDurationTu <= existingDurationTu
        )
        {
            return 0;
        }
        int extensionTu = mergedDurationTu - Math.Max(existingDurationTu, 0);
        return (int)Math.Clamp(
            (long)extensionTu * 10000L / incomingDurationTu,
            0L,
            10000L
        );
    }

    private static bool WouldAddSourceScopedStatusContribution(
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName statusId
    )
    {
        if (
            sourceUnit == null
            || targetUnit == null
            || effectDefinition == null
            || !BattleStatusSemanticTable.UsesSourceDefinitionStacking(statusId)
        )
        {
            return false;
        }
        StringName skillId = ProgressionDataUtils.to_string_name(
            skillDefinition?.SkillId ?? ""
        );
        BattleStatusSourceIdentity sourceIdentity = skillId != ""
            ? BattleStatusSourceIdentity.Skill(sourceUnit.unit_id, skillId)
            : BattleStatusSourceIdentity.RuntimeEffect(sourceUnit.unit_id, statusId);
        BattleStatusEffectState existingStatus = targetUnit.GetStatusEffect(statusId);
        BattleStatusSourceContributionState before =
            existingStatus?.GetSourceContributionTyped(sourceIdentity);
        BattleStatusEffectState mergedStatus = BattleStatusSemanticTable.MergeStatus(
            effectDefinition,
            sourceUnit.unit_id,
            existingStatus,
            statusId,
            sourceIdentity,
            sourceUnit.CurrentSkillProgressionEligibility
        );
        BattleStatusSourceContributionState after =
            mergedStatus?.GetSourceContributionTyped(sourceIdentity);
        if (after == null)
            return false;
        return before == null
            || after.Stacks > before.Stacks
            || after.Power > before.Power
            || after.DurationTu > before.DurationTu
            || after.TickIntervalTu != before.TickIntervalTu;
    }

    private static int CountHostileSpellReactionThreats(
        IBattleAiScoreContext context,
        BattleUnitState sourceUnit,
        CombatSpellReactionDefinition reaction
    )
    {
        BattleState state = ContextState(context);
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            ContextSkillDefinitions(context);
        if (state == null || sourceUnit == null || reaction == null)
            return 0;
        int reactionRange = Math.Max(BattleRangeService.GetWeaponAttackRange(sourceUnit), 0);
        int count = 0;
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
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

    private TargetEffectMetrics EstimateExecuteForTargetResult(
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        int hitCount,
        BattleState battleState
    )
    {
        var empty = new TargetEffectMetrics { IsEmpty = true, IsExecute = true };
        if (
            skillDefinition == null
            || sourceUnit == null
            || targetUnit == null
            || effectDefinition == null
        )
        {
            return empty;
        }
        StringName skillId = ResolveSkillId(skillDefinition);
        BattleExecutionRuleParams parameters = BattleExecutionRuleParams.FromEffect(
            effectDefinition,
            skillId
        );
        BattleExecutePlan plan = BattleExecutionRules.BuildExecutePlan(
            sourceUnit,
            targetUnit,
            parameters
        );
        if (!plan.CanExecute)
        {
            return empty;
        }

        DamageSaveEstimate saveEstimate = BuildDamageSaveEstimate(
            sourceUnit,
            targetUnit,
            effectDefinition,
            plan.FatalDamage,
            skillId,
            battleState
        );
        int saveFailureBps = saveEstimate?.HasSave == true
            ? Mathf.Clamp(saveEstimate.SaveFailureProbabilityBasisPoints, 0, 10000)
            : 10000;
        int protectionPenaltyBps = EstimateDeathProtectionPenaltyBasisPoints(targetUnit);
        int killBps = Mathf.Clamp(saveFailureBps - protectionPenaltyBps, 0, 10000);
        int expectedDamage = plan.FatalDamage * saveFailureBps / 10000;
        int scaledHitCount = Math.Max(hitCount, 1);
        var saveEstimates = new List<DamageSaveEstimate>();
        if (saveEstimate != null)
        {
            saveEstimates.Add(saveEstimate.Scaled(scaledHitCount));
        }

        return new TargetEffectMetrics
        {
            IsEmpty = false,
            IsExecute = true,
            Damage = expectedDamage * scaledHitCount,
            PostSaveDamage = expectedDamage * scaledHitCount,
            StableLethal = killBps >= 10000,
            KillProbabilityBasisPoints = killBps,
            SoulFractureApplied = plan.SoulFractureParams.HasValue,
            HarmfulControlCount = plan.SoulFractureParams.HasValue ? 1 : 0,
            SaveEstimates = saveEstimates,
            DamageEstimates = new List<DamageEstimateBreakdown>
            {
                new()
                {
                    HpDamage = expectedDamage * scaledHitCount,
                    Damage = expectedDamage * scaledHitCount,
                    PostSaveDamage = expectedDamage * scaledHitCount,
                    IncomingBudgetDamage = expectedDamage * scaledHitCount,
                    ShieldAbsorbed = 0,
                    StableLethal = killBps >= 10000,
                    LethalProbabilityBasisPoints = killBps,
                    SaveEstimates = saveEstimates,
                },
            },
        };
    }

    private TargetEffectMetrics EstimateGradedSaveExecuteForTargetResult(
        SkillDefinition skillDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        int hitCount,
        BattleState battleState
    )
    {
        var empty = new TargetEffectMetrics { IsEmpty = true, IsExecute = true };
        if (
            skillDefinition == null
            || sourceUnit == null
            || targetUnit == null
            || effectDefinition == null
        )
        {
            return empty;
        }
        if (
            !PhantasmalKillExecutionRules.TryReadPhantasmalKillProfile(
                effectDefinition,
                out PhantasmalKillExecutionProfile profile,
                out _
            )
        )
        {
            return empty;
        }

        StringName skillId = ResolveSkillId(skillDefinition);
        BattleSaveContext saveContext = BuildAiSaveContext(battleState, skillId, sourceUnit);
        BattleGradedSaveGradeDistribution distribution =
            PhantasmalKillExecutionRules.EstimateGradeDistribution(
                sourceUnit,
                targetUnit,
                effectDefinition,
                saveContext
            );
        if (distribution.ImmuneBasisPoints >= 10000)
        {
            return empty;
        }

        int scaledHitCount = Math.Max(hitCount, 1);
        int failureDamage = PhantasmalKillExecutionRules.EstimateAverageDiceDamage(
            profile.FailureDamageDiceCount,
            profile.FailureDamageDiceSides
        );
        int criticalFailureDamage = PhantasmalKillExecutionRules.EstimateAverageDiceDamage(
            profile.CriticalFailureDamageDiceCount,
            profile.CriticalFailureDamageDiceSides
        );
        int expectedDamage = RoundToInt(
            (
                failureDamage * (double)distribution.FailureBasisPoints
                + criticalFailureDamage * (double)distribution.CriticalFailureBasisPoints
            ) / 10000.0
        );
        int targetMaxHp = GetUnitMaxHp(targetUnit);
        int failureExecuteThreshold =
            PhantasmalKillExecutionRules.ResolveFailureExecuteThreshold(profile, targetMaxHp);
        int criticalFailureExecuteThreshold =
            PhantasmalKillExecutionRules.ResolveCriticalFailureExecuteThreshold(
                profile,
                targetMaxHp
            );
        int killBasisPoints = 0;
        if (targetUnit.GetCurrentHp() <= failureExecuteThreshold)
        {
            killBasisPoints += distribution.FailureBasisPoints;
        }
        if (targetUnit.GetCurrentHp() <= criticalFailureExecuteThreshold)
        {
            killBasisPoints += distribution.CriticalFailureBasisPoints;
        }
        killBasisPoints = Mathf.Clamp(killBasisPoints, 0, 10000);

        int controlCount = RoundToInt(
            (
                distribution.SuccessBasisPoints
                + 2.0 * distribution.FailureBasisPoints
                + 2.0 * distribution.CriticalFailureBasisPoints
            ) / 10000.0
        );
        DamageSaveEstimate saveEstimate = BuildGradedSaveExecuteEstimate(
            sourceUnit,
            targetUnit,
            effectDefinition,
            skillId,
            failureDamage,
            criticalFailureDamage,
            expectedDamage,
            distribution,
            battleState
        );
        var saveEstimates = new List<DamageSaveEstimate>();
        if (saveEstimate != null)
        {
            saveEstimates.Add(saveEstimate.Scaled(scaledHitCount));
        }

        int scaledDamage = expectedDamage * scaledHitCount;
        return new TargetEffectMetrics
        {
            IsEmpty = false,
            IsExecute = true,
            Damage = scaledDamage,
            PostSaveDamage = scaledDamage,
            StableLethal = killBasisPoints >= 10000,
            KillProbabilityBasisPoints = killBasisPoints,
            HarmfulControlCount = controlCount * scaledHitCount,
            SaveEstimates = saveEstimates,
            DamageEstimates = new List<DamageEstimateBreakdown>
            {
                new()
                {
                    HpDamage = scaledDamage,
                    Damage = scaledDamage,
                    PostSaveDamage = scaledDamage,
                    IncomingBudgetDamage = scaledDamage,
                    ShieldAbsorbed = 0,
                    StableLethal = killBasisPoints >= 10000,
                    LethalProbabilityBasisPoints = killBasisPoints,
                    SaveEstimates = CloneSaveEstimates(saveEstimates),
                },
            },
        };
    }

    private DamageSaveEstimate BuildGradedSaveExecuteEstimate(
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit,
        CombatEffectDefinition effectDefinition,
        StringName skillId,
        int failureDamage,
        int criticalFailureDamage,
        int expectedDamage,
        BattleGradedSaveGradeDistribution distribution,
        BattleState battleState
    )
    {
        BattleSaveProbabilityResult probability =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                sourceUnit,
                targetUnit,
                effectDefinition,
                BuildAiSaveContext(battleState, skillId, sourceUnit)
            );
        if (!probability.HasSave)
        {
            return null;
        }
        int successBps = Mathf.Clamp(
            distribution.CriticalSuccessBasisPoints + distribution.SuccessBasisPoints,
            0,
            10000
        );
        int failureBps = Mathf.Clamp(
            distribution.FailureBasisPoints + distribution.CriticalFailureBasisPoints,
            0,
            10000
        );
        return new DamageSaveEstimate
        {
            HasSave = true,
            DamageBeforeSave = Math.Max(criticalFailureDamage, failureDamage),
            DamageAfterSaveEstimate = Math.Max(expectedDamage, 0),
            DamageOnSaveFailure = Math.Max(failureDamage, 0),
            DamageOnSaveSuccess = 0,
            SavePartialOnSuccess = false,
            SaveSuccessProbabilityBasisPoints = successBps,
            SaveSuccessRatePercent = RoundToInt(successBps / 100.0),
            SaveFailureProbabilityBasisPoints = failureBps,
            Dc = probability.Dc,
            Ability = probability.Ability.ToString(),
            SaveTag = probability.SaveTag.ToString(),
            AdvantageState = probability.AdvantageState.ToString(),
            AbilityValue = probability.AbilityValue,
            AbilityModifier = probability.AbilityModifier,
            Bonus = probability.Bonus,
            Immune = probability.Immune,
            HitCount = 1,
        };
    }

    private static int EstimateDeathProtectionPenaltyBasisPoints(BattleUnitState targetUnit)
    {
        if (targetUnit == null)
        {
            return 0;
        }
        DeathResolutionContext executeContext =
            BattleDeathResolutionRules.PowerWordKillExecuteContext();
        foreach (StringName statusId in targetUnit.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = targetUnit.GetStatusEffect(statusId);
            int priority = Math.Max(status?.death_prevention_priority ?? 0, 0);
            if (
                priority > 0
                && BattleDeathResolutionRules.CanDeathPreventionBlock(executeContext, priority)
            )
            {
                return 10000;
            }
        }
        return 0;
    }

    private static int EstimateRecoveryAmount(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit,
        BattleUnitState targetUnit
    )
    {
        if (effectDefinition == null)
        {
            return 0;
        }
        if (effectDefinition.HealToHpPercentFloor > 0)
        {
            return BattleCombatEffectTargetRules.ResolveHealToHpPercentFloorAmount(
                targetUnit,
                effectDefinition.HealToHpPercentFloor
            );
        }
        if (effectDefinition.HealMissingHpPercent > 0)
        {
            return BattleCombatEffectTargetRules.ResolveHealMissingHpPercentAmount(
                targetUnit,
                effectDefinition.HealMissingHpPercent
            );
        }
        if (effectDefinition.HealMaxHpPercent > 0 || effectDefinition.HealWillpowerModifierCoefficient > 0)
            return BattleHealingRules.ResolveScaledHealing(sourceUnit, targetUnit, effectDefinition);
        if (HasAttributeScaledDiceConfig(effectDefinition))
        {
            int diceCount = Math.Max(effectDefinition.DiceCount, 1);
            int diceSides = EstimateAttributeScaledDiceSides(effectDefinition, sourceUnit);
            return Math.Max((int)Math.Round(diceCount * (diceSides + 1) / 2.0), 1);
        }
        int amount = Math.Max(effectDefinition.Power, 0);
        if (effectDefinition.DiceCount > 0 && effectDefinition.DiceSides > 0)
        {
            amount += (int)Math.Round(
                Math.Max(effectDefinition.DiceCount, 0)
                    * (Math.Max(effectDefinition.DiceSides, 0) + 1)
                    / 2.0
            );
        }
        return Math.Max(amount, 1);
    }

    private static bool HasAttributeScaledDiceConfig(CombatEffectDefinition effectDefinition)
    {
        return effectDefinition != null
            && effectDefinition.DiceCount > 0
            && effectDefinition.DiceSidesBase > 0;
    }

    private static int EstimateAttributeScaledDiceSides(
        CombatEffectDefinition effectDefinition,
        BattleUnitState sourceUnit
    )
    {
        int conMod = GetBaseAttributeModifier(sourceUnit, UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution));
        int willMod = GetBaseAttributeModifier(sourceUnit, UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower));
        int baseSides = Math.Max(effectDefinition?.DiceSidesBase ?? 0, 0);
        int conModSides = Math.Max(effectDefinition?.DiceSidesPerConstitutionMod ?? 0, 0);
        int willModSides = Math.Max(effectDefinition?.DiceSidesPerWillpowerMod ?? 0, 0);
        long diceSidesRaw =
            (long)baseSides + (long)conMod * conModSides + (long)willMod * willModSides;
        return (int)Math.Clamp(diceSidesRaw, 4L, int.MaxValue);
    }

    private static int GetBaseAttributeModifier(BattleUnitState unitState, StringName attributeId)
    {
        if (unitState?.attribute_snapshot == null || attributeId == "")
        {
            return 0;
        }
        StringName modifierId = AttributeSnapshot.GetBaseAttributeModifierId(attributeId);
        return modifierId == "" ? 0 : unitState.attribute_snapshot.GetValue(modifierId);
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

    private static IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>>
        BuildAiEffectTargetPlan(
            BattleUnitState sourceUnit,
            SkillDefinition skillDefinition,
            IReadOnlyList<CombatEffectDefinition> effectDefinitions,
            IReadOnlyList<BattleUnitState> candidateUnits
        )
    {
        var plan = new Dictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null || plan.ContainsKey(effectDefinition))
            {
                continue;
            }
            StringName targetFilter = ResolveEffectTargetFilter(
                skillDefinition,
                effectDefinition
            );
            var eligibleUnits = new List<BattleUnitState>();
            foreach (BattleUnitState candidateUnit in candidateUnits ?? Array.Empty<BattleUnitState>())
            {
                if (
                    candidateUnit != null
                    && IsUnitValidForEffect(
                        sourceUnit,
                        candidateUnit,
                        targetFilter,
                        effectDefinition
                    )
                )
                {
                    eligibleUnits.Add(candidateUnit);
                }
            }
            plan[effectDefinition] = BattleCombatEffectTargetRules.SelectTargets(
                effectDefinition,
                sourceUnit,
                eligibleUnits
            );
        }
        return plan;
    }

    private static IReadOnlyList<CombatEffectDefinition> CollectAiEffectsForTarget(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>> plan,
        StringName targetUnitId
    )
    {
        var result = new List<CombatEffectDefinition>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition == null
                || plan == null
                || !plan.TryGetValue(effectDefinition, out IReadOnlyList<BattleUnitState> targets)
            )
            {
                continue;
            }
            foreach (BattleUnitState target in targets ?? Array.Empty<BattleUnitState>())
            {
                if (target?.unit_id == targetUnitId)
                {
                    result.Add(effectDefinition);
                    break;
                }
            }
        }
        return result;
    }

    private static IReadOnlyList<BattleUnitState> CollectAiPlannedTargets(
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        IReadOnlyDictionary<CombatEffectDefinition, IReadOnlyList<BattleUnitState>> plan
    )
    {
        var result = new List<BattleUnitState>();
        var seenIds = new HashSet<StringName>();
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition == null
                || plan == null
                || !plan.TryGetValue(effectDefinition, out IReadOnlyList<BattleUnitState> targets)
            )
            {
                continue;
            }
            foreach (BattleUnitState target in targets ?? Array.Empty<BattleUnitState>())
            {
                if (target != null && seenIds.Add(target.unit_id))
                {
                    result.Add(target);
                }
            }
        }
        return result;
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
        BattleState state = ContextState(context);
        BattleUnitState actor = ContextUnitState(context);
        BattleChainDamagePreviewData preview = scoreInput?.preview?.ChainDamagePreviewTyped;
        if (scoreInput == null || state == null || actor == null || preview == null)
            return;
        foreach (BattleChainDamagePreviewHopData hop in preview.NormalHops)
        {
            if (hop.Blocked)
                break;
            BattleUnitState target = GetUnit(state, hop.TargetUnitId);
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
