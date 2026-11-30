using System;
using System.Collections.Generic;
using Godot;

internal static class BattleAiHostileAttackPolicy
{
    private static readonly StringName UnitActionId = "fallback_hostile_unit_attack";
    private static readonly StringName GroundActionId = "fallback_hostile_ground_attack";
    private static readonly StringName TargetSelector = EnemyAiTargetSelectorRules.NearestEnemy;
    private static readonly StringName TargetUnitDistanceReference =
        EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetUnit);
    private static readonly StringName TargetCoordDistanceReference =
        EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetCoord);

    internal static BattleAiDecision Evaluate(BattleAiContext context)
    {
        BattleUnitState actor = context?.unit_state;
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (
            actor == null
            || !actor.IsAlive()
            || !view.IsValid
            || context.grid_service == null
        )
        {
            return null;
        }

        var unitSkillIds = new List<StringName>();
        var groundSkillIds = new List<StringName>();
        var helper = new BattleAiTypedActionHelper();
        foreach (
            BattleAvailableSkillEntry entry in helper.ResolveAvailableSkillEntries(
                context,
                Array.Empty<StringName>()
            )
        )
        {
            SkillDefinition skillDefinition = helper.GetSkillDefinition(context, entry);
            CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
            if (
                entry?.IsSelectable != true
                || !IsSupportedHostileAttackSkill(skillDefinition, entry.SkillLevel)
            )
            {
                continue;
            }

            AddUnique(combatProfile.TargetModeKind == BattleTargetMode.Unit ? unitSkillIds : groundSkillIds,
                entry.EntryRef.SkillId);
        }

        BattleAiDecision unitDecision = EvaluateUnitSkills(context, unitSkillIds);
        BattleAiDecision groundDecision = groundSkillIds.Count == 0 ? null
            : EvaluateGroundSkills(context, groundSkillIds, CollectVisibleEnemyCoords(context, view, actor));
        return SelectBestEffectiveAttack(unitDecision, groundDecision);
    }

    private static BattleAiDecision EvaluateUnitSkills(
        BattleAiContext context,
        IReadOnlyList<StringName> skillIds
    )
    {
        if (skillIds == null || skillIds.Count == 0)
        {
            return null;
        }

        var action = new UseUnitSkillActionDefinition(
            UnitActionId,
            "",
            BattleAiActionIntent.Offense,
            skillIds,
            TargetSelector,
            minimumEffectiveTargetCount: 1,
            maximumFriendlyFireTargetCount: 0,
            allowFriendlyLethal: false,
            desiredMinDistance: 0,
            desiredMaxDistance: 0,
            distanceReference: TargetUnitDistanceReference
        );
        return new BattleAiUnitSkillCandidateEvaluator().Evaluate(
            action,
            context,
            IsEffectiveAttackScore
        );
    }

    private static BattleAiDecision EvaluateGroundSkills(
        BattleAiContext context,
        IReadOnlyList<StringName> skillIds,
        IReadOnlyList<Vector2I> visibleEnemyCoords
    )
    {
        if (skillIds == null || skillIds.Count == 0 || visibleEnemyCoords.Count == 0)
        {
            return null;
        }

        var action = new UseGroundSkillActionDefinition(
            GroundActionId,
            "",
            BattleAiActionIntent.Offense,
            skillIds,
            minimumHitCount: 1,
            allowEmptyGroundControl: false,
            allowGroundControlSupplementPartialHits: false,
            minimumGroundControlScore: 0,
            minimumAllyThreatHitCount: 0,
            maximumFriendlyFireTargetCount: 0,
            allowFriendlyLethal: false,
            threatMinimumSafeDistance: 0,
            threatSafeDistanceMargin: 0,
            desiredMinDistance: 0,
            desiredMaxDistance: 0,
            distanceReference: TargetCoordDistanceReference
        );
        return new BattleAiGroundSkillActionEvaluator().EvaluateAgainstTargetCoords(
            action,
            context,
            visibleEnemyCoords,
            IsEffectiveAttackScore
        );
    }

    private static BattleAiDecision SelectBestEffectiveAttack(
        BattleAiDecision unitDecision,
        BattleAiDecision groundDecision
    )
    {
        unitDecision = KeepEffectiveAttackOrClear(unitDecision);
        groundDecision = KeepEffectiveAttackOrClear(groundDecision);
        if (unitDecision == null)
        {
            return groundDecision;
        }
        if (groundDecision == null)
        {
            return unitDecision;
        }

        if (
            BattleAiDecisionEngine.IsBetterScoreInputTyped(
                groundDecision.score_input,
                unitDecision.score_input
            )
        )
        {
            unitDecision.ClearOwnedRuntimeReferences();
            return groundDecision;
        }

        groundDecision.ClearOwnedRuntimeReferences();
        return unitDecision;
    }

    private static BattleAiDecision KeepEffectiveAttackOrClear(
        BattleAiDecision decision
    )
    {
        BattleAiScoreInput scoreInput = decision?.score_input;
        if (decision?.command != null && IsEffectiveAttackScore(scoreInput))
        {
            return decision;
        }

        decision?.ClearOwnedRuntimeReferences();
        return null;
    }

    private static bool IsEffectiveAttackScore(BattleAiScoreInput scoreInput) =>
        scoreInput?.preview?.allowed == true
        && scoreInput.estimated_hit_rate_percent > 0
        && scoreInput.effective_target_count > 0
        && scoreInput.estimated_enemy_damage > 0
        && scoreInput.estimated_friendly_fire_target_count == 0
        && scoreInput.estimated_friendly_lethal_target_count == 0
        && BattleAiSafetyGate.IsEligible(scoreInput);

    private static List<Vector2I> CollectVisibleEnemyCoords(
        BattleAiContext context,
        SanitizedBattleView view,
        BattleUnitState actor
    )
    {
        var result = new List<Vector2I>();
        var seen = new HashSet<Vector2I>();
        foreach (BattleUnitState unit in BattleAiSanitizedEvalBridge.GetUnits(view))
        {
            if (
                unit == null
                || !unit.IsAlive()
                || unit.faction_id == actor.faction_id
                || !BattleAiSanitizedEvalBridge.CanTarget(
                    view,
                    context.grid_service,
                    actor,
                    unit
                )
            )
            {
                continue;
            }

            foreach (Vector2I coord in unit.GetOccupiedCoordsReadViewTyped())
            {
                if (seen.Add(coord))
                {
                    result.Add(coord);
                }
            }
        }
        result.Sort(
            (left, right) =>
            {
                int distanceComparison = context.grid_service
                    .GetDistanceFromUnitToCoord(actor, left)
                    .CompareTo(context.grid_service.GetDistanceFromUnitToCoord(actor, right));
                if (distanceComparison != 0)
                {
                    return distanceComparison;
                }
                int yComparison = left.Y.CompareTo(right.Y);
                return yComparison != 0 ? yComparison : left.X.CompareTo(right.X);
            }
        );
        return result;
    }

    internal static bool IsSupportedHostileAttackSkill(
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null || combatProfile.SpecialResolutionProfileId != "")
        {
            return false;
        }

        bool supportedRoute =
            combatProfile.TargetModeKind == BattleTargetMode.Unit
            && combatProfile.TargetSelectionModeKind
                is BattleTargetSelectionMode.SingleUnit
                    or BattleTargetSelectionMode.NearbyUnits;
        supportedRoute |=
            combatProfile.TargetModeKind == BattleTargetMode.Ground
            // Ground skills such as fireball retain the canonical single-unit default even
            // though their command route is coord-based.
            && combatProfile.TargetSelectionModeKind
                is BattleTargetSelectionMode.SingleUnit
                    or BattleTargetSelectionMode.SingleCoord
                    or BattleTargetSelectionMode.CoordPair;
        if (!supportedRoute)
        {
            return false;
        }

        if (ContainsHostileDirectDamage(skillDefinition, combatProfile.EffectDefinitions, skillLevel))
        {
            return true;
        }
        foreach (CombatCastVariantDefinition castVariant in combatProfile.CastVariants)
        {
            if (
                castVariant != null
                && castVariant.MinSkillLevel <= skillLevel
                && ContainsHostileDirectDamage(
                    skillDefinition,
                    castVariant.EffectDefinitions,
                    skillLevel
                )
            )
            {
                return true;
            }
        }
        return false;
    }

    private static bool ContainsHostileDirectDamage(
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effects,
        int skillLevel
    )
    {
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
        {
            if (IsHostileDamageEffect(skillDefinition, effect, skillLevel))
            {
                return true;
            }
        }
        return false;
    }

    internal static bool IsHostileDamageEffect(
        SkillDefinition skillDefinition,
        CombatEffectDefinition effect,
        int skillLevel
    )
    {
        if (
            effect?.EffectKind != BattleEffectKind.Damage
            || !effect.IsUnlockedAtSkillLevel(skillLevel)
        )
        {
            return false;
        }

        StringName targetFilter = BattleTargetTeamRules.ResolveEffectTargetFilter(
            skillDefinition,
            effect
        );
        BattleTargetFilter filter = BattleTypedNames.ToTargetFilter(targetFilter);
        // Ground AOE damage deliberately uses "any" so canonical preview can expose
        // friendly fire. Candidate scoring still rejects unsafe landings.
        return filter is BattleTargetFilter.Enemy or BattleTargetFilter.Any;
    }

    private static void AddUnique(
        List<StringName> target,
        StringName skillId
    )
    {
        StringName normalizedSkillId = ProgressionDataUtils.to_string_name(skillId);
        if (normalizedSkillId != "" && !target.Contains(normalizedSkillId))
        {
            target.Add(normalizedSkillId);
        }
    }
}
