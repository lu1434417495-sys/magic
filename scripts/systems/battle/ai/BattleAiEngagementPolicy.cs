using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Shared last-resort approach policy for either faction. It only runs after normal attack and
/// recovery candidates fail, then follows a bounded cross-turn path toward a cell from which the
/// actor has a canonically legal hostile attack.
/// </summary>
internal static class BattleAiEngagementPolicy
{
    private static readonly StringName ActionId = "engagement_approach";
    private static readonly StringName ActionKindMove = "move";
    private static readonly StringName TargetFilterEnemy = "enemy";
    private static readonly StringName SelectorNearestEnemy = "nearest_enemy";
    private static readonly StringName DistanceBandProgress = "distance_band_progress";

    private sealed record AttackRoute(
        BattleAvailableSkillEntry Entry,
        SkillDefinition Skill,
        int Range,
        BattleTargetMode TargetMode
    );

    internal static BattleAiDecision EvaluateApproach(BattleAiContext context)
    {
        AiActionTrace trace = context?.trace_enabled == true
            ? EnemyAiActionHelper.BeginActionTrace(
                ActionId,
                "",
                context,
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["action_kind"] = ActionKindMove,
                    ["action_intent"] = BattleAiActionIntent.Offense,
                    ["target_selector"] = SelectorNearestEnemy,
                    ["position_objective_kind"] = DistanceBandProgress,
                }
            )
            : null;
        BattleUnitState actor = context?.unit_state;
        SanitizedBattleView view = BattleAiSanitizedNavBridge.GetSanitizedView(context);
        if (
            actor == null
            || !actor.IsAlive()
            || context.grid_service == null
            || !view.IsValid
        )
        {
            return Fail(context, trace, "missing_or_invalid_context");
        }
        if (BattleAiActionEvaluatorUtilities.IsUnitMovementBlocked(context, actor))
        {
            return Fail(context, trace, "movement_blocked");
        }

        int moveBudget = BattleAiActionEvaluatorUtilities.ResolveCurrentMoveBudget(actor);
        if (moveBudget <= 0)
        {
            return Fail(
                context,
                trace,
                BattleAiActionEvaluatorUtilities.IsNormalMovementLocked(actor)
                    ? "movement_locked"
                    : "no_move_budget"
            );
        }

        var helper = new BattleAiTypedActionHelper();
        List<AttackRoute> routes = CollectAttackRoutes(context, helper);
        if (routes.Count == 0)
        {
            return Fail(context, trace, "no_payable_hostile_attack_route");
        }

