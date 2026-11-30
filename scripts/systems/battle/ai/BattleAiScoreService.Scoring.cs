using System;
using System.Collections.Generic;
using Godot;

public partial class BattleAiScoreService
{
    private sealed class DamageEstimateResult
    {
        public int EquipmentHarmfulStatusProbabilityBasisPoints;
        public int EquipmentRecoveryHealing;
        public BattleUnitState EquipmentMeleeSourceAfter;
        public int Damage;
        public int HpDamage;
        public int PostSaveDamage;
        public int IncomingBudgetDamage;
        public int ShieldAbsorbed;
        public int TemporaryHpAbsorbed;
        public bool ShieldBroken;
        public bool StableLethal;
        public int LethalProbabilityBasisPoints;
        public int FatalInterceptProbabilityBasisPoints;
        public int ExpectedSurvivalHp;
        public bool HasTypedLethalPreview;
        public List<DamageSaveEstimate> SaveEstimates = new();
        public List<DamageEstimateBreakdown> DamageEstimates = new();

        public DamageEstimateResult Clone()
        {
            return new DamageEstimateResult
            {
                EquipmentHarmfulStatusProbabilityBasisPoints = EquipmentHarmfulStatusProbabilityBasisPoints,
                EquipmentRecoveryHealing = EquipmentRecoveryHealing,
                Damage = Damage,
                HpDamage = HpDamage,
                PostSaveDamage = PostSaveDamage,
                IncomingBudgetDamage = IncomingBudgetDamage,
                ShieldAbsorbed = ShieldAbsorbed,
                TemporaryHpAbsorbed = TemporaryHpAbsorbed,
                ShieldBroken = ShieldBroken,
                StableLethal = StableLethal,
                LethalProbabilityBasisPoints = LethalProbabilityBasisPoints,
                FatalInterceptProbabilityBasisPoints =
                    FatalInterceptProbabilityBasisPoints,
                ExpectedSurvivalHp = ExpectedSurvivalHp,
                HasTypedLethalPreview = HasTypedLethalPreview,
                SaveEstimates = CloneSaveEstimates(SaveEstimates),
                DamageEstimates = CloneDamageEstimates(DamageEstimates),
            };
        }
    }

    public sealed class DamageSaveEstimate
    {
        public bool HasSave;
        public int DamageBeforeSave;
        public int DamageAfterSaveEstimate;
        public int DamageOnSaveFailure;
        public int DamageOnSaveSuccess;
        public bool SavePartialOnSuccess;
        public int SaveSuccessProbabilityBasisPoints;
        public int SaveSuccessRatePercent;
        public int SaveFailureProbabilityBasisPoints;
        public int Dc;
        public string Ability = "";
        public string SaveTag = "";
        public string AdvantageState = "";
        public int AbilityValue;
        public int AbilityModifier;
        public int Bonus;
        public bool Immune;
        public int HitCount = 1;

        public DamageSaveEstimate Clone()
        {
            return new DamageSaveEstimate
            {
                HasSave = HasSave,
                DamageBeforeSave = DamageBeforeSave,
                DamageAfterSaveEstimate = DamageAfterSaveEstimate,
                DamageOnSaveFailure = DamageOnSaveFailure,
                DamageOnSaveSuccess = DamageOnSaveSuccess,
                SavePartialOnSuccess = SavePartialOnSuccess,
                SaveSuccessProbabilityBasisPoints = SaveSuccessProbabilityBasisPoints,
                SaveSuccessRatePercent = SaveSuccessRatePercent,
                SaveFailureProbabilityBasisPoints = SaveFailureProbabilityBasisPoints,
                Dc = Dc,
                Ability = Ability,
                SaveTag = SaveTag,
                AdvantageState = AdvantageState,
                AbilityValue = AbilityValue,
                AbilityModifier = AbilityModifier,
                Bonus = Bonus,
                Immune = Immune,
                HitCount = HitCount,
            };
        }

