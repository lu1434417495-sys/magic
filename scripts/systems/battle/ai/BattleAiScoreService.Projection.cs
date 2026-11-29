using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class BattleAiScoreService
{
    private sealed class ThreatProjection
    {
        public readonly List<StringName> UnitIds = new();
        public readonly Dictionary<StringName, int> ExpectedDamageByUnitId = new();
        public int ExpectedDamage;

        public int Count => UnitIds.Count;
    }

    private readonly record struct ThreatSkillReach(
        StringName SkillId,
        int SkillRange,
        bool HasDamageEffect,
        IReadOnlyList<CombatEffectDefinition> Effects
    );

    private sealed class UnitThreatReach
    {
        public readonly List<ThreatSkillReach> Skills = new();
        public int MaxRange;
        public int WeaponRange;
    }

    private sealed class ThreatProfile
    {
        public readonly Dictionary<StringName, int> DamageBySkill = new();
        public int WeaponDamage;
        public Dictionary<StringName, GuardThreatDamage> UnguardedSkills;
        public GuardThreatDamage? UnguardedWeapon;
    }

    private static bool ShouldPopulateSurvivalProjection(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context
    )
    {
        if (scoreInput == null)
        {
            return false;
        }
        if (scoreInput.score_bucket_id == "archer_survival")
        {
            return true;
        }
        BattleAiIntent intent = BattleAiActionIntent.ToKind(scoreInput.action_intent);
        if (
            intent == BattleAiIntent.Positioning
            || intent == BattleAiIntent.Survival
            || intent == BattleAiIntent.Escape
        )
        {
            return true;
        }
        SkillDefinition skillDefinition = ResolveScoreInputSkillDefinition(scoreInput, context);
        if (skillDefinition != null)
        {
            if (skillDefinition.SkillId.ToString().StartsWith("mage_", StringComparison.Ordinal))
            {
                return true;
            }
            foreach (StringName tag in skillDefinition.Tags)
            {
                if (ProgressionDataUtils.to_string_name(tag) == "mage")
                {
                    return true;
                }
            }
        }
        BattleUnitState actor = ContextUnitState(context);
        if (actor != null)
        {
            foreach (BattleAvailableSkillEntry entry in BuildActorAvailabilityEntries(context, actor))
            {
                StringName skillId = entry.EntryRef.SkillId;
                if (
                    skillId.ToString().StartsWith("mage_", StringComparison.Ordinal)
                    && scoreInput.action_kind == "ground_reposition_skill"
                )
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static IReadOnlyList<BattleAvailableSkillEntry> BuildActorAvailabilityEntries(
        IBattleAiScoreContext context,
        BattleUnitState actor
    )
    {
        BattleSkillAvailabilityQuery query = BattleAiSanitizedBridge.BuildSkillAvailabilityQuery(
            ContextView(context),
            actor,
            BattleSkillAvailabilityConsumer.AiScoring,
            includeKnownSkills: true,
            includeEquipmentSkills: true,
            includeScopedAutoCast: false
        );
        BattleSkillAvailabilityView availabilityView =
            context != null
                ? context.GetSkillAvailabilityView(query)
                : new BattleSkillAvailabilityService(
                    null,
                    ContextSkillDefinitions(context),
                    null,
                    null
                ).BuildView(query);
        var selectableEntries = new List<BattleAvailableSkillEntry>();
        foreach (BattleAvailableSkillEntry entry in availabilityView.SkillEntries)
        {
            if (entry?.IsSelectable == true)
                selectableEntries.Add(entry);
        }
        return selectableEntries;
    }

    private ThreatProjection GetCurrentActorThreatProjection(IBattleAiScoreContext context)
    {
        BattleUnitState actor = ContextUnitState(context);
        if (actor == null)
        {
            return EmptyThreatProjection();
        }
        return CollectActorThreatProjection(
            context,
            actor.GetAnchorCoord(),
            new HashSet<StringName>()
        );
    }

    private ThreatProjection GetProjectedActorThreatProjection(
        IBattleAiScoreContext context,
        Vector2I projectedCoord,
        HashSet<StringName> suppressedThreatIds,
        ThreatProjection preProjection
    )
    {
        BattleUnitState actor = ContextUnitState(context);
        if (actor == null)
        {
            return EmptyThreatProjection();
        }
        if (
            projectedCoord == new Vector2I(-1, -1)
            || projectedCoord == actor.GetAnchorCoord()
        )
        {
            return SubtractSuppressedThreatsFromProjection(preProjection, suppressedThreatIds);
        }
        return CollectActorThreatProjection(
            context,
            projectedCoord,
            suppressedThreatIds
        );
    }

    private static ThreatProjection SubtractSuppressedThreatsFromProjection(
        ThreatProjection preProjection,
        HashSet<StringName> suppressedThreatIds
    )
    {
        if (preProjection == null)
        {
            return EmptyThreatProjection();
        }
        if (suppressedThreatIds == null || suppressedThreatIds.Count == 0)
        {
            return preProjection;
        }
        var result = new ThreatProjection();
        foreach (StringName unitId in preProjection.UnitIds)
        {
            if (suppressedThreatIds.Contains(unitId))
            {
                continue;
            }
            result.UnitIds.Add(unitId);
            int damage = preProjection.ExpectedDamageByUnitId.TryGetValue(unitId, out int value)
                ? value
                : 0;
            result.ExpectedDamageByUnitId[unitId] = damage;
            result.ExpectedDamage += damage;
        }
        return result;
    }

    private static long BuildProjectionSuppressionSignature(HashSet<StringName> suppressedThreatIds)
    {
        if (suppressedThreatIds == null || suppressedThreatIds.Count == 0)
        {
            return 0;
        }
        var parts = new List<StringName>();
        foreach (StringName unitId in suppressedThreatIds)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(unitId);
            if (!IsEmpty(normalized))
            {
                parts.Add(normalized);
            }
        }
        parts.Sort((left, right) => string.CompareOrdinal(left.ToString(), right.ToString()));
        unchecked
        {
            long hash = 1469598103934665603;
            foreach (StringName unitId in parts)
            {
                hash = (hash ^ unitId.GetHashCode()) * 1099511628211;
            }
            return hash;
        }
    }

    private static ThreatProjection EmptyThreatProjection()
    {
        return new ThreatProjection();
    }

    private static Vector2I ResolveProjectedActorCoord(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        ScorePositionMetadata metadata
    )
    {
        Vector2I coord = ResolvePositionAnchorCoord(scoreInput, context, metadata);
        BattleUnitState actor = ContextUnitState(context);
        if (coord == new Vector2I(-1, -1) && actor != null)
        {
            return actor.GetAnchorCoord();
        }
        return coord;
    }

    private static int ResolveActorSurvivalBudget(BattleUnitState actorUnit)
    {
        if (actorUnit == null)
        {
            return 1;
        }
        return Math.Max(actorUnit.GetCurrentHp(), 1)
            + Math.Max(actorUnit.GetShieldStateTyped().CurrentHp, 0);
    }

    private static HashSet<StringName> BuildSuppressedThreatUnitIds(BattleAiScoreInput scoreInput)
    {
        var suppressedIds = new HashSet<StringName>();
        if (scoreInput == null)
        {
            return suppressedIds;
        }
        foreach (StringName targetId in scoreInput.estimated_lethal_target_ids)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(targetId);
            if (!IsEmpty(normalized))
            {
                suppressedIds.Add(normalized);
            }
        }
        foreach (StringName targetId in scoreInput.estimated_control_target_ids)
        {
            StringName normalized = ProgressionDataUtils.to_string_name(targetId);
            if (!IsEmpty(normalized))
            {
                suppressedIds.Add(normalized);
            }
        }
        return suppressedIds;
    }

    private ThreatProjection CollectActorThreatProjection(
        IBattleAiScoreContext context,
        Vector2I actorAnchorCoord,
        HashSet<StringName> suppressedThreatIds
    )
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        BattleGridService gridService = ContextGridService(context);
        if (!view.IsValid || actor == null || gridService == null)
        {
            return EmptyThreatProjection();
        }
        ThreatProjectionCacheKey cacheKey = _decisionScopeActive
            ? BuildThreatProjectionCacheKey(context, actorAnchorCoord, suppressedThreatIds)
            : default;
        if (
            _decisionScopeActive
            && _threatProjectionCache.TryGetValue(cacheKey, out ThreatProjection cachedProjection)
        )
        {
            return cachedProjection;
        }
        var projection = new ThreatProjection();
        Vector2I actorCoord =
            actorAnchorCoord != new Vector2I(-1, -1)
                ? actorAnchorCoord
                : actor.GetAnchorCoord();
        foreach (BattleUnitState threatUnit in GetHostileThreatUnitsForActor(context))
        {
            if (threatUnit == null)
            {
                continue;
            }
            if (suppressedThreatIds != null && suppressedThreatIds.Contains(threatUnit.unit_id))
            {
                continue;
            }
            UnitThreatReach reach = GetUnitThreatReach(context, threatUnit);
            if (reach.MaxRange <= 0)
            {
                continue;
            }
            int distanceToActor = DistanceFromAnchorToUnitCached(context, actorCoord, threatUnit);
            if (distanceToActor < 0 || distanceToActor > reach.MaxRange)
            {
                BattleAiDecisionProbe.CountThreat(BattleAiDecisionProbe.ThreatCounter.RangeRejects);
                continue;
            }
            projection.UnitIds.Add(threatUnit.unit_id);
            int threatDamage = EstimateThreatProfileDamageAtDistance(
                context,
                threatUnit,
                actor,
                reach,
                distanceToActor
            );
            projection.ExpectedDamageByUnitId[threatUnit.unit_id] = threatDamage;
            projection.ExpectedDamage += threatDamage;
        }
        projection.UnitIds.Sort(
            (left, right) => string.CompareOrdinal(left.ToString(), right.ToString())
        );
        if (_decisionScopeActive)
        {
            _threatProjectionCache[cacheKey] = projection;
        }
        return projection;
    }

    private IReadOnlyList<BattleUnitState> GetHostileThreatUnitsForActor(
        IBattleAiScoreContext context
    )
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        BattleGridService gridService = ContextGridService(context);
        if (!view.IsValid || actor == null)
        {
            return Array.Empty<BattleUnitState>();
        }
        StringName actorId = ProgressionDataUtils.to_string_name(actor.unit_id);
        StringName actorFactionId = ProgressionDataUtils.to_string_name(actor.faction_id);
        HostileThreatUnitsCacheKey cacheKey = new(actorId, actorFactionId);
        if (
            _decisionScopeActive
            && !IsEmpty(actorId)
            && _hostileUnitsByActorFactionCache.TryGetValue(
                cacheKey,
                out List<BattleUnitState> cachedUnits
            )
        )
        {
            return cachedUnits;
        }

        var units = new List<BattleUnitState>();
        foreach (BattleUnitState unitState in BattleAiSanitizedScoreBridge.GetUnits(view))
        {
            if (
                unitState == null
                || !unitState.IsAlive()
                || unitState.faction_id == actorFactionId
                || !BattleAiSanitizedScoreBridge.CanTarget(view, gridService, actor, unitState)
            )
            {
                continue;
            }
            units.Add(unitState);
        }
        if (_decisionScopeActive && !IsEmpty(actorId))
        {
            _hostileUnitsByActorFactionCache[cacheKey] = units;
        }
        return units;
    }

    private ThreatProfile GetUnitThreatProfile(
        BattleUnitState threatUnit,
        BattleUnitState targetDefender
    )
    {
        StringName threatUnitId = ProgressionDataUtils.to_string_name(threatUnit.unit_id);
        StringName defenderUnitId = ProgressionDataUtils.to_string_name(targetDefender.unit_id);
        ThreatProfileCacheKey cacheKey = new(threatUnitId, defenderUnitId);
        bool cacheable = _decisionScopeActive && !IsEmpty(threatUnitId) && !IsEmpty(defenderUnitId);
        if (cacheable && _threatProfileCache.TryGetValue(cacheKey, out ThreatProfile cachedProfile))
        {
            return cachedProfile;
        }
        BattleAiDecisionProbe.CountThreat(BattleAiDecisionProbe.ThreatCounter.ProfileBuilds);
        var profile = new ThreatProfile { WeaponDamage = EstimateWeaponAverageDamage(threatUnit) };
        if (cacheable)
        {
            _threatProfileCache[cacheKey] = profile;
        }
        return profile;
    }

    private static ThreatProjectionCacheKey BuildThreatProjectionCacheKey(
        IBattleAiScoreContext context,
        Vector2I actorAnchorCoord,
        HashSet<StringName> suppressedThreatIds
    )
    {
        BattleUnitState actor = ContextUnitState(context);
        StringName actorId = actor != null ? ProgressionDataUtils.to_string_name(actor.unit_id) : "";
        Vector2I coord =
            actorAnchorCoord != new Vector2I(-1, -1)
                ? actorAnchorCoord
                : actor?.GetAnchorCoord() ?? new Vector2I(-1, -1);
        return new ThreatProjectionCacheKey(
            actorId,
            coord,
            BuildProjectionSuppressionSignature(suppressedThreatIds)
        );
    }

    private UnitThreatReach GetUnitThreatReach(
        IBattleAiScoreContext context,
        BattleUnitState threatUnit
    )
    {
        StringName threatId = threatUnit.unit_id;
        bool cacheable = _decisionScopeActive && !IsEmpty(threatId);
        if (cacheable && _threatReachCache.TryGetValue(threatId, out UnitThreatReach cached))
        {
            return cached;
        }
        int weaponRange = BattleRangeService.GetWeaponAttackRange(threatUnit);
        var reach = new UnitThreatReach { WeaponRange = weaponRange, MaxRange = Math.Max(weaponRange, 0) };
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            ContextSkillDefinitions(context);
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
                skillDefinition.CombatProfile.TargetFilterKind == BattleTargetFilter.Ally
                || skillDefinition.CombatProfile.TargetFilterKind == BattleTargetFilter.Self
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
            int skillRange = BattleRangeService.GetEffectiveSkillThreatRange(
                threatUnit,
                skillDefinition,
                ContextSkillCatalog(context)
            );
            if (skillRange <= 0)
            {
                continue;
            }
            // Execute, status-tick and control effects can extend reach even when the
            // incoming damage estimator has no direct damage segment to evaluate.
            bool hasDamageEffect = effectDefinitions.Exists(
                effect => effect.EffectKind == BattleEffectKind.Damage
            );
            reach.Skills.Add(new ThreatSkillReach(
                normalizedSkillId, skillRange, hasDamageEffect, effectDefinitions
            ));
            reach.MaxRange = Math.Max(reach.MaxRange, skillRange);
        }
        if (cacheable)
            _threatReachCache[threatId] = reach;
        return reach;
    }

    private int EstimateThreatProfileDamageAtDistance(
        IBattleAiScoreContext context,
        BattleUnitState threatUnit,
        BattleUnitState defender,
        UnitThreatReach reach,
        int distance,
        BattleUnitState unguardedDefender = null,
        int guardPower = 0
    )
    {
        ThreatProfile profile = GetUnitThreatProfile(threatUnit, defender);
        int bestDamage = 0;
        foreach (ThreatSkillReach skill in reach.Skills)
        {
            if (distance > skill.SkillRange)
            {
                BattleAiDecisionProbe.CountThreat(BattleAiDecisionProbe.ThreatCounter.SkillRangeSkips);
                continue;
            }
            if (!skill.HasDamageEffect)
            {
                BattleAiDecisionProbe.CountThreat(BattleAiDecisionProbe.ThreatCounter.NonDamageSkips);
                continue;
            }
            int damage;
            if (unguardedDefender != null)
            {
                damage = GetUnguardedSkillDamage(context, profile, threatUnit, unguardedDefender, skill)
                    .AfterMitigation(guardPower);
            }
            else if (!profile.DamageBySkill.TryGetValue(skill.SkillId, out damage))
            {
                BattleAiDecisionProbe.CountThreat(BattleAiDecisionProbe.ThreatCounter.BudgetEstimates);
                damage = EstimateIncomingBudgetDamage(
                    threatUnit, skill.Effects, defender, skill.SkillId, ContextView(context)
                );
                profile.DamageBySkill[skill.SkillId] = damage;
            }
            bestDamage = Math.Max(bestDamage, damage);
        }
        if (distance <= reach.WeaponRange)
        {
            int weaponDamage = unguardedDefender == null
                ? profile.WeaponDamage
                : GetUnguardedWeaponDamage(context, profile, threatUnit, unguardedDefender).AfterMitigation(guardPower);
            bestDamage = Math.Max(bestDamage, weaponDamage);
        }
        return bestDamage;
    }

    private void PopulatePositionSwapMetrics(
        BattleAiScoreInput scoreInput,
        IBattleAiScoreContext context,
        SkillDefinition skillDefinition,
        IReadOnlyList<CombatEffectDefinition> effectDefinitions
    )
    {
        BattlePositionSwapPreviewData preview = scoreInput?.preview?.PositionSwapPreviewTyped;
        CombatEffectDefinition effect = BattlePositionSwapRules.FindEffect(effectDefinitions);
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        BattleGridService gridService = ContextGridService(context);
        if (
            preview == null
            || effect == null
            || !view.IsValid
            || actor == null
            || gridService == null
            || !BattleAiSanitizedScoreBridge.TryGetUnit(
                view,
                preview.TargetUnitId,
                out BattleUnitState targetUnit
            )
            || targetUnit == null
        )
            return;

        bool allyTarget = actor.faction_id == targetUnit.faction_id;
        int currentIncoming = EstimateIncomingThreatAtCoord(
            context,
            targetUnit,
            preview.TargetFrom
        );
        int swappedIncoming = EstimateIncomingThreatAtCoord(
            context,
            targetUnit,
            preview.TargetTo
        );
        int threatDelta = allyTarget
            ? currentIncoming - swappedIncoming
            : swappedIncoming - currentIncoming;
        int threatWeight = Math.Max(
            Math.Max(_scoreProfile?.IncomingThreatReliefWeight ?? 0, _scoreProfile?.ControlWeight ?? 0),
            1
        );
        int utility = threatDelta * threatWeight;
        if (
            allyTarget
            && utility > 0
            && targetUnit.attribute_snapshot != null
        )
        {
            int hpMax = Math.Max(targetUnit.attribute_snapshot.GetValue("hp_max"), 1);
            int thresholdBp = Math.Clamp(_scoreProfile?.LowHpUrgencyThresholdBp ?? 0, 0, 10000);
            if (targetUnit.GetCurrentHp() * 10000 <= hpMax * thresholdBp)
                utility += Math.Max(_scoreProfile?.LowHpUrgencyWeight ?? 0, 0);
        }

        int probabilityBasisPoints = Math.Clamp(
            preview.SwapProbabilityBasisPoints,
            0,
            10000
        );
        scoreInput.position_swap_success_probability_basis_points = probabilityBasisPoints;
        scoreInput.position_swap_utility_score = RoundToInt(
            (double)utility * probabilityBasisPoints / 10000.0
        );
        scoreInput.effective_target_count = Math.Max(scoreInput.effective_target_count, 1);
        if (allyTarget)
            scoreInput.ally_target_count = Math.Max(scoreInput.ally_target_count, 1);
        else
            scoreInput.enemy_target_count = Math.Max(scoreInput.enemy_target_count, 1);
    }

    private int EstimateIncomingThreatAtCoord(
        IBattleAiScoreContext context,
        BattleUnitState targetUnit,
        Vector2I targetCoord
    )
    {
        SanitizedBattleView view = ContextView(context);
        BattleUnitState actor = ContextUnitState(context);
        BattleGridService gridService = ContextGridService(context);
        if (!view.IsValid || gridService == null || targetUnit == null)
            return 0;
        int total = 0;
        foreach (BattleUnitState threatUnit in BattleAiSanitizedScoreBridge.GetUnits(view))
        {
            if (
                threatUnit == null
                || !threatUnit.IsAlive()
                || threatUnit.faction_id == targetUnit.faction_id
            )
                continue;
            if (actor != null && !BattleAiSanitizedScoreBridge.CanTarget(view, gridService, actor, threatUnit))
                continue;
            UnitThreatReach reach = GetUnitThreatReach(context, threatUnit);
            int distance = gridService.GetDistanceFromUnitToCoord(threatUnit, targetCoord);
            if (distance < 0 || distance > reach.MaxRange)
                continue;
            total += Math.Max(EstimateThreatProfileDamageAtDistance(context, threatUnit, targetUnit, reach, distance), 1);
        }
        return total;
    }

    private static int EstimateWeaponAverageDamage(BattleUnitState threatUnit)
    {
        if (threatUnit == null)
        {
            return 0;
        }
        BattleWeaponProjectionValues weaponProjection =
            threatUnit.GetWeaponProjectionReadViewTyped().Values;
        BattleWeaponDiceValues dice = weaponProjection.ActiveDice;
        if (!dice.HasUsableDice)
        {
            return 0;
        }
        int diceCount = Math.Max(dice.DiceCount, 0);
        int diceSides = Math.Max(dice.DiceSides, 0);
        if (diceCount <= 0 || diceSides <= 0)
        {
            return Math.Max(dice.FlatBonus, 0);
        }
        int flatBonus = dice.FlatBonus;
        return Math.Max(RoundToInt(diceCount * (diceSides + 1) / 2.0 + flatBonus), 0);
    }
}