        List<BattleUnitState> targets = helper.SortTargetUnits(
            context,
            TargetFilterEnemy,
            SelectorNearestEnemy
        );
        if (targets.Count == 0)
        {
            return Fail(context, trace, "no_valid_targets");
        }
        int pathSearchBudget = BuildCompleteSingleTargetSearchBudget(view.MapSize);
        foreach (BattleUnitState target in targets)
        {
            if (target == null || !target.IsAlive())
            {
                continue;
            }
            if (trace != null)
            {
                trace.Metadata["focus_target_unit_id"] = target.unit_id;
                trace.Metadata["focus_target_coord"] = target.GetAnchorCoord();
            }
            int targetAttackRange = ResolveEffectiveAttackRangeForTarget(
                actor,
                target,
                routes
            );
            if (targetAttackRange < 0)
            {
                EnemyAiActionHelper.TraceAddBlockReason(trace, "no_effective_attack_against_target");
                continue;
            }

            List<BattleAiSanitizedNavBridge.DistanceBandApproachCandidate> candidates =
                BattleAiSanitizedNavBridge.CollectDistanceBandPathProgressCandidates(
                    context,
                    actor,
                    target,
                    minDistance: 0,
                    maxDistance: targetAttackRange,
                    currentTurnMoveBudget: moveBudget,
                    pathSearchBudget: pathSearchBudget,
                    out _
                );
            if (candidates.Count == 0)
                EnemyAiActionHelper.TraceAddBlockReason(trace, "no_path_to_attack_range");
            BattleAiDecision targetDecision = EvaluateTargetCandidates(
                context,
                actor,
                target,
                routes,
                candidates,
                trace
            );
            if (targetDecision != null)
            {
                EnemyAiActionHelper.FinalizeActionTrace(context, trace, targetDecision);
                return targetDecision;
            }
        }
        return Fail(context, trace, "no_executable_approach");
    }

    private static int ResolveEffectiveAttackRangeForTarget(
        BattleUnitState actor,
        BattleUnitState target,
        IReadOnlyList<AttackRoute> routes
    )
    {
        int bestRange = -1;
        foreach (AttackRoute route in routes)
        {
            if (HasEffectiveDirectDamage(actor, target, route))
            {
                bestRange = Math.Max(bestRange, route.Range);
            }
        }
        return bestRange;
    }

    private static BattleAiDecision EvaluateTargetCandidates(
        BattleAiContext context,
        BattleUnitState actor,
        BattleUnitState focusTarget,
        IReadOnlyList<AttackRoute> routes,
        IReadOnlyList<BattleAiSanitizedNavBridge.DistanceBandApproachCandidate> candidates,
        AiActionTrace trace
    )
    {
        var orderedCandidates = new List<
            BattleAiSanitizedNavBridge.DistanceBandApproachCandidate
        >(candidates ?? Array.Empty<BattleAiSanitizedNavBridge.DistanceBandApproachCandidate>());
        orderedCandidates.Sort(CompareApproachCandidates);
        var evaluatedDestinations = new HashSet<Vector2I>();

        foreach (
            BattleAiSanitizedNavBridge.DistanceBandApproachCandidate candidate in
                orderedCandidates
        )
        {
            Vector2I destination = candidate.DestinationCoord;
            Vector2I landing = candidate.CurrentTurnLandingCoord;
            if (
                landing == actor.GetAnchorCoord()
                || candidate.CurrentTurnMoveCost <= 0
                || !evaluatedDestinations.Add(destination)
            )
            {
                continue;
            }

            if (
                TryResolveProjectedUnitRoute(
                    context,
                    actor,
                    focusTarget,
                    destination,
                    routes,
                    out AttackRoute unitRoute
                )
            )
            {
                BattleAiDecision unitApproach = BuildApproachMoveDecision(
                    context,
                    actor,
                    focusTarget,
                    candidate,
                    unitRoute.Range,
                    "fallback_hostile_unit_attack",
                    unitRoute.Entry.EntryRef.SkillId,
                    "",
                    trace
                );
                if (unitApproach != null)
                {
                    return unitApproach;
                }
            }

            if (!HasGroundRouteInRange(context, actor, focusTarget, destination, routes))
            {
                continue;
            }
            BattleAiDecision futureAttack = EvaluateDetachedGroundAttack(
                context,
                destination,
                focusTarget,
                routes
            );
            if (futureAttack?.command == null)
            {
                EnemyAiActionHelper.TraceAddBlockReason(trace, "no_projected_ground_attack");
                futureAttack?.ClearOwnedRuntimeReferences();
                continue;
            }
            try
            {
                BattleAiScoreInput futureScore = futureAttack.score_input
                    ?? futureAttack.skill_score_input;
                if (
                    futureScore == null
                    || futureScore.estimated_enemy_damage <= 0
                    || futureScore.effective_target_count <= 0
                    || !TargetsUnit(futureScore, focusTarget.unit_id)
                )
                {
                    EnemyAiActionHelper.TraceAddBlockReason(trace, "projected_attack_misses_focus");
                    continue;
                }

                int attackRange = ResolveFutureAttackRange(routes, futureAttack.command);
                StringName scoreBucketId = futureAttack.score_bucket_id;
                if (scoreBucketId == "")
                {
                    scoreBucketId = futureScore.score_bucket_id;
                }
                BattleAiDecision groundApproach = BuildApproachMoveDecision(
                    context,
                    actor,
                    focusTarget,
                    candidate,
                    attackRange,
                    futureAttack.action_id,
                    futureAttack.command.skill_id,
                    scoreBucketId,
                    trace
                );
                if (groundApproach != null)
                {
                    return groundApproach;
                }
            }
            finally
            {
                futureAttack.ClearOwnedRuntimeReferences();
            }
        }
        return null;
    }

    private static BattleAiDecision BuildApproachMoveDecision(
        BattleAiContext context,
        BattleUnitState actor,
        BattleUnitState focusTarget,
        BattleAiSanitizedNavBridge.DistanceBandApproachCandidate candidate,
        int attackRange,
        StringName futureActionId,
        StringName futureSkillId,
        StringName scoreBucketId,
        AiActionTrace trace
    )
    {
        EnemyAiActionHelper.TraceCountIncrement(trace, "evaluation_count");
        Vector2I landing = candidate.CurrentTurnLandingCoord;
        BattleCommand moveCommand = EnemyAiActionHelper.BuildMoveCommand(context, landing);
        BattlePreview movePreview = context.PreviewCommand(moveCommand);
        if (movePreview?.allowed != true || movePreview.resolved_anchor_coord != landing)
        {
            EnemyAiActionHelper.TraceCountIncrement(trace, "preview_reject_count");
            movePreview?.ReleaseHitPreview();
            return null;
        }

        var metadata = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["action_intent"] = BattleAiActionIntent.Offense,
            ["position_target_unit_id"] = focusTarget.unit_id,
            ["position_anchor_coord"] = landing,
            ["position_objective_kind"] = DistanceBandProgress,
            ["desired_min_distance"] = 0,
            ["desired_max_distance"] = Math.Max(attackRange, 0),
            ["action_base_score"] = 60,
        };
        BattleAiScoreInput moveScore = context.BuildActionScoreInputTyped(
            ActionKindMove,
            ActionId.ToString(),
            scoreBucketId,
            moveCommand,
            movePreview,
            metadata
        );
        if (moveScore == null)
        {
            EnemyAiActionHelper.TraceAddBlockReason(trace, "score_unavailable");
            movePreview.ReleaseHitPreview();
            return null;
        }
        if (trace != null)
        {
            EnemyAiActionHelper.TraceOfferCandidate(
                trace,
                EnemyAiActionHelper.BuildCandidateSummary(
                    $"approach_{landing.X}_{landing.Y}",
                    moveCommand,
                    moveScore,
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["focus_target_unit_id"] = focusTarget.unit_id,
                        ["projected_attack_destination"] = candidate.DestinationCoord,
                        ["future_action_id"] = futureActionId,
                        ["future_skill_id"] = futureSkillId,
                        ["path_cost"] = candidate.PathCost,
                        ["path_length"] = candidate.PathLength,
                        ["current_turn_landing_coord"] = landing,
                    }
                )
            );
        }
        StringName safetyRejection = BattleAiSafetyGate.GetRejectionReason(moveScore);
        if (safetyRejection != "")
        {
            EnemyAiActionHelper.TraceAddBlockReason(
                trace,
                $"safety_{safetyRejection}"
            );
            movePreview.ReleaseHitPreview();
            return null;
        }
        return EnemyAiActionHelper.CreateScoredDecision(
            ActionId,
            scoreBucketId,
            moveCommand,
            moveScore,
            $"{actor.display_name} 向 {focusTarget.display_name} 持续接敌，预计在 {candidate.DestinationCoord} 使用 {futureSkillId} 发起攻击。"
        );
    }

    private static List<AttackRoute> CollectAttackRoutes(
        BattleAiContext context,
        BattleAiTypedActionHelper helper
    )
    {
        var routes = new List<AttackRoute>();
        foreach (
            BattleAvailableSkillEntry entry in helper.ResolveAvailableSkillEntries(
                context,
                Array.Empty<StringName>()
            )
        )
        {
            SkillDefinition skill = helper.GetSkillDefinition(context, entry);
            CombatSkillDefinition combat = skill?.CombatProfile;
            if (
                combat == null
                || !BattleAiHostileAttackPolicy.IsSupportedHostileAttackSkill(
                    skill,
                    entry.SkillLevel
                )
                || BattleSkillCastBlockReasonKinds.IsBlocked(
                    helper.GetSkillCastBlockReason(context, skill, entry)
                )
            )
            {
                continue;
            }

            BattleTargetMode targetMode = combat.TargetModeKind;
            if (targetMode != BattleTargetMode.Unit && targetMode != BattleTargetMode.Ground)
            {
                continue;
            }
            int range = BattleRangeService.GetEffectiveSkillRange(
                context.unit_state,
                skill,
                entry.SkillLevel,
                context.skill_catalog
            );
            routes.Add(new AttackRoute(entry, skill, Math.Max(range, 0), targetMode));
        }
        return routes;
    }

    private static bool TryResolveProjectedUnitRoute(
        BattleAiContext context,
        BattleUnitState actor,
        BattleUnitState target,
        Vector2I destination,
        IReadOnlyList<AttackRoute> routes,
        out AttackRoute resolvedRoute
    )
    {
        resolvedRoute = null;
        if (context.projected_skill_target_allowed_callback == null)
        {
            return false;
        }
        int distance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
            context,
            actor,
            destination,
            target
        );
        BattleUnitState projectedActor = null;
        foreach (AttackRoute route in routes)
        {
            if (route.TargetMode != BattleTargetMode.Unit || distance > route.Range)
            {
                continue;
            }
            projectedActor ??= BattleRearAttackRules.ProjectSource(actor, destination);
            if (
                context.projected_skill_target_allowed_callback.Invoke(
                    projectedActor,
                    target,
                    route.Skill
                )
                && HasEffectiveDirectDamage(actor, target, route)
            )
            {
                resolvedRoute = route;
                return true;
            }
        }
        return false;
    }

    private static bool HasGroundRouteInRange(
        BattleAiContext context,
        BattleUnitState actor,
        BattleUnitState target,
        Vector2I destination,
        IReadOnlyList<AttackRoute> routes
    )
    {
        int distance = BattleAiActionEvaluatorUtilities.DistanceFromAnchorToUnit(
            context,
            actor,
            destination,
            target
        );
        foreach (AttackRoute route in routes)
        {
            if (
                route.TargetMode == BattleTargetMode.Ground
                && distance <= route.Range
                && HasEffectiveDirectDamage(actor, target, route)
            )
            {
                // The projected target callback is intentionally unit-route-only: it validates
                // a source/target unit pair and cannot prove that a ground command's coord set is
                // legal. The caller already dedupes and path-orders destinations, so let the
                // lazy detached ground evaluator below own coord shape, LOS and canonical preview.
                return true;
            }
        }
        return false;
    }

    private static BattleAiDecision EvaluateDetachedGroundAttack(
        BattleAiContext source,
        Vector2I attackAnchor,
        BattleUnitState requiredTarget,
        IReadOnlyList<AttackRoute> routes
    )
    {
        SanitizedBattleView sourceView = BattleAiSanitizedNavBridge.GetSanitizedView(source);
        (SanitizedBattleView detachedView, BattleUnitState detachedActor) =
            BattleAiSanitizedBridge.CreateDetachedBranch(sourceView, requiredTarget);
        if (!detachedView.IsValid || detachedActor == null)
        {
            return null;
        }
        if (
            !BattleAiSanitizedNavBridge.PlaceDetachedUnitForPreview(
                detachedView,
                source.grid_service,
                detachedActor,
                attackAnchor
            )
            || !BattleAiSanitizedBridge.TryGetUnit(
                detachedView,
                requiredTarget.unit_id,
                out BattleUnitState detachedTarget
            )
        )
        {
            return null;
        }

        var detachedContext = new BattleAiContext();
        try
        {
            detachedContext.ResetForDecision(
                detachedView,
                source.grid_service,
                actionPlan: null,
                source.GetSkillDefinitionIndexTyped(),
                traceEnabled: false,
                source.skill_catalog,
                source.GetBarrierProfileDefinitionIndexTyped(),
                source.GetEquipmentAbilityBindingIndexTyped(),
                source.GetItemDefinitionIndexTyped(),
                source.basic_attack_skill_id
            );
            detachedContext.active_score_profile = source.active_score_profile;
            detachedContext.skill_score_input_callback = source.skill_score_input_callback;
            detachedContext.action_score_input_callback = source.action_score_input_callback;
            detachedContext.skill_cast_block_reason_callback = source.skill_cast_block_reason_callback;
            detachedContext.projected_skill_target_allowed_callback =
                source.projected_skill_target_allowed_callback;
            detachedContext.equipment_spell_option_callback =
                source.equipment_spell_option_callback;
            detachedContext.equipment_spell_cast_callback = source.equipment_spell_cast_callback;
            detachedContext.equipment_ranged_augment_options_callback =
                source.equipment_ranged_augment_options_callback;
            detachedContext.equipment_ranged_scatter_target_allowed_callback =
                source.equipment_ranged_scatter_target_allowed_callback;
            detachedContext.RestrictedSkillEntryId = source.RestrictedSkillEntryId;
            detachedContext.preview_command_callback = command =>
                source.PreviewDetachedCommand(detachedView, command);

            var skillIds = new List<StringName>();
            var seenSkillIds = new HashSet<StringName>();
            foreach (AttackRoute route in routes)
            {
                if (
                    route.TargetMode == BattleTargetMode.Ground
                    && seenSkillIds.Add(route.Entry.EntryRef.SkillId)
                )
                {
                    skillIds.Add(route.Entry.EntryRef.SkillId);
                }
            }
            if (skillIds.Count == 0)
            {
                return null;
            }
            var action = new UseGroundSkillActionDefinition(
                "fallback_hostile_ground_attack",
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
                EnemyAiDistanceReferences.ToStringName(
                    EnemyAiDistanceReference.TargetCoord
                )
            );
            return new BattleAiGroundSkillActionEvaluator().EvaluateAgainstTargetCoords(
                action,
                detachedContext,
                detachedTarget.GetOccupiedCoordsReadViewTyped()
            );
        }
        finally
        {
            detachedContext.DisposeRuntime();
        }
    }

    private static bool HasEffectiveDirectDamage(
        BattleUnitState actor,
        BattleUnitState target,
        AttackRoute route
    )
    {
        CombatSkillDefinition combat = route?.Skill?.CombatProfile;
        if (actor == null || target == null || combat == null || route.Entry == null)
        {
            return false;
        }
        if (HasEffectiveDamageEffect(actor, target, route.Skill, route.Entry.SkillLevel, combat.EffectDefinitions))
        {
            return true;
        }
        foreach (CombatCastVariantDefinition variant in combat.CastVariants)
        {
            if (
                variant != null
                && variant.MinSkillLevel <= route.Entry.SkillLevel
                && HasEffectiveDamageEffect(
                    actor,
                    target,
                    route.Skill,
                    route.Entry.SkillLevel,
                    variant.EffectDefinitions
                )
            )
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasEffectiveDamageEffect(
        BattleUnitState actor,
        BattleUnitState target,
        SkillDefinition skill,
        int skillLevel,
        IEnumerable<CombatEffectDefinition> effects
    )
    {
        foreach (CombatEffectDefinition effect in effects ?? Array.Empty<CombatEffectDefinition>())
        {
            if (
                !BattleAiHostileAttackPolicy.IsHostileDamageEffect(
                    skill,
                    effect,
                    skillLevel
                )
            )
            {
                continue;
            }
            StringName damageTag = effect.UseWeaponPhysicalDamageTag
                ? actor.GetWeaponProjectionReadViewTyped().Values.PhysicalDamageTag
                : effect.DamageTag;
            if (
                damageTag == ""
                || target.GetDamageResistanceTyped(damageTag, "") != "immune"
                || BypassesImmunity(effect, damageTag)
            )
            {
                return true;
            }
        }
        return false;
    }

    private static bool BypassesImmunity(
        CombatEffectDefinition effect,
        StringName damageTag
    )
    {
        bool bypassesTag = false;
        foreach (StringName bypassTag in effect?.MitigationBypassDamageTags ?? Array.Empty<StringName>())
        {
            if (bypassTag == damageTag)
            {
                bypassesTag = true;
                break;
            }
        }
        if (!bypassesTag)
        {
            return false;
        }
        foreach (StringName bypassTier in effect.MitigationBypassTiers ?? Array.Empty<StringName>())
        {
            if (bypassTier == "immune")
            {
                return true;
            }
        }
        return false;
    }

    private static bool TargetsUnit(BattleAiScoreInput scoreInput, StringName unitId)
    {
        IEnumerable<StringName> targetIds = scoreInput?.target_unit_ids
            ?? (IEnumerable<StringName>)Array.Empty<StringName>();
        foreach (StringName targetId in targetIds)
        {
            if (targetId == unitId)
            {
                return true;
            }
        }
        return false;
    }

    private static int CompareApproachCandidates(
        BattleAiSanitizedNavBridge.DistanceBandApproachCandidate left,
        BattleAiSanitizedNavBridge.DistanceBandApproachCandidate right
    )
    {
        int comparison = left.PathCost.CompareTo(right.PathCost);
        if (comparison != 0)
        {
            return comparison;
        }
        comparison = left.PathLength.CompareTo(right.PathLength);
        if (comparison != 0)
        {
            return comparison;
        }
        comparison = left.DestinationCoord.Y.CompareTo(right.DestinationCoord.Y);
        return comparison != 0
            ? comparison
            : left.DestinationCoord.X.CompareTo(right.DestinationCoord.X);
    }

    private static int ResolveFutureAttackRange(
        IReadOnlyList<AttackRoute> routes,
        BattleCommand futureCommand
    )
    {
        StringName skillEntryId = futureCommand?.skill_entry_id ?? "";
        StringName skillId = futureCommand?.skill_id ?? "";
        int best = 0;
        foreach (AttackRoute route in routes)
        {
            if (
                (skillEntryId != "" && route.Entry.EntryRef.SkillEntryId == skillEntryId)
                || (skillEntryId == "" && route.Entry.EntryRef.SkillId == skillId)
            )
            {
                best = Math.Max(best, route.Range);
            }
        }
        return best;
    }

    private static int BuildCompleteSingleTargetSearchBudget(Vector2I mapSize)
    {
        long area = (long)Math.Max(mapSize.X, 0) * Math.Max(mapSize.Y, 0);
        long perimeter = (long)Math.Max(mapSize.X, 0) + Math.Max(mapSize.Y, 0);
        return (int)Math.Min(Math.Max(area, perimeter), int.MaxValue);
    }

    private static BattleAiDecision Fail(
        BattleAiContext context,
        AiActionTrace trace,
        string reason
    )
    {
        EnemyAiActionHelper.TraceAddBlockReason(trace, reason);
        EnemyAiActionHelper.FinalizeActionTrace(context, trace);
        return null;
    }
}