        public DamageSaveEstimate Scaled(int hitCount)
        {
            int safeHitCount = Math.Max(hitCount, 1);
            DamageSaveEstimate scaled = Clone();
            scaled.HitCount = Math.Max(HitCount, 1) * safeHitCount;
            scaled.DamageBeforeSave *= safeHitCount;
            scaled.DamageAfterSaveEstimate *= safeHitCount;
            scaled.DamageOnSaveFailure *= safeHitCount;
            scaled.DamageOnSaveSuccess *= safeHitCount;
            return scaled;
        }

        internal Dictionary<string, object> ToTraceDictionary()
        {
            return new Dictionary<string, object>(System.StringComparer.Ordinal)
            {
                ["has_save"] = HasSave,
                ["damage_before_save"] = DamageBeforeSave,
                ["damage_after_save_estimate"] = DamageAfterSaveEstimate,
                ["damage_on_save_failure"] = DamageOnSaveFailure,
                ["damage_on_save_success"] = DamageOnSaveSuccess,
                ["save_partial_on_success"] = SavePartialOnSuccess,
                ["save_success_probability_basis_points"] = SaveSuccessProbabilityBasisPoints,
                ["save_success_rate_percent"] = SaveSuccessRatePercent,
                ["save_failure_probability_basis_points"] = SaveFailureProbabilityBasisPoints,
                ["dc"] = Dc,
                ["ability"] = Ability ?? "",
                ["save_tag"] = SaveTag ?? "",
                ["advantage_state"] = AdvantageState ?? "",
                ["ability_value"] = AbilityValue,
                ["ability_modifier"] = AbilityModifier,
                ["bonus"] = Bonus,
                ["immune"] = Immune,
                ["hit_count"] = Math.Max(HitCount, 1),
            };
        }

        public static DamageSaveEstimate FromPreviewSaveEstimate(
            BattleDamagePreviewSaveEstimate source
        )
        {
            if (source == null || !source.HasSave)
            {
                return null;
            }
            return new DamageSaveEstimate
            {
                HasSave = true,
                DamageBeforeSave = source.DamageBeforeSave,
                DamageAfterSaveEstimate = source.DamageAfterSaveEstimate,
                DamageOnSaveFailure = source.DamageOnSaveFailure,
                DamageOnSaveSuccess = source.DamageOnSaveSuccess,
                SavePartialOnSuccess = source.SavePartialOnSuccess,
                SaveSuccessProbabilityBasisPoints = source.SaveSuccessProbabilityBasisPoints,
                SaveSuccessRatePercent = source.SaveSuccessRatePercent,
                SaveFailureProbabilityBasisPoints = source.SaveFailureProbabilityBasisPoints,
                Dc = source.Dc,
                Ability = source.Ability,
                SaveTag = source.SaveTag,
                AdvantageState = source.AdvantageState,
                AbilityValue = source.AbilityValue,
                AbilityModifier = source.AbilityModifier,
                Bonus = source.Bonus,
                Immune = source.Immune,
                HitCount = 1,
            };
        }
    }

    public sealed class DamageEstimateBreakdown
    {
        public int PeriodicHealingDenied;
        public int HpDamage;
        public int Damage;
        public int PostSaveDamage;
        public int IncomingBudgetDamage;
        public int ShieldAbsorbed;
        public bool ShieldBroken;
        public bool StableLethal;
        public int LethalProbabilityBasisPoints;
        public List<DamageSaveEstimate> SaveEstimates = new();
        public List<object> DamageEvents = new();
        public List<object> Diagnostics = new();

        public DamageEstimateBreakdown Clone()
        {
            return new DamageEstimateBreakdown
            {
                PeriodicHealingDenied = PeriodicHealingDenied,
                HpDamage = HpDamage,
                Damage = Damage,
                PostSaveDamage = PostSaveDamage,
                IncomingBudgetDamage = IncomingBudgetDamage,
                ShieldAbsorbed = ShieldAbsorbed,
                ShieldBroken = ShieldBroken,
                StableLethal = StableLethal,
                LethalProbabilityBasisPoints = LethalProbabilityBasisPoints,
                SaveEstimates = CloneSaveEstimates(SaveEstimates),
                DamageEvents = CloneTraceObjectList(DamageEvents),
                Diagnostics = CloneTraceObjectList(Diagnostics),
            };
        }

