using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleAiChargeActionEvaluator
{
    private static readonly StringName EmptyStringName = "";
    private static readonly StringName ActionKindCharge = "charge";
    private static readonly Vector2I[] ChargeDirections =
    {
        Vector2I.Left,
        Vector2I.Right,
        Vector2I.Up,
        Vector2I.Down,
    };

    private readonly BattleAiTypedActionHelper _helper = new();

    private readonly struct ChargeTargetInfo
    {
        public readonly bool Valid;
        public readonly int Distance;
        public readonly Vector2I Direction;
        public readonly Vector2I PredictedAnchor;

        public ChargeTargetInfo(
            bool valid,
            int distance,
            Vector2I direction,
            Vector2I predictedAnchor
        )
        {
            Valid = valid;
            Distance = distance;
            Direction = direction;
            PredictedAnchor = predictedAnchor;
        }
    }

    internal BattleAiDecision Evaluate(
        UseChargeActionDefinition action,
        BattleAiContext context
    )
    {
        if (action == null || context?.unit_state == null)
            return null;

        AiActionTrace actionTrace = context.trace_enabled
            ? BeginActionTrace(
                action,
                context,
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["action_kind"] = ActionKindCharge.ToString(),
                    ["target_selector"] = action.TargetSelector.ToString(),
                }
            )
            : null;

        BattleAvailableSkillEntry skillEntry = ResolveSingleSkillEntry(context, action.SkillId);
        SkillDefinition skillDefinition = _helper.GetSkillDefinition(context, skillEntry);
        if (
            skillDefinition?.CombatProfile == null
            || skillDefinition.CombatProfile.TargetModeKind != BattleTargetMode.Ground
        )
        {
            TraceAddBlockReason(actionTrace, "invalid_charge_skill");
            FinalizeActionTrace(context, actionTrace);
            return null;
        }

        BattleSkillCastBlockReasonKind blockReason = _helper.GetSkillCastBlockReason(
            context,
            skillDefinition
        );
        if (BattleSkillCastBlockReasonKinds.IsBlocked(blockReason))
        {
            TraceAddBlockReason(
                actionTrace,
                BattleSkillCastBlockReasonKinds.ToTraceKey(blockReason)
            );
            FinalizeActionTrace(context, actionTrace);
            return null;
        }

        List<BattleUnitState> targets;
        using (new BattleAiTraceSpan("charge:sort_targets"))
        {
            targets = _helper.SortTargetUnits(
                context,
                "enemy",
                action.TargetSelector
            );
        }
        if (targets.Count == 0)
        {
            TraceAddBlockReason(actionTrace, "no_valid_targets");
            FinalizeActionTrace(context, actionTrace);
            return null;
        }

        BattleUnitState actor = context.unit_state;
        List<CombatCastVariantDefinition> groundOptions;
        using (new BattleAiTraceSpan("charge:get_ground_options"))
        {
            groundOptions = GetGroundOptionDefinitions(
                context,
                skillDefinition,
                skillEntry.SkillLevel
            );
        }
        bool onlyPureDisplacementCharge = HasOnlyPureDisplacementChargeVariants(groundOptions);
        foreach (BattleUnitState focusTarget in targets)
        {
            if (focusTarget == null)
                continue;
            int focusTargetDistance = DistanceBetweenUnits(context, actor, focusTarget);
            if (actionTrace != null)
            {
                actionTrace.Metadata["focus_target_distance"] = focusTargetDistance;
                actionTrace.Metadata["minimum_charge_move_distance"] =
                    action.MinimumChargeMoveDistance;
            }
            BattleAiDecision bestDecision = null;
            BattleAiScoreInput bestScoreInput = null;
            int bestFallbackScore = -999999;
            var chargeInfoCache = new Dictionary<Vector2I, ChargeTargetInfo>();
            var focusDistanceByAnchor = new Dictionary<Vector2I, int>();

            ChargeTargetInfo ResolveChargeInfo(Vector2I targetCoord)
            {
                if (chargeInfoCache.TryGetValue(targetCoord, out ChargeTargetInfo cachedInfo))
                    return cachedInfo;
                ChargeTargetInfo resolvedInfo = ResolveChargeTargetInfo(actor, targetCoord);
                chargeInfoCache[targetCoord] = resolvedInfo;
                return resolvedInfo;
            }

            int DistanceFromAnchorToFocus(Vector2I anchorCoord)
            {
                if (focusDistanceByAnchor.TryGetValue(anchorCoord, out int cachedDistance))
                    return cachedDistance;
                int distance = DistanceFromAnchorToUnit(context, actor, anchorCoord, focusTarget);
                focusDistanceByAnchor[anchorCoord] = distance;
                return distance;
            }

            foreach (CombatCastVariantDefinition castVariant in groundOptions)
            {
                if (castVariant == null || !IsChargeOption(castVariant))
                    continue;

                string variantLabel = EnemyAiActionHelper.FormatSkillVariantLabel(
                    skillDefinition,
                    castVariant
                );
                using BattleAiTraceSpan variantTrace = new("charge:evaluate_variant");
                foreach (Vector2I targetCoord in EnumerateChargeTargetCoords(
                    context,
                    actor,
                    castVariant,
                    BattleRangeService.ResolveConfiguredSkillRange(
                        actor,
                        skillDefinition,
                        skillEntry.SkillLevel
                    ) + BattleEquipmentChargeRangeRules.ResolveBonus(
                        actor,
                        context.GetEquipmentAbilityBindingIndexTyped()
                    )
                ))
                {
                    TraceCountIncrement(actionTrace, "evaluation_count", 1);
                    ChargeTargetInfo chargeInfo = ResolveChargeInfo(targetCoord);
                    if (!chargeInfo.Valid)
                        continue;

                    int predictedDistance = DistanceFromAnchorToFocus(chargeInfo.PredictedAnchor);
                    if (predictedDistance >= focusTargetDistance)
                    {
                        TraceAddBlockReason(actionTrace, "charge_does_not_close_focus_target");
                        continue;
                    }

                    string shortBlock = ResolveShortChargeBlockReason(
                        action,
                        context,
                        chargeInfo.PredictedAnchor,
                        chargeInfo.Distance,
                        focusTargetDistance
                    );
                    if (shortBlock.Length > 0)
                    {
                        TraceAddBlockReason(actionTrace, shortBlock);
                        continue;
                    }

                    BattleCommand command = BuildGroundSkillCommand(
                        context,
                        skillEntry,
                        castVariant.VariantId,
                        new[] { targetCoord }
                    );
                    BattlePreview preview;
                    using (new BattleAiTraceSpan("charge:formal_preview"))
                        preview = context.PreviewCommand(command);
                    preview ??= BuildFastChargePreview(command, chargeInfo, targetCoord);
                    if (preview?.allowed != true)
                    {
                        TraceCountIncrement(actionTrace, "preview_reject_count", 1);
                        continue;
                    }

                    Vector2I resolvedAnchor = preview.resolved_anchor_coord;
                    if (resolvedAnchor == new Vector2I(-1, -1))
                        resolvedAnchor = actor.GetAnchorCoord();
                    int resolvedDistance = DistanceFromAnchorToFocus(resolvedAnchor);
                    int resolvedMoveDistance =
                        context.grid_service?.GetDistance(
                            actor.GetAnchorCoord(),
                            resolvedAnchor
                        ) ?? 0;
                    string resolvedShortBlock = ResolveShortChargeBlockReason(
                        action,
                        context,
                        resolvedAnchor,
                        resolvedMoveDistance,
                        focusTargetDistance
                    );
                    if (resolvedShortBlock.Length > 0)
                    {
                        TraceAddBlockReason(actionTrace, resolvedShortBlock);
                        continue;
                    }

                    BattleAiScoreInput scoreInput;
                    using (new BattleAiTraceSpan("charge:formal_score_input"))
                    {
                        scoreInput = BuildChargeScoreInput(
                            action,
                            context,
                            skillDefinition,
                            command,
                            preview,
                            castVariant,
                            focusTarget,
                            resolvedAnchor,
                            resolvedMoveDistance,
                            variantLabel
                        );
                    }
                    if (actionTrace != null)
                    {
                        TraceOfferCandidate(
                            actionTrace,
                            EnemyAiActionHelper.BuildCandidateSummary(
                                $"{variantLabel}->{focusTarget.display_name}",
                                command,
                                scoreInput,
                                new Dictionary<string, object>(StringComparer.Ordinal)
                                {
                                    ["resolved_anchor_coord"] = resolvedAnchor,
                                    ["resolved_distance"] = resolvedDistance,
                                    ["resolved_move_distance"] = resolvedMoveDistance,
                                }
                            )
                        );
                    }

                    if (scoreInput != null)
                    {
                        if (!BattleAiDecisionEngine.IsBetterScoreInputTyped(scoreInput, bestScoreInput))
                            continue;
                        bestScoreInput = scoreInput;
                        bestDecision = EnemyAiActionHelper.CreateScoredDecision(
                            action.ActionId,
                            action.ScoreBucketId,
                            command,
                            scoreInput,
                            $"{actor.display_name} 准备用冲锋逼近 {focusTarget.display_name}（评分 {ScoreTotal(scoreInput)}）。"
                        );
                        continue;
                    }

                    int movedDistance =
                        context.grid_service?.GetDistance(
                            actor.GetAnchorCoord(),
                            resolvedAnchor
                        ) ?? 0;
                    int fallbackScore = 1000 - resolvedDistance * 100 + movedDistance;
                    if (fallbackScore <= bestFallbackScore)
                        continue;
                    bestFallbackScore = fallbackScore;
                    bestDecision = EnemyAiActionHelper.CreateDecision(
                        action.ActionId,
                        action.ScoreBucketId,
                        command,
                        $"{actor.display_name} 准备用冲锋逼近 {focusTarget.display_name}。"
                    );
                }
            }

            if (bestDecision != null)
            {
                FinalizeActionTrace(context, actionTrace, bestDecision);
                return bestDecision;
            }
            if (
                onlyPureDisplacementCharge
                && action.MinimumChargeMoveDistance > 1
                && focusTargetDistance <= action.MinimumChargeMoveDistance
                && CanEngagePrimaryTargetWithNormalMove(context, actor, focusTarget)
            )
            {
                TraceAddBlockReason(actionTrace, "primary_target_engageable_by_normal_move");
                break;
            }
        }

        FinalizeActionTrace(context, actionTrace);
        return null;
    }

    private static IEnumerable<Vector2I> EnumerateChargeTargetCoords(
        BattleAiContext context,
        BattleUnitState unitState,
        CombatCastVariantDefinition castVariant,
        int maxDistance
    )
    {
        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        if (context?.grid_service == null || !view.IsValid || unitState == null || castVariant == null)
            yield break;

        maxDistance = Math.Max(maxDistance, 0);
        if (maxDistance <= 0)
            yield break;

        BattleUnitGeometryReadView geometry =
            unitState.GetGeometryReadViewTyped();
        int minX = geometry.AnchorCoord.X;
        int maxX =
            geometry.AnchorCoord.X + geometry.FootprintSize.X - 1;
        int minY = geometry.AnchorCoord.Y;
        int maxY =
            geometry.AnchorCoord.Y + geometry.FootprintSize.Y - 1;
        int anchorX = geometry.AnchorCoord.X;
        int anchorY = geometry.AnchorCoord.Y;

        foreach (Vector2I direction in ChargeDirections)
        {
            for (int distance = 1; distance <= maxDistance; distance += 1)
            {
                Vector2I targetCoord = direction == Vector2I.Left
                    ? new Vector2I(minX - distance, anchorY)
                    : direction == Vector2I.Right
                        ? new Vector2I(maxX + distance, anchorY)
                        : direction == Vector2I.Up
                            ? new Vector2I(anchorX, minY - distance)
                            : new Vector2I(anchorX, maxY + distance);
                if (BattleAiSanitizedEvalBridge.IsInside(view, context.grid_service, targetCoord))
                    yield return targetCoord;
            }
        }
    }

    private static ChargeTargetInfo ResolveChargeTargetInfo(BattleUnitState unitState, Vector2I targetCoord)
    {
        if (unitState == null)
            return new ChargeTargetInfo(false, 0, Vector2I.Zero, new Vector2I(-1, -1));

        BattleUnitGeometryReadView geometry =
            unitState.GetGeometryReadViewTyped();
        int minX = geometry.AnchorCoord.X;
        int maxX =
            geometry.AnchorCoord.X + geometry.FootprintSize.X - 1;
        int minY = geometry.AnchorCoord.Y;
        int maxY =
            geometry.AnchorCoord.Y + geometry.FootprintSize.Y - 1;
        if (targetCoord.Y >= minY && targetCoord.Y <= maxY)
        {
            if (targetCoord.X < minX)
            {
                int leftDistance = minX - targetCoord.X;
                return new ChargeTargetInfo(
                    true,
                    leftDistance,
                    Vector2I.Left,
                    geometry.AnchorCoord + Vector2I.Left * leftDistance
                );
            }
            if (targetCoord.X > maxX)
            {
                int rightDistance = targetCoord.X - maxX;
                return new ChargeTargetInfo(
                    true,
                    rightDistance,
                    Vector2I.Right,
                    geometry.AnchorCoord + Vector2I.Right * rightDistance
                );
            }
        }
        if (targetCoord.X >= minX && targetCoord.X <= maxX)
        {
            if (targetCoord.Y < minY)
            {
                int upDistance = minY - targetCoord.Y;
                return new ChargeTargetInfo(
                    true,
                    upDistance,
                    Vector2I.Up,
                    geometry.AnchorCoord + Vector2I.Up * upDistance
                );
            }
            if (targetCoord.Y > maxY)
            {
                int downDistance = targetCoord.Y - maxY;
                return new ChargeTargetInfo(
                    true,
                    downDistance,
                    Vector2I.Down,
                    geometry.AnchorCoord + Vector2I.Down * downDistance
                );
            }
        }
        return new ChargeTargetInfo(false, 0, Vector2I.Zero, new Vector2I(-1, -1));
    }

    private static BattlePreview BuildFastChargePreview(
        BattleCommand command,
        ChargeTargetInfo chargeInfo,
        Vector2I targetCoord
    )
    {
        var preview = new BattlePreview
        {
            allowed = command != null
                && chargeInfo.Valid
                && chargeInfo.PredictedAnchor != new Vector2I(-1, -1),
            resolved_anchor_coord = chargeInfo.PredictedAnchor,
            move_cost = Math.Max(chargeInfo.Distance, 0),
        };
        if (preview.allowed)
            preview.AddTargetCoord(targetCoord);
        return preview;
    }

    private static BattleAiScoreInput BuildChargeScoreInput(
        UseChargeActionDefinition action,
        BattleAiContext context,
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattlePreview preview,
        CombatCastVariantDefinition castVariant,
        BattleUnitState focusTarget,
        Vector2I resolvedAnchor,
        int resolvedMoveDistance,
        string variantLabel
    )
    {
        int chargeBaseScore = 20 + Math.Max(resolvedMoveDistance - 1, 0) * 8;
        return BuildSkillScoreInput(
            action,
            context,
            skillDefinition,
            command,
            preview,
            castVariant?.EffectDefinitions,
            new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["action_kind"] = "move",
                ["action_base_score"] = chargeBaseScore,
                ["position_target_unit_id"] = focusTarget?.unit_id ?? EmptyStringName,
                ["position_anchor_coord"] = resolvedAnchor,
                ["desired_min_distance"] = 1,
                ["desired_max_distance"] = 1,
                ["action_label"] = variantLabel ?? "",
            }
        );
    }

    private static string ResolveShortChargeBlockReason(
        UseChargeActionDefinition action,
        BattleAiContext context,
        Vector2I resolvedAnchor,
        int resolvedMoveDistance,
        int focusTargetDistance
    )
    {
        if (action.MinimumChargeMoveDistance <= 1)
            return "";
        if (focusTargetDistance <= action.MinimumChargeMoveDistance)
            return "target_distance_below_minimum_charge";
        if (resolvedMoveDistance > action.MinimumChargeMoveDistance)
            return "";
        BattleUnitState actor = context?.unit_state;
        if (actor == null || resolvedAnchor == actor.GetAnchorCoord())
            return "";
        return "short_charge_below_minimum";
    }

    private static List<CombatCastVariantDefinition> GetGroundOptionDefinitions(
        BattleAiContext context,
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        var options = new List<CombatCastVariantDefinition>();
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null || combatProfile.TargetModeKind != BattleTargetMode.Ground)
            return options;
        if (combatProfile.CastVariants.Count == 0)
        {
            options.Add(BuildImplicitGroundOptionDefinition(skillDefinition));
            return options;
        }

        SkillEffectiveCombatDefinition effectiveDefinition =
            context?.skill_catalog?.GetEffectiveCombatDefinition(skillDefinition.SkillId, skillLevel)
            ?? SkillEffectiveCombatDefinition.BuildUncached(skillDefinition, skillLevel);
        foreach (CombatCastVariantDefinition castVariant in effectiveDefinition.UnlockedCastVariants)
        {
            if (castVariant != null)
                options.Add(castVariant);
        }
        return options;
    }

    private BattleAvailableSkillEntry ResolveSingleSkillEntry(
        BattleAiContext context,
        StringName skillId
    )
    {
        List<BattleAvailableSkillEntry> entries = _helper.ResolveAvailableSkillEntries(
            context,
            new[] { skillId }
        );
        return entries.Count > 0 ? entries[0] : null;
    }

    private static CombatCastVariantDefinition BuildImplicitGroundOptionDefinition(
        SkillDefinition skillDefinition
    )
    {
        StringName skillId = ProgressionDataUtils.to_string_name(
            skillDefinition?.SkillId ?? EmptyStringName
        );
        CombatSkillDefinition profile = skillDefinition?.CombatProfile;
        return new CombatCastVariantDefinition(
            "",
            "",
            "",
            0,
            BattleTypedNames.ToStringName(BattleTargetMode.Ground),
            CombatSkillTargetingContentRules.ToFootprintPatternId(
                CombatCastFootprintPattern.Single
            ),
            1,
            Array.Empty<StringName>(),
            profile?.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>(),
            null
        );
    }

    private static bool IsChargeOption(CombatCastVariantDefinition castVariant)
    {
        if (castVariant == null)
            return false;
        foreach (
            CombatEffectDefinition effectDefinition in castVariant.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition != null && effectDefinition.EffectKind == BattleEffectKind.Charge)
                return true;
        }
        return false;
    }

    private static bool IsPureDisplacementChargeVariant(CombatCastVariantDefinition castVariant)
    {
        if (castVariant == null)
            return false;
        bool hasCharge = false;
        foreach (
            CombatEffectDefinition effectDefinition in castVariant.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effectDefinition == null)
                continue;
            if (effectDefinition.EffectKind != BattleEffectKind.Charge)
                return false;
            hasCharge = true;
        }
        return hasCharge;
    }

    private static bool HasOnlyPureDisplacementChargeVariants(
        IReadOnlyList<CombatCastVariantDefinition> groundOptions
    )
    {
        if (groundOptions == null || groundOptions.Count == 0)
            return false;
        bool hasAnyChargeVariant = false;
        foreach (CombatCastVariantDefinition castVariant in groundOptions)
        {
            if (castVariant == null || !IsChargeOption(castVariant))
                continue;
            hasAnyChargeVariant = true;
            if (!IsPureDisplacementChargeVariant(castVariant))
                return false;
        }
        return hasAnyChargeVariant;
    }

    private bool CanEngagePrimaryTargetWithNormalMove(
        BattleAiContext context,
        BattleUnitState actor,
        BattleUnitState focusTarget
    )
    {
        if (context == null || actor == null || focusTarget == null || !focusTarget.IsAlive())
            return false;
        if (!CurrentStateHasMoveToRangeAction(context, actor))
            return false;

        int moveBudget = BattleAiActionEvaluatorUtilities.ResolveCurrentMoveBudget(actor);
        if (
            moveBudget <= 0
            || BattleAiActionEvaluatorUtilities.IsUnitMovementBlocked(context, actor)
        )
        {
            return false;
        }

        if (
            actor.GetCurrentAp() <= 0
            || actor.IsTurnCastingExhaustedTyped()
            || BattleStatusSemanticTable.HasSkipTurnControl(actor)
        )
        {
            return false;
        }

        SanitizedBattleView view = BattleAiSanitizedEvalBridge.ResolveSanitizedView(context);
        BattleGridService grid = context.grid_service;
        if (!view.IsValid || grid == null)
            return false;

        List<(SkillDefinition Skill, int Range)> eligibleSkills =
            CollectEligibleHostileUnitSkills(context, actor, focusTarget, out int maxSkillRange);
        if (eligibleSkills.Count == 0 || maxSkillRange < 0)
            return false;

        Dictionary<Vector2I, int> reachableCosts =
            BattleAiSanitizedNavBridge.CollectReachableAnchorCosts(
                context,
                actor,
                moveBudget,
                includeOrigin: false
            );
        if (reachableCosts.Count == 0)
            return false;

        HashSet<Vector2I> barrierFreeAnchors = null;
        if (view.LayeredBarrierFieldCount > 0)
        {
            barrierFreeAnchors = CollectBarrierFreeReachableAnchors(
                context,
                view,
                grid,
                actor,
                moveBudget,
                reachableCosts
            );
            if (barrierFreeAnchors.Count == 0)
                return false;
        }

        bool hasMovePreviewPort =
            context.PreviewPort != null || context.preview_command_callback != null;
        foreach (
            KeyValuePair<Vector2I, int> entry in
                BattleAiActionEvaluatorUtilities.SortReachableAnchorCosts(reachableCosts)
        )
        {
            Vector2I landingCoord = entry.Key;
            if (barrierFreeAnchors != null && !barrierFreeAnchors.Contains(landingCoord))
                continue;

            int postMoveDistance = DistanceFromAnchorToUnit(
                context,
                actor,
                landingCoord,
                focusTarget
            );
            if (postMoveDistance > maxSkillRange)
                continue;

            if (view.LayeredBarrierFieldCount > 0 && hasMovePreviewPort)
            {
                BattleCommand moveCommand = EnemyAiActionHelper.BuildMoveCommand(
                    context,
                    landingCoord
                );
                BattlePreview movePreview = null;
                try
                {
                    movePreview = context.PreviewCommand(moveCommand);
                    if (
                        movePreview?.allowed != true
                        || movePreview.resolved_anchor_coord != landingCoord
                    )
                    {
                        continue;
                    }
                }
                finally
                {
                    movePreview?.ReleaseHitPreview();
                }
            }

            BattleUnitState projectedActor = BattleRearAttackRules.ProjectSource(
                actor,
                landingCoord
            );
            foreach ((SkillDefinition candidateSkill, int candidateRange) in eligibleSkills)
            {
                if (postMoveDistance > candidateRange)
                    continue;
                bool attackAllowed = context.projected_skill_target_allowed_callback != null
                    ? context.projected_skill_target_allowed_callback.Invoke(
                        projectedActor,
                        focusTarget,
                        candidateSkill
                    )
                    : BattleAiSanitizedEvalBridge.CanTarget(
                        view,
                        grid,
                        projectedActor,
                        focusTarget
                    )
                        && (
                            view.LayeredBarrierFieldCount == 0
                            || !BattleAiSanitizedRulesBridge.HasActiveBarrierBoundaryBetween(
                                view,
                                grid,
                                landingCoord,
                                focusTarget.GetAnchorCoord()
                            )
                        );
                if (attackAllowed)
                    return true;
            }
        }
        return false;
    }

    private static bool CurrentStateHasMoveToRangeAction(
        BattleAiContext context,
        BattleUnitState actor
    )
    {
        if (context?.runtime_action_plan == null)
            return true;
        Dictionary<string, object> currentMetadata = context.MergeCurrentActionMetadataTyped(null);
        StringName stateId = ReadMetadataStringName(currentMetadata, "state_id", EmptyStringName);
        if (IsEmptyStringName(stateId))
            stateId = actor?.ai_state_id ?? EmptyStringName;
        if (IsEmptyStringName(stateId))
            return true;
        IReadOnlyList<BattleAiRuntimeActionEntry> entries =
            context.GetRuntimeActionEntriesTyped(stateId);
        foreach (BattleAiRuntimeActionEntry entry in entries)
        {
            if (entry?.Action?.Kind == EnemyAiActionKind.MoveToRange)
                return true;
        }
        return false;
    }

    private List<(SkillDefinition Skill, int Range)> CollectEligibleHostileUnitSkills(
        BattleAiContext context,
        BattleUnitState actor,
        BattleUnitState focusTarget,
        out int maxSkillRange
    )
    {
        var eligible = new List<(SkillDefinition Skill, int Range)>();
        maxSkillRange = -1;
        var seenSkillIds = new HashSet<StringName>();
        bool madnessAnyTeam = actor.ai_blackboard?.madness_target_any_team == true;
        foreach (
            BattleAvailableSkillEntry entry in _helper.ResolveAvailableSkillEntries(
                context,
                Array.Empty<StringName>()
            )
        )
        {
            if (entry == null)
                continue;
            SkillDefinition skillDef = _helper.GetSkillDefinition(context, entry);
            CombatSkillDefinition combatProfile = skillDef?.CombatProfile;
            if (combatProfile == null || combatProfile.TargetModeKind != BattleTargetMode.Unit)
                continue;
            if (BattleTargetTeamRules.IsBeneficialFilter(combatProfile.TargetTeamFilter))
                continue;
            if (
                !BattleTargetTeamRules.IsUnitValidForFilter(
                    actor,
                    focusTarget,
                    combatProfile.TargetTeamFilter,
                    new BattleTargetTeamRules.TargetFilterOptions(
                        MadnessTargetAnyTeam: madnessAnyTeam
                    )
                )
            )
            {
                continue;
            }
            if (SkillHasChargeEffect(context, skillDef, entry.SkillLevel))
                continue;
            if (
                BattleSkillCastBlockReasonKinds.IsBlocked(
                    _helper.GetSkillCastBlockReason(context, skillDef, entry)
                )
            )
            {
                continue;
            }
            int skillRange = BattleRangeService.GetEffectiveSkillRange(
                actor,
                skillDef,
                entry.SkillLevel,
                context.skill_catalog
            );
            if (skillRange < 0)
                continue;
            if (!seenSkillIds.Add(skillDef.SkillId))
                continue;
            eligible.Add((skillDef, skillRange));
            if (skillRange > maxSkillRange)
                maxSkillRange = skillRange;
        }
        return eligible;
    }

    private static bool SkillHasChargeEffect(
        BattleAiContext context,
        SkillDefinition skillDefinition,
        int skillLevel
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
            return false;
        foreach (
            CombatEffectDefinition effect in combatProfile.EffectDefinitions
                ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (effect?.EffectKind == BattleEffectKind.Charge)
                return true;
        }
        if (combatProfile.CastVariants.Count == 0)
            return false;
        SkillEffectiveCombatDefinition effectiveDefinition =
            context?.skill_catalog?.GetEffectiveCombatDefinition(
                skillDefinition.SkillId,
                skillLevel
            ) ?? SkillEffectiveCombatDefinition.BuildUncached(skillDefinition, skillLevel);
        foreach (CombatCastVariantDefinition variant in effectiveDefinition.UnlockedCastVariants)
        {
            if (IsChargeOption(variant))
                return true;
        }
        return false;
    }

    private static HashSet<Vector2I> CollectBarrierFreeReachableAnchors(
        BattleAiContext context,
        SanitizedBattleView view,
        BattleGridService grid,
        BattleUnitState actor,
        int moveBudget,
        Dictionary<Vector2I, int> reachableCosts
    )
    {
        var allowed = new HashSet<Vector2I>();
        Vector2I origin = actor.GetAnchorCoord();
        var bestCosts = new Dictionary<Vector2I, int> { [origin] = 0 };
        var queue = new PriorityQueue<Vector2I, int>();
        queue.Enqueue(origin, 0);

        while (queue.TryDequeue(out Vector2I current, out int currentCost))
        {
            if (bestCosts.TryGetValue(current, out int recordedCost) && currentCost > recordedCost)
                continue;
            if (current != origin && reachableCosts.ContainsKey(current))
                allowed.Add(current);

            foreach (Vector2I direction in ChargeDirections)
            {
                Vector2I next = current + direction;
                if (!BattleAiSanitizedEvalBridge.IsInside(view, grid, next))
                    continue;
                if (
                    !BattleAiSanitizedGridBridge.CanUnitStepBetweenAnchors(
                        view,
                        grid,
                        actor,
                        current,
                        next
                    )
                )
                {
                    continue;
                }
                if (
                    BattleAiSanitizedRulesBridge.HasUnitBoundaryBarrier(
                        view,
                        grid,
                        actor,
                        current,
                        next
                    )
                )
                {
                    continue;
                }
                int stepCost = Math.Max(context.GetMoveCost(actor, current, next), 1);
                int nextCost = currentCost + stepCost;
                if (nextCost > moveBudget)
                    continue;
                if (bestCosts.TryGetValue(next, out int existingCost) && nextCost >= existingCost)
                    continue;
                bestCosts[next] = nextCost;
                queue.Enqueue(next, nextCost);
            }
        }
        return allowed;
    }

    private static bool IsEmptyStringName(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());

    private static BattleCommand BuildGroundSkillCommand(
        BattleAiContext context,
        BattleAvailableSkillEntry skillEntry,
        StringName skillVariantId,
        IEnumerable<Vector2I> targetCoords
    )
    {
        if (context?.unit_state == null || skillEntry == null)
            return null;
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = context.unit_state.unit_id,
            skill_entry_id = skillEntry.EntryRef.SkillEntryId,
            skill_id = skillEntry.EntryRef.SkillId,
            skill_variant_id = skillVariantId,
        };
        foreach (Vector2I coord in targetCoords ?? Array.Empty<Vector2I>())
        {
            command.AddTargetCoord(coord);
            if (command.target_coord == new Vector2I(-1, -1))
                command.target_coord = coord;
        }
        return command;
    }

    private static BattleAiScoreInput BuildSkillScoreInput(
        UseChargeActionDefinition action,
        BattleAiContext context,
        SkillDefinition skillDefinition,
        BattleCommand command,
        BattlePreview preview,
        IEnumerable<CombatEffectDefinition> effectDefinitions = null,
        IReadOnlyDictionary<string, object> metadata = null
    )
    {
        if (context == null || skillDefinition == null)
            return null;

        Dictionary<string, object> scoringMetadata = CloneMetadata(metadata);
        scoringMetadata["score_bucket_id"] = action.ScoreBucketId;
        scoringMetadata["action_kind"] = ReadMetadataStringName(
            scoringMetadata,
            "action_kind",
            new StringName("skill")
        );
        scoringMetadata["action_intent"] = ResolveMetadataActionIntent(
            scoringMetadata,
            ResolveDefaultSkillActionIntent(action, skillDefinition, effectDefinitions)
        );
        scoringMetadata["action_label"] = ReadMetadataString(
            scoringMetadata,
            "action_label",
            !string.IsNullOrEmpty(skillDefinition.DisplayName)
                ? skillDefinition.DisplayName
                : action.ActionId.ToString()
        );
        scoringMetadata = context.MergeCurrentActionMetadataTyped(scoringMetadata);
        scoringMetadata["score_bucket_id"] = ReadMetadataStringName(
            scoringMetadata,
            "score_bucket_id",
            action.ScoreBucketId
        );
        return context.BuildSkillScoreInputTyped(
            skillDefinition,
            command,
            preview,
            effectDefinitions,
            scoringMetadata
        );
    }

    private static StringName ResolveDefaultSkillActionIntent(
        UseChargeActionDefinition action,
        SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions
    )
    {
        if (
            BattleAiActionIntent.IsValid(action.ActionIntent)
            && action.ActionIntent != BattleAiActionIntent.Positioning
        )
        {
            return action.ActionIntent;
        }
        return BattleAiActionIntent.InferForSkill(skillDefinition, effectDefinitions);
    }

    private static StringName ResolveMetadataActionIntent(
        IReadOnlyDictionary<string, object> metadata,
        StringName fallback
    )
    {
        StringName metadataIntent = ReadMetadataStringName(metadata, "action_intent", "");
        if (BattleAiActionIntent.IsValid(metadataIntent))
            return metadataIntent;
        return BattleAiActionIntent.IsValid(fallback) ? fallback : "";
    }

    private static int DistanceBetweenUnits(
        BattleAiContext context,
        BattleUnitState firstUnit,
        BattleUnitState secondUnit
    )
    {
        return context?.grid_service != null
            ? context.grid_service.GetDistanceBetweenUnits(firstUnit, secondUnit)
            : 999999;
    }

    private static int DistanceFromAnchorToUnit(
        BattleAiContext context,
        BattleUnitState actor,
        Vector2I anchor,
        BattleUnitState target
    )
    {
        if (context?.grid_service == null || actor == null || target == null)
            return 999999;
        BattleGridService grid = context.grid_service;
        int bestDistance = 999999;
        foreach (
            Vector2I sourceCoord in grid.GetFootprintCoords(
                anchor,
                actor.GetFootprintSize()
            )
        )
            foreach (
                Vector2I targetCoord in target.GetOccupiedCoordsReadViewTyped()
            )
                bestDistance = Math.Min(bestDistance, grid.GetDistance(sourceCoord, targetCoord));
        return bestDistance;
    }

    private static AiActionTrace BeginActionTrace(
        UseChargeActionDefinition action,
        BattleAiContext context,
        IReadOnlyDictionary<string, object> metadata
    )
    {
        Dictionary<string, object> traceMetadata =
            context != null ? context.MergeCurrentActionMetadataTyped(metadata) : CloneMetadata(metadata);
        StringName scoreBucketId = ReadMetadataStringName(
            traceMetadata,
            "score_bucket_id",
            action?.ScoreBucketId ?? EmptyStringName
        );
        return EnemyAiActionHelper.BeginActionTrace(
            action?.ActionId ?? EmptyStringName,
            scoreBucketId,
            context,
            traceMetadata
        );
    }

    private static void TraceCountIncrement(
        AiActionTrace actionTrace,
        string key,
        int amount = 1
    ) => EnemyAiActionHelper.TraceCountIncrement(actionTrace, key, amount);

    private static void TraceAddBlockReason(AiActionTrace actionTrace, string reasonKey) =>
        EnemyAiActionHelper.TraceAddBlockReason(actionTrace, reasonKey);

    private static void TraceOfferCandidate(
        AiActionTrace actionTrace,
        AiCandidateSummary candidateSummary
    ) => EnemyAiActionHelper.TraceOfferCandidate(actionTrace, candidateSummary, 5);

    private static StringName FinalizeActionTrace(
        BattleAiContext context,
        AiActionTrace actionTrace,
        BattleAiDecision bestDecision = null
    ) => EnemyAiActionHelper.FinalizeActionTrace(context, actionTrace, bestDecision);

    private static Dictionary<string, object> CloneMetadata(
        IReadOnlyDictionary<string, object> source
    )
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (source == null)
            return result;
        foreach (KeyValuePair<string, object> entry in source)
        {
            if (!string.IsNullOrEmpty(entry.Key))
                result[entry.Key] = entry.Value;
        }
        return result;
    }

    private static StringName ReadMetadataStringName(
        IReadOnlyDictionary<string, object> source,
        string key,
        StringName fallback = default
    )
    {
        if (
            source == null
            || string.IsNullOrEmpty(key)
            || !source.TryGetValue(key, out object value)
            || value == null
        )
        {
            return fallback;
        }
        return value switch
        {
            StringName stringName => stringName,
            string text when !string.IsNullOrEmpty(text) => new StringName(text),
            Variant variant when variant.VariantType == Variant.Type.StringName =>
                variant.AsStringName(),
            Variant variant when variant.VariantType == Variant.Type.String =>
                new StringName(variant.AsString()),
            _ => fallback,
        };
    }

    private static string ReadMetadataString(
        IReadOnlyDictionary<string, object> source,
        string key,
        string fallback = ""
    )
    {
        if (
            source == null
            || string.IsNullOrEmpty(key)
            || !source.TryGetValue(key, out object value)
            || value == null
        )
        {
            return fallback;
        }
        return value switch
        {
            string text => text,
            StringName stringName => stringName.ToString(),
            Variant variant when variant.VariantType == Variant.Type.String => variant.AsString(),
            Variant variant when variant.VariantType == Variant.Type.StringName =>
                variant.AsStringName().ToString(),
            _ => value.ToString() ?? fallback,
        };
    }

    private static int ScoreTotal(BattleAiScoreInput scoreInput) => scoreInput?.total_score ?? 0;
}