        internal Dictionary<string, object> ToTraceDictionary()
        {
            return new Dictionary<string, object>(System.StringComparer.Ordinal)
            {
                ["periodic_healing_denied"] = PeriodicHealingDenied,
                ["hp_damage"] = HpDamage,
                ["damage"] = Damage,
                ["post_save_damage"] = PostSaveDamage,
                ["incoming_budget_damage"] = IncomingBudgetDamage,
                ["shield_absorbed"] = ShieldAbsorbed,
                ["shield_broken"] = ShieldBroken,
                ["stable_lethal"] = StableLethal,
                ["lethal_probability_basis_points"] = LethalProbabilityBasisPoints,
                ["save_estimates"] = SaveEstimatesToTraceList(SaveEstimates),
                ["damage_events"] = CloneTraceObjectList(DamageEvents),
                ["diagnostics"] = CloneTraceObjectList(Diagnostics),
            };
        }
    }

    private sealed class PathStepHitCountEntry
    {
        public StringName UnitId;
        public int HitCount;
    }

    private static List<DamageSaveEstimate> CloneSaveEstimates(
        IEnumerable<DamageSaveEstimate> estimates
    )
    {
        var result = new List<DamageSaveEstimate>();
        foreach (DamageSaveEstimate estimate in estimates ?? System.Array.Empty<DamageSaveEstimate>())
        {
            if (estimate != null)
            {
                result.Add(estimate.Clone());
            }
        }
        return result;
    }

    private static List<DamageEstimateBreakdown> CloneDamageEstimates(
        IEnumerable<DamageEstimateBreakdown> estimates
    )
    {
        var result = new List<DamageEstimateBreakdown>();
        foreach (
            DamageEstimateBreakdown estimate in estimates
                ?? System.Array.Empty<DamageEstimateBreakdown>()
        )
        {
            if (estimate != null)
            {
                result.Add(estimate.Clone());
            }
        }
        return result;
    }

    private static List<object> CloneTraceObjectList(IEnumerable<object> values)
    {
        var result = new List<object>();
        if (values == null)
        {
            return result;
        }
        foreach (object value in values)
        {
            result.Add(CloneTraceObject(value));
        }
        return result;
    }

    private static object CloneTraceObject(object value)
    {
        switch (value)
        {
            case null:
                return "";
            case IReadOnlyDictionary<string, object> dictionary:
                return CloneTraceDictionary(dictionary);
            case System.Collections.IDictionary dictionary:
                return CloneUntypedTraceDictionary(dictionary);
            case IEnumerable<object> values:
                return CloneTraceObjectList(values);
            case System.Collections.IEnumerable values when value is not string:
                return CloneTraceEnumerable(values);
            default:
                return value;
        }
    }

    private static Dictionary<string, object> CloneTraceDictionary(
        IReadOnlyDictionary<string, object> values
    )
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (values == null)
        {
            return result;
        }
        foreach (KeyValuePair<string, object> entry in values)
        {
            if (!string.IsNullOrEmpty(entry.Key))
            {
                result[entry.Key] = CloneTraceObject(entry.Value);
            }
        }
        return result;
    }

    private static Dictionary<string, object> CloneUntypedTraceDictionary(
        System.Collections.IDictionary values
    )
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (values == null)
        {
            return result;
        }
        foreach (System.Collections.DictionaryEntry entry in values)
        {
            string key = entry.Key?.ToString() ?? "";
            if (!string.IsNullOrEmpty(key))
            {
                result[key] = CloneTraceObject(entry.Value);
            }
        }
        return result;
    }

    private static List<object> CloneTraceEnumerable(System.Collections.IEnumerable values)
    {
        var result = new List<object>();
        if (values == null)
        {
            return result;
        }
        foreach (object value in values)
        {
            result.Add(CloneTraceObject(value));
        }
        return result;
    }

    private void PopulatePathStepAoeMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        ScorePathStepAoeMetadata metadata,
        BattleUnitState scoringActor = null
    )
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = scoringActor ?? ContextUnitState(context);
        if (scoreInput == null || !view.IsValid || actor == null)
        {
            return;
        }
        List<PathStepHitCountEntry> hitCountEntries =
            metadata?.HitCounts ?? new List<PathStepHitCountEntry>();
        if (hitCountEntries.Count == 0)
        {
            return;
        }
        CombatEffectDefinition pathStepEffect = FindPathStepAoeEffect(effectDefinitions);
        if (pathStepEffect == null && metadata?.Effect != null)
        {
            pathStepEffect = metadata.Effect;
        }
        if (pathStepEffect == null)
        {
            return;
        }
        CombatEffectDefinition damageEffect = BuildPathStepDamageEffect(pathStepEffect);
        if (damageEffect == null)
        {
            return;
        }
        int rawPayoff = 0;
        int rawTargetPriority = 0;
        int rawStatusPayoff = 0;
        int totalHitCount = 0;
        int uniqueTargetCount = 0;
        foreach (PathStepHitCountEntry entry in hitCountEntries)
        {
            StringName targetUnitId = entry.UnitId;
            int hitCount = Math.Max(entry.HitCount, 0);
            if (IsEmpty(targetUnitId) || hitCount <= 0)
            {
                continue;
            }
            BattleUnitState targetUnit = GetUnit(view, targetUnitId);
            if (targetUnit == null)
            {
                continue;
            }
            totalHitCount += hitCount;
            uniqueTargetCount += 1;
            DamageEstimateResult estimateResult = EstimateDamageForTargetResult(
                actor,
                RepeatEffectDefinitions(new[] { damageEffect }, hitCount),
                targetUnit,
                ResolveSkillId(skillDefinition),
                view
            );
            int estimatedDamage = estimateResult.Damage;
            int estimatedShieldAbsorbed =
                estimateResult.ShieldAbsorbed + estimateResult.TemporaryHpAbsorbed;
            AppendSaveEstimatesForTarget(scoreInput, targetUnit, estimateResult.SaveEstimates);
            AppendDamageEstimatesForTarget(scoreInput, targetUnit, estimateResult.DamageEstimates);
            scoreInput.estimated_damage += estimatedDamage;
            scoreInput.estimated_post_save_damage += estimateResult.PostSaveDamage;
            scoreInput.estimated_shield_absorbed += estimatedShieldAbsorbed;
            if (targetUnit.faction_id == actor.faction_id)
            {
                scoreInput.estimated_ally_damage += estimatedDamage;
                rawPayoff -= estimatedDamage * _scoreProfile.DamageWeight;
                continue;
            }
            scoreInput.estimated_enemy_damage += estimatedDamage;
            rawPayoff += estimatedDamage * _scoreProfile.DamageWeight;
            rawPayoff += estimatedShieldAbsorbed * Math.Max(_scoreProfile.ShieldAbsorbedWeight, 0);
            int targetPriorityBonus = ResolveTargetRoleThreatBonus(
                context,
                targetUnit,
                estimatedDamage,
                0,
                0,
                0
            );
            rawTargetPriority += targetPriorityBonus;
            rawPayoff += targetPriorityBonus;
            int lethalProbabilityBasisPoints = estimateResult.HasTypedLethalPreview
                ? estimateResult.LethalProbabilityBasisPoints
                : estimateResult.StableLethal
                    || estimatedDamage >= Math.Max(targetUnit.GetCurrentHp(), 1)
                    ? 10000
                    : 0;
            int lethalBonus = ResolveExecuteLethalBonusFromBasisPoints(
                scoreInput,
                context,
                targetUnit,
                lethalProbabilityBasisPoints
            );
            rawTargetPriority += lethalBonus;
            rawPayoff += lethalBonus;
            if (
                PathStepRepeatStatusApplies(
                    context,
                    skillDefinition,
                    pathStepEffect,
                    hitCount
                )
            )
            {
                rawStatusPayoff += _scoreProfile.StatusWeight;
            }
        }
        rawPayoff += rawStatusPayoff;
        double hitRateMultiplier = scoreInput.estimated_hit_rate_percent / 100.0;
        scoreInput.path_step_hit_count = totalHitCount;
        scoreInput.path_step_unique_target_count = uniqueTargetCount;
        scoreInput.path_step_hit_counts_by_unit_id = PathStepHitCountsToDictionary(hitCountEntries);
        scoreInput.path_step_payoff_score = RoundToInt(rawPayoff * hitRateMultiplier);
        scoreInput.hit_payoff_score += scoreInput.path_step_payoff_score;
        scoreInput.target_priority_score += RoundToInt(rawTargetPriority * hitRateMultiplier);
        if (scoreInput.target_count < uniqueTargetCount)
        {
            scoreInput.target_count = uniqueTargetCount;
        }
    }

    private static List<PathStepHitCountEntry> ReadPathStepHitCountEntries(
        IReadOnlyDictionary<string, object> metadata
    )
    {
        var result = new List<PathStepHitCountEntry>();
        if (
            metadata == null
            || !metadata.TryGetValue("path_step_hit_counts_by_unit_id", out object rawHitCounts)
            || rawHitCounts is not IReadOnlyDictionary<StringName, int> hitCounts
        )
        {
            return result;
        }
        foreach (KeyValuePair<StringName, int> entry in hitCounts)
        {
            int hitCount = Math.Max(entry.Value, 0);
            if (!IsEmpty(entry.Key) && hitCount > 0)
            {
                result.Add(new PathStepHitCountEntry { UnitId = entry.Key, HitCount = hitCount });
            }
        }
        return result;
    }

    private static List<object> SaveEstimatesToTraceList(
        IEnumerable<DamageSaveEstimate> estimates
    )
    {
        var result = new List<object>();
        foreach (DamageSaveEstimate estimate in estimates ?? System.Array.Empty<DamageSaveEstimate>())
        {
            if (estimate != null && estimate.HasSave)
            {
                result.Add(estimate.ToTraceDictionary());
            }
        }
        return result;
    }

    private static Dictionary<StringName, int> PathStepHitCountsToDictionary(
        IEnumerable<PathStepHitCountEntry> entries
    )
    {
        var result = new Dictionary<StringName, int>();
        foreach (PathStepHitCountEntry entry in entries ?? System.Array.Empty<PathStepHitCountEntry>())
        {
            if (entry != null && !IsEmpty(entry.UnitId) && entry.HitCount > 0)
            {
                result[ProgressionDataUtils.to_string_name(entry.UnitId)] = entry.HitCount;
            }
        }
        return result;
    }

    private static CombatEffectDefinition FindPathStepAoeEffect(
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? System.Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effectDefinition != null
                && effectDefinition.EffectKind == BattleEffectKind.PathStepAoe
            )
            {
                return effectDefinition;
            }
        }
        return null;
    }

    private static CombatEffectDefinition BuildPathStepDamageEffect(
        CombatEffectDefinition pathStepEffect
    )
    {
        return pathStepEffect?.WithEffectType(BattleTypedNames.ToStringName(BattleEffectKind.Damage));
    }

    private static bool PathStepRepeatStatusApplies(
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        CombatEffectDefinition pathStepEffect,
        int hitCount
    )
    {
        if (context == null || pathStepEffect == null || hitCount <= 0)
        {
            return false;
        }
        StringName statusId = pathStepEffect.RepeatHitStatusId;
        if (IsEmpty(statusId))
        {
            return false;
        }
        int threshold = Math.Max(pathStepEffect.RepeatHitStatusThreshold, 1);
        if (hitCount < threshold)
        {
            return false;
        }
        int durationTu = pathStepEffect.RepeatHitStatusDurationTu;
        if (durationTu <= 0)
        {
            return false;
        }
        int minSkillLevel = Math.Max(pathStepEffect.RepeatHitStatusMinSkillLevel, 0);
        StringName skillId = ResolveSkillId(skillDefinition);
        return GetContextSkillLevel(context, skillId) >= minSkillLevel;
    }

    private static List<CombatEffectDefinition> FilterEffectDefinitionsForContext(
        IEnumerable<CombatEffectDefinition> effectDefinitions,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition
    )
    {
        var filteredEffectDefinitions = new List<CombatEffectDefinition>();
        bool shouldFilter = ContextUnitState(context) != null;
        int skillLevel = GetContextSkillLevel(context, ResolveSkillId(skillDefinition));
        foreach (
            CombatEffectDefinition effectDefinition in effectDefinitions
                ?? System.Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null)
            {
                continue;
            }
            if (!IsEffectUnlockedForSkillLevel(effectDefinition, skillLevel, shouldFilter))
            {
                continue;
            }
            filteredEffectDefinitions.Add(effectDefinition);
        }
        return filteredEffectDefinitions;
    }

    private static bool IsEffectUnlockedForSkillLevel(
        CombatEffectDefinition effectDefinition,
        int skillLevel,
        bool shouldFilter
    )
    {
        if (effectDefinition == null)
        {
            return false;
        }
        if (!shouldFilter)
        {
            return true;
        }
        int minLevel = Math.Max(effectDefinition.MinSkillLevel, 0);
        int maxLevel = effectDefinition.MaxSkillLevel;
        if (skillLevel < minLevel)
        {
            return false;
        }
        return maxLevel < 0 || skillLevel <= maxLevel;
    }

    private int EstimateIncomingBudgetDamage(
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId = default,
        SanitizedBattleView view = default
    )
    {
        if (
            BattleAiSanitizedScoreBridge.TryEstimateIncomingBudgetDamageForTarget(
                _damageResolver,
                sourceUnit,
                effectDefinitions,
                targetUnit,
                skillId,
                view,
                out int incomingBudgetDamage
            )
        )
        {
            BattleAiDecisionProbe.CountThreat(
                BattleAiDecisionProbe.ThreatCounter.FastBudgetEstimates
            );
            return incomingBudgetDamage;
        }
        return BattleAiSanitizedScoreBridge.EstimateDamageForTarget(
            _damageResolver,
            sourceUnit,
            effectDefinitions,
            targetUnit,
            skillId,
            view
        ).IncomingBudgetDamage;
    }

    private DamageEstimateResult EstimateDamageForTargetResult(
        BattleUnitState sourceUnit,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions,
        BattleUnitState targetUnit,
        StringName skillId = default,
        SanitizedBattleView view = default
    )
    {
        BattleSkillExpectedOutcomeCalculator.DamageEstimateInternal estimated =
            BattleAiSanitizedScoreBridge.EstimateDamageForTarget(
                _damageResolver,
                sourceUnit,
                effectDefinitions,
                targetUnit,
                skillId,
                view
            );
        return new DamageEstimateResult
        {
            EquipmentHarmfulStatusProbabilityBasisPoints =
                estimated.EquipmentHarmfulStatusProbabilityBasisPoints,
            EquipmentRecoveryHealing = estimated.EquipmentRecoveryHealing,
            EquipmentMeleeSourceAfter = estimated.EquipmentMeleeSourceAfter,
            Damage = estimated.Damage,
            HpDamage = estimated.HpDamage,
            PostSaveDamage = estimated.PostSaveDamage,
            IncomingBudgetDamage = estimated.IncomingBudgetDamage,
            ShieldAbsorbed = estimated.ShieldAbsorbed,
            TemporaryHpAbsorbed = estimated.TemporaryHpAbsorbed,
            ShieldBroken = estimated.ShieldBroken,
            StableLethal = estimated.StableLethal,
            LethalProbabilityBasisPoints = estimated.LethalProbabilityBasisPoints,
            FatalInterceptProbabilityBasisPoints = estimated.FatalInterceptProbabilityBasisPoints,
            ExpectedSurvivalHp = estimated.ExpectedSurvivalHp,
            HasTypedLethalPreview = estimated.HasTypedLethalPreview,
            SaveEstimates = ToAiSaveEstimates(estimated.SaveEstimates),
            DamageEstimates = ToAiDamageBreakdowns(estimated.DamageEstimates),
        };
    }

    private static void AppendSaveEstimatesForTarget(
        BattleAiScoreInput scoreInput,
        BattleUnitState targetUnit,
        IReadOnlyList<DamageSaveEstimate> estimates
    )
    {
        if (
            scoreInput == null
            || targetUnit == null
            || estimates == null
            || estimates.Count == 0
        )
        {
            return;
        }
        StringName targetKey = ProgressionDataUtils.to_string_name(targetUnit.unit_id);
        if (
            !scoreInput.save_estimates_by_target_id.TryGetValue(
                targetKey,
                out List<DamageSaveEstimate> existing
            )
            || existing == null
        )
        {
            existing = new List<DamageSaveEstimate>();
        }
        foreach (DamageSaveEstimate estimate in estimates)
        {
            if (estimate != null && estimate.HasSave)
            {
                existing.Add(estimate.Clone());
            }
        }
        scoreInput.save_estimates_by_target_id[targetKey] = existing;
    }

    private static void AppendDamageEstimatesForTarget(
        BattleAiScoreInput scoreInput,
        BattleUnitState targetUnit,
        IReadOnlyList<DamageEstimateBreakdown> estimates
    )
    {
        if (
            scoreInput == null
            || targetUnit == null
            || estimates == null
            || estimates.Count == 0
        )
        {
            return;
        }
        StringName targetKey = ProgressionDataUtils.to_string_name(targetUnit.unit_id);
        if (
            !scoreInput.damage_estimates_by_target_id.TryGetValue(
                targetKey,
                out List<DamageEstimateBreakdown> existing
            )
            || existing == null
        )
        {
            existing = new List<DamageEstimateBreakdown>();
        }
        foreach (DamageEstimateBreakdown estimate in estimates)
        {
            if (estimate != null)
            {
                existing.Add(estimate.Clone());
            }
        }
        scoreInput.damage_estimates_by_target_id[targetKey] = existing;
    }

    private static StringName ResolveSkillId(SkillDefinition skillDefinition)
    {
        return skillDefinition != null ? skillDefinition.SkillId : "";
    }

    private int ResolveTargetRoleThreatBonus(
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        int estimatedDamage,
        int estimatedStatusCount,
        int estimatedTerrainEffectCount,
        int estimatedHeightDelta
    )
    {
        int multiplierBasisPoints = ResolveTargetRoleThreatMultiplierBasisPoints(
            context,
            targetUnit
        );
        if (multiplierBasisPoints <= ThreatMultiplierBasisPointsDenominator)
        {
            return 0;
        }
        int basePayoff =
            Math.Max(estimatedDamage, 0) * _scoreProfile.DamageWeight
            + Math.Max(estimatedStatusCount, 0) * _scoreProfile.StatusWeight
            + Math.Max(estimatedTerrainEffectCount, 0) * _scoreProfile.TerrainWeight
            + Math.Max(estimatedHeightDelta, 0) * _scoreProfile.HeightWeight;
        if (basePayoff <= 0)
        {
            return 0;
        }
        int bonusBasisPoints = multiplierBasisPoints - ThreatMultiplierBasisPointsDenominator;
        int roundedBonus =
            (basePayoff * bonusBasisPoints + ThreatMultiplierBasisPointsDenominator / 2)
            / ThreatMultiplierBasisPointsDenominator;
        return Math.Max(roundedBonus, 0);
    }

    private int ResolveLethalTargetBonus(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        int estimatedDamage
    )
    {
        if (scoreInput == null || targetUnit == null || !targetUnit.IsAlive())
        {
            return 0;
        }
        if (estimatedDamage < Math.Max(targetUnit.GetCurrentHp(), 1))
        {
            return 0;
        }
        scoreInput.estimated_lethal_target_count += 1;
        AppendUniqueStringName(scoreInput.estimated_lethal_target_ids, targetUnit.unit_id);
        int bonus = Math.Max(_scoreProfile.LethalTargetWeight, 0);
        if (IsPriorityThreatTarget(context, targetUnit))
        {
            scoreInput.estimated_lethal_threat_target_count += 1;
            AppendUniqueStringName(
                scoreInput.estimated_lethal_threat_target_ids,
                targetUnit.unit_id
            );
            bonus += Math.Max(_scoreProfile.LethalThreatTargetWeight, 0);
        }
        return bonus;
    }

    private int ResolveExecuteLethalBonusFromBasisPoints(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        int killProbabilityBasisPoints
    )
    {
        if (scoreInput == null || targetUnit == null || !targetUnit.IsAlive())
        {
            return 0;
        }
        int killBps = Mathf.Clamp(killProbabilityBasisPoints, 0, 10000);
        if (killBps <= 0)
        {
            return 0;
        }

        int baseBonus = Math.Max(_scoreProfile.LethalTargetWeight, 0);
        int threatBonus = 0;
        bool isPriorityThreat = IsPriorityThreatTarget(context, targetUnit);
        if (isPriorityThreat)
        {
            threatBonus = Math.Max(_scoreProfile.LethalThreatTargetWeight, 0);
        }

        if (killBps >= 10000)
        {
            scoreInput.estimated_lethal_target_count += 1;
            AppendUniqueStringName(scoreInput.estimated_lethal_target_ids, targetUnit.unit_id);
            if (isPriorityThreat)
            {
                scoreInput.estimated_lethal_threat_target_count += 1;
                AppendUniqueStringName(
                    scoreInput.estimated_lethal_threat_target_ids,
                    targetUnit.unit_id
                );
            }
        }

        return RoundToInt((baseBonus + threatBonus) * (double)killBps / 10000.0);
    }

    private bool IsPriorityThreatTarget(IBattleAiScoreContext context, BattleUnitState targetUnit)
    {
        if (
            ResolveTargetRoleThreatMultiplierBasisPoints(context, targetUnit)
            > ThreatMultiplierBasisPointsDenominator
        )
        {
            return true;
        }
        return IsTargetCurrentlyThreateningAlly(context, targetUnit);
    }

    private bool IsTargetCurrentlyThreateningAlly(IBattleAiScoreContext context, BattleUnitState targetUnit)
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        if (
            !view.IsValid
            || ContextGridService(context) == null
            || actor == null
            || targetUnit == null
        )
        {
            return false;
        }
        int threatRange = ResolveUnitEffectiveHostileThreatRange(context, targetUnit);
        if (threatRange <= 0)
        {
            return false;
        }
        foreach (BattleUnitState allyUnit in BattleAiSanitizedScoreBridge.GetUnits(view))
        {
            if (allyUnit == null || !allyUnit.IsAlive() || allyUnit.faction_id != actor.faction_id)
            {
                continue;
            }
            if (DistanceBetweenUnits(context, targetUnit, allyUnit) <= threatRange)
            {
                return true;
            }
        }
        return false;
    }

    private int ResolveUnitEffectiveHostileThreatRange(
        IBattleAiScoreContext context,
        BattleUnitState threatUnit
    )
    {
        if (context == null || threatUnit == null)
        {
            return 0;
        }
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            ContextSkillDefinitions(context);
        int bestRange = 0;
        foreach (
            StringName skillId in threatUnit.GetKnownActiveSkillsViewTyped()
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
            if (
                BattleTypedNames.ToTargetFilter(skillDefinition.CombatProfile.TargetTeamFilter)
                == BattleTargetFilter.Ally
            )
            {
                continue;
            }
            List<CombatEffectDefinition> effectDefinitions = CollectRoleThreatEffectDefinitions(
                threatUnit,
                skillDefinition,
                ContextSkillCatalog(context)
            );
            if (!IsDamageSkill(effectDefinitions) && !IsControlSkill(effectDefinitions))
            {
                continue;
            }
            bestRange = Math.Max(
                bestRange,
                BattleRangeService.GetEffectiveSkillThreatRange(
                    threatUnit,
                    skillDefinition,
                    ContextSkillCatalog(context)
                )
            );
        }
        if (bestRange <= 0)
        {
            bestRange = BattleRangeService.GetWeaponAttackRange(threatUnit);
        }
        return bestRange;
    }

    private static int DistanceBetweenUnits(
        IBattleAiScoreContext context,
        BattleUnitState firstUnit,
        BattleUnitState secondUnit
    )
    {
        BattleGridService gridService = ContextGridService(context);
        if (gridService == null || firstUnit == null || secondUnit == null)
        {
            return 999999;
        }
        int bestDistance = 999999;
        foreach (Vector2I firstCoord in firstUnit.GetOccupiedCoordsReadViewTyped())
        {
            foreach (Vector2I secondCoord in secondUnit.GetOccupiedCoordsReadViewTyped())
            {
                bestDistance = Math.Min(
                    bestDistance,
                    gridService.GetDistance(firstCoord, secondCoord)
                );
            }
        }
        return bestDistance;
    }
}
