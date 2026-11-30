using System;
using System.Collections.Generic;
using Godot;

public partial class run_move_to_range_progress_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestCandidateRequestTypedValidation();
        TestCandidateProbeActionBuildsTypedSections();
        TestMoveToRangePrefersProgressOverWaitWhenFarFromBand();
        TestProductionMoveToRangeUsesCrossTurnDistanceBandSearch("inline_decide");
        TestProductionMoveToRangeUsesCrossTurnDistanceBandSearch("candidate_request");
        TestEngagementPolicyUsesRealAttackRangeAcrossTurns();
        TestEngagementPolicyUsesPayableGroundAttackRangeAcrossTurns();
        TestEngagementPolicySkipsImmuneFocusTarget();
        TestMoveToRangeUsesPathDetourWhenDirectProgressIsBlocked();
        TestScreeningMoveToRangeUsesPathProgressBeforeLocalGreedyMove();
        TestHighGroundPositionRequiresProgressWhenBeyondBand();
        TestMoveToRangeTraceBalancesWhenMoveCostThrows();

        RequestTestExit(_test.Finish("Move-to-range progress regression"));
    }

    private void TestEngagementPolicyUsesRealAttackRangeAcrossTurns()
    {
        BattleAiDecision decision = null;
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            EnemyAiBrainDefinition brain = BuildBrain(
                "shared_engagement_brain",
                "support",
                BuildMoveToRangeAction(
                    "unused_authored_move",
                    desiredMinDistance: 1,
                    desiredMaxDistance: 1,
                    aiEvaluationMode: "inline_decide",
                    screeningMode: "none"
                ),
                BuildWaitAction("shared_engagement_wait")
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );

            BattleState state = BuildFlatState(new Vector2I(31, 3));
            BattleUnitState mover = BuildAiUnit(
                "shared_engagement_mover",
                "Shared engagement mover",
                "hostile",
                new Vector2I(1, 1),
                brain.BrainId,
                "support"
            );
            mover.SetCurrentMovePoints(2);
            mover.SetKnownSkillLevelTyped("basic_attack", 1);
            mover.AddKnownActiveSkill("basic_attack");
            ApplyTestWeaponProjection(mover, "melee", 1);
            BattleUnitState player = BuildManualUnit(
                "shared_engagement_target",
                "Distant engagement target",
                "player",
                new Vector2I(28, 1)
            );
            AddUnitToState(runtime, state, mover, isEnemy: true);
            AddUnitToState(runtime, state, player, isEnemy: false);
            runtime.SetupStateForTests(state);

            decision = BattleAiEngagementPolicy.EvaluateApproach(
                BuildAiContext(runtime, mover)
            );

            _test.Eq(
                decision?.command?.command_type ?? new StringName(""),
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                "shared engagement fallback should submit a move command."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(3, 1),
                "engagement fallback should keep the legal current-turn prefix of a cross-turn melee path."
            );
            _test.Eq(
                decision?.score_input?.action_intent ?? new StringName(""),
                BattleAiActionIntent.Offense,
                "approach movement should remain explicit offense for the global safety comparison."
            );
            _test.Eq(
                decision?.score_input?.position_objective_kind ?? new StringName(""),
                new StringName("distance_band_progress"),
                "approach movement should expose distance-band progress facts."
            );
            _test.True(
                decision?.score_input?.preview?.allowed == true,
                "approach movement must retain a canonical legal move preview."
            );
        }
        finally
        {
            DisposeDecision(decision);
        }
    }

    private void TestEngagementPolicyUsesPayableGroundAttackRangeAcrossTurns()
    {
        BattleAiDecision decision = null;
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            EnemyAiBrainDefinition brain = BuildBrain(
                "ground_engagement_brain",
                "retreat",
                BuildMoveToRangeAction(
                    "unused_ground_authored_move",
                    desiredMinDistance: 1,
                    desiredMaxDistance: 1,
                    aiEvaluationMode: "inline_decide",
                    screeningMode: "none"
                ),
                BuildWaitAction("ground_engagement_wait")
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );

            BattleState state = BuildFlatState(new Vector2I(31, 3));
            BattleUnitState mover = BuildAiUnit(
                "ground_engagement_mover",
                "Ground engagement mover",
                "hostile",
                new Vector2I(1, 1),
                brain.BrainId,
                "retreat"
            );
            mover.SetCurrentMovePoints(2);
            mover.attribute_snapshot.SetValue(
                AttributeService.ToStringName(AttributeIdKind.MpMax),
                60
            );
            mover.SetCurrentMp(60);
            mover.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
            mover.SetKnownSkillLevelTyped("mage_stone_spike", 0);
            mover.AddKnownActiveSkill("mage_stone_spike");
            BattleUnitState player = BuildManualUnit(
                "ground_engagement_target",
                "Distant ground target",
                "player",
                new Vector2I(28, 1)
            );
            AddUnitToState(runtime, state, mover, isEnemy: true);
            AddUnitToState(runtime, state, player, isEnemy: false);
            state.PhaseKind = BattlePhaseKind.UnitActing;
            state.active_unit_id = mover.unit_id;
            runtime.SetupStateForTests(state);

            BattleAiContext context = runtime._prepare_ai_context_for_decision(mover);
            context.trace_enabled = true;
            decision = BattleAiEngagementPolicy.EvaluateApproach(context);
            IReadOnlyList<AiActionTrace> traces = context.BuildTurnTraceTyped(decision).ActionTraces;
            string diagnostics = traces.Count == 0 ? "" : string.Join(", ", traces[0].BlockReasons);

            _test.Eq(
                decision?.command?.command_type ?? new StringName(""),
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                $"a payable ground-only attacker should receive the shared approach move. {diagnostics}"
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(3, 1),
                "ground attack range should drive a bounded cross-turn current-prefix move."
            );
            _test.Eq(
                decision?.score_input?.action_intent ?? new StringName(""),
                BattleAiActionIntent.Offense,
                "ground-skill approach should remain an offense candidate."
            );
        }
        finally
        {
            DisposeDecision(decision);
        }
    }

    private void TestEngagementPolicySkipsImmuneFocusTarget()
    {
        BattleAiDecision decision = null;
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            EnemyAiBrainDefinition brain = BuildBrain(
                "immune_focus_engagement_brain",
                "support",
                BuildMoveToRangeAction(
                    "unused_immune_focus_move",
                    desiredMinDistance: 1,
                    desiredMaxDistance: 1,
                    aiEvaluationMode: "inline_decide",
                    screeningMode: "none"
                ),
                BuildWaitAction("immune_focus_wait")
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );

            BattleState state = BuildFlatState(new Vector2I(15, 3));
            BattleUnitState mover = BuildAiUnit(
                "immune_focus_mover",
                "Immune-focus mover",
                "hostile",
                new Vector2I(1, 1),
                brain.BrainId,
                "support"
            );
            mover.SetCurrentMovePoints(2);
            mover.SetKnownSkillLevelTyped("basic_attack", 1);
            mover.AddKnownActiveSkill("basic_attack");
            ApplyTestWeaponProjection(mover, "melee", 1);
            BattleUnitState immuneTarget = BuildManualUnit(
                "immune_focus_near",
                "Immune near target",
                "player",
                new Vector2I(8, 1)
            );
            immuneTarget.SetDamageResistanceTyped("physical_slash", "immune");
            BattleUnitState vulnerableTarget = BuildManualUnit(
                "immune_focus_far",
                "Vulnerable far target",
                "player",
                new Vector2I(13, 1)
            );
            AddUnitToState(runtime, state, mover, isEnemy: true);
            AddUnitToState(runtime, state, immuneTarget, isEnemy: false);
            AddUnitToState(runtime, state, vulnerableTarget, isEnemy: false);
            runtime.SetupStateForTests(state);

            decision = BattleAiEngagementPolicy.EvaluateApproach(
                BuildAiContext(runtime, mover)
            );

            _test.Eq(
                decision?.command?.command_type ?? new StringName(""),
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                "an immune nearest target should not suppress approach to another damageable enemy."
            );
            _test.True(
                decision?.reason_text?.Contains(
                    vulnerableTarget.display_name,
                    StringComparison.Ordinal
                ) == true,
                "engagement fallback should track the damageable focus target it actually approaches."
            );
        }
        finally
        {
            DisposeDecision(decision);
        }
    }

    private void TestCandidateRequestTypedValidation()
    {
        BattleAiCandidateRequest request = BuildValidRequest();
        _test.True(
            request.TryValidateMoveToRange(out string error),
            $"valid typed move_to_range request should pass validation: {error}"
        );

        request = BuildValidRequest();
        request.ActionIntent = "legacy_intent";
        _test.False(
            request.TryValidateMoveToRange(out error),
            "unknown action intent must fail candidate request validation."
        );
        _test.True(!string.IsNullOrEmpty(error), "invalid intent failure should provide an error.");

        request = BuildValidRequest();
        request.MaxCandidateCount = 5;
        request.SetMoveToRangeSections(
            new MoveToRangePathSearchBudget { MaxCost = 2, MaxDestinations = 3 },
            new MoveToRangeTacticalParams(),
            new MoveToRangeRuntimeMetadata()
        );
        _test.False(
            request.TryValidateMoveToRange(out error),
            "max_candidate_count must not exceed typed path budget max destinations."
        );
        _test.True(!string.IsNullOrEmpty(error), "path budget validation should provide an error.");
    }

    private void TestCandidateProbeActionBuildsTypedSections()
    {
        BattleAiCandidateRequest request = BuildProbeRequest();

        _test.True(
            request.TryValidateMoveToRange(out string error),
            $"probe test action should build a valid typed request after actor injection: {error}"
        );
        _test.True(
            request.TryGetMoveToRangeSections(
                out MoveToRangePathSearchBudget budget,
                out MoveToRangeTacticalParams tactical,
                out MoveToRangeRuntimeMetadata runtime,
                out error
            ),
            $"probe request should expose typed section snapshots: {error}"
        );
        _test.Eq(budget.MaxCost, 2, "probe path budget max cost should stay typed.");
        _test.Eq(budget.MaxDestinations, 4, "probe path budget max destinations should stay typed.");
        _test.Eq(tactical.TargetSelector, new StringName("nearest_enemy"), "probe tactical selector should stay typed.");
        _test.Eq(runtime.EffectiveAttackRange, -1, "probe runtime metadata should stay typed.");
    }

    private void TestMoveToRangePrefersProgressOverWaitWhenFarFromBand()
    {
        BattleAiDecision decision = null;
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            MoveToRangeActionDefinition moveAction = BuildMoveToRangeAction(
                "far_gap_close_in",
                desiredMinDistance: 4,
                desiredMaxDistance: 5,
                aiEvaluationMode: "inline_decide",
                screeningMode: "none"
            );
            EnemyAiBrainDefinition brain = BuildBrain(
                "far_gap_mover_brain",
                "engage",
                moveAction,
                BuildWaitAction("far_gap_wait")
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );

            BattleState state = BuildFlatState(new Vector2I(31, 3));
            BattleUnitState mover = BuildAiUnit(
                "far_gap_enemy",
                "Far gap mover",
                "hostile",
                new Vector2I(1, 1),
                brain.BrainId,
                "engage"
            );
            BattleUnitState player = BuildManualUnit(
                "far_gap_player",
                "Far gap target",
                "player",
                new Vector2I(28, 1)
            );
            AddUnitToState(runtime, state, mover, isEnemy: true);
            AddUnitToState(runtime, state, player, isEnemy: false);
            runtime.SetupStateForTests(state);

            decision = runtime._ai_service
                .ChooseCommand(BuildAiContext(runtime, mover), captureTrace: false)
                ?.Decision;
            _test.Eq(
                moveAction.AiEvaluationMode,
                new StringName("inline_decide"),
                "plain move definition should preserve the authored default inline mode; runtime metadata owns the forced dispatch."
            );
            _test.True(decision?.command != null, "far move_to_range should produce a legal command.");
            _test.Eq(
                decision?.command?.command_type ?? new StringName(""),
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                "far move_to_range should not wait when outside the distance band."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(3, 1),
                "far move_to_range should choose the farthest reachable progress tile."
            );
            _test.True(
                decision?.reason_text?.Contains("战术位置", StringComparison.Ordinal) == true,
                "authored default-mode no-screening move should dispatch through candidate request metadata."
            );
        }
        finally
        {
            DisposeDecision(decision);
        }
    }

    private void TestProductionMoveToRangeUsesCrossTurnDistanceBandSearch(StringName evaluationMode)
    {
        BattleAiDecision decision = null;
        var recorder = new AiTraceRecorder();
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            MoveToRangeActionDefinition moveAction = BuildMoveToRangeAction(
                "cross_turn_distance_band_close_in",
                desiredMinDistance: 1,
                desiredMaxDistance: 1,
                aiEvaluationMode: evaluationMode,
                screeningMode: "none"
            );
            EnemyAiBrainDefinition brain = BuildBrain(
                "cross_turn_distance_band_brain",
                "engage",
                moveAction,
                BuildWaitAction("cross_turn_distance_band_wait")
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );

            BattleState state = BuildFlatState(new Vector2I(7, 1));
            BattleUnitState mover = BuildAiUnit(
                "cross_turn_distance_band_mover",
                "Cross-turn distance-band mover",
                "hostile",
                new Vector2I(0, 0),
                brain.BrainId,
                "engage"
            );
            mover.SetCurrentMovePoints(2);
            BattleUnitState ally = BuildManualUnit(
                "cross_turn_distance_band_ally",
                "Ally beyond the move budget",
                "hostile",
                new Vector2I(3, 0)
            );
            BattleUnitState player = BuildManualUnit(
                "cross_turn_distance_band_target",
                "Cross-turn distance-band target",
                "player",
                new Vector2I(6, 0)
            );
            AddUnitToState(runtime, state, mover, isEnemy: true);
            AddUnitToState(runtime, state, ally, isEnemy: true);
            AddUnitToState(runtime, state, player, isEnemy: false);
            runtime.SetupStateForTests(state);

            using (AiTraceRecorder.PushInstance(recorder))
            {
                decision = runtime._ai_service
                    .ChooseCommand(BuildAiContext(runtime, mover), captureTrace: false)
                    ?.Decision;
            }

            _test.True(
                decision?.command != null,
                "production move_to_range should keep a valid current-turn move when the distance band is beyond this turn's budget."
            );
            _test.Eq(
                decision?.command?.command_type ?? new StringName(""),
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                "cross-turn distance-band search should choose Move instead of waiting."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(2, 0),
                "cross-turn search may plan past a distant ally and must land before it this turn."
            );
            _test.True(
                recorder.AssertBalanced(),
                "cross-turn distance-band query trace should remain balanced."
            );
            using GodotProjectionLease<Godot.Collections.Dictionary> statsLease =
                recorder.GetFuncStatsLease();
            Godot.Collections.Dictionary stats = statsLease.Value;
            _test.True(
                stats.ContainsKey(new StringName("movement:distance_band_path_targets")),
                "production move_to_range should retain the shared distance-band path-target trace span."
            );
            _test.True(
                stats.ContainsKey(new StringName("movement:distance_band_cross_turn")),
                "standard no-overlay move_to_range should use the bounded cross-turn distance-band query."
            );
        }
        finally
        {
            DisposeDecision(decision);
        }
    }

    private void TestMoveToRangeUsesPathDetourWhenDirectProgressIsBlocked()
    {
        BattleAiDecision decision = null;
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            EnemyAiBrainDefinition brain = BuildBrain(
                "detour_mover_brain",
                "engage",
                BuildMoveToRangeAction(
                    "detour_close_in",
                    desiredMinDistance: 1,
                    desiredMaxDistance: 1,
                    aiEvaluationMode: "candidate_request",
                    screeningMode: "none"
                ),
                BuildWaitAction("detour_wait")
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );

            BattleState state = BuildFlatState(new Vector2I(7, 3));
            BattleUnitState mover = BuildAiUnit(
                "detour_enemy",
                "Detour mover",
                "hostile",
                new Vector2I(1, 1),
                brain.BrainId,
                "engage"
            );
            BattleUnitState blocker = BuildAiUnit(
                "detour_blocker",
                "Blocker",
                "hostile",
                new Vector2I(2, 1),
                brain.BrainId,
                "engage"
            );
            BattleUnitState player = BuildManualUnit(
                "detour_player",
                "Detour target",
                "player",
                new Vector2I(5, 1)
            );
            AddUnitToState(runtime, state, mover, isEnemy: true);
            AddUnitToState(runtime, state, blocker, isEnemy: true);
            AddUnitToState(runtime, state, player, isEnemy: false);
            runtime.SetupStateForTests(state);

            decision = runtime._ai_service
                .ChooseCommand(BuildAiContext(runtime, mover), captureTrace: false)
                ?.Decision;
            _test.True(decision?.command != null, "detour move_to_range should produce a legal command.");
            _test.Eq(
                decision?.command?.command_type ?? new StringName(""),
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                "detour move_to_range should not wait when a path detour exists."
            );

            Vector2I actual = decision?.command?.target_coord ?? new Vector2I(-1, -1);
            bool validLanding = actual == new Vector2I(2, 0) || actual == new Vector2I(2, 2);
            _test.True(
                validLanding,
                $"detour move_to_range should choose one of the equivalent detour tiles. actual={actual}"
            );
        }
        finally
        {
            DisposeDecision(decision);
        }
    }

    private void TestScreeningMoveToRangeUsesPathProgressBeforeLocalGreedyMove()
    {
        BattleAiDecision decision = null;
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            MoveToRangeActionDefinition moveAction = BuildMoveToRangeAction(
                "screening_detour_close_in",
                desiredMinDistance: 1,
                desiredMaxDistance: 1,
                aiEvaluationMode: "inline_decide",
                screeningMode: "ranged_ally",
                screeningAllyMinAttackRange: 1,
                screeningThreatDistanceBuffer: 99
            );
            EnemyAiBrainDefinition brain = BuildBrain(
                "screening_detour_mover_brain",
                "engage",
                moveAction,
                BuildWaitAction("screening_detour_wait")
            );
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition>
                {
                    [brain.BrainId] = brain,
                }
            );

            BattleState state = BuildFlatState(new Vector2I(9, 5));
            for (int y = 1; y < state.map_size.Y; y++)
                SetTerrain(state, new Vector2I(3, y), BattleTerrainKind.DeepWater);

            BattleUnitState mover = BuildAiUnit(
                "screening_enemy",
                "Screening mover",
                "hostile",
                new Vector2I(1, 2),
                brain.BrainId,
                "engage"
            );
            BattleUnitState protectedAlly = BuildAiUnit(
                "screening_archer",
                "Protected archer",
                "hostile",
                new Vector2I(1, 4),
                brain.BrainId,
                "engage"
            );
            ApplyTestWeaponProjection(protectedAlly, "ranged", 4);
            BattleUnitState player = BuildManualUnit(
                "screening_player",
                "Screening target",
                "player",
                new Vector2I(7, 2)
            );
            ApplyTestWeaponProjection(player, "melee", 1);
            AddUnitToState(runtime, state, mover, isEnemy: true);
            AddUnitToState(runtime, state, protectedAlly, isEnemy: true);
            AddUnitToState(runtime, state, player, isEnemy: false);
            runtime.SetupStateForTests(state);

            decision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                moveAction,
                BuildAiContext(runtime, mover)
            );
            _test.True(decision?.command != null, "screening move_to_range should produce a legal command.");
            _test.Eq(
                decision?.command?.command_type ?? new StringName(""),
                BattleTypedNames.ToStringName(BattleCommandKind.Move),
                "screening move_to_range should move instead of waiting when a global detour exists."
            );

            Vector2I actual = decision?.command?.target_coord ?? new Vector2I(-1, -1);
            _test.True(
                actual.Y < mover.GetAnchorCoord().Y,
                $"screening move_to_range should follow the path toward the doorway before local direct-distance greed. actual={actual}"
            );
            _test.True(
                actual != new Vector2I(2, 2),
                "screening move_to_range should not stop at the local wall-side tile that reduces direct distance but stalls path progress."
            );
        }
        finally
        {
            DisposeDecision(decision);
        }
    }

    private void TestMoveToRangeTraceBalancesWhenMoveCostThrows()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        MoveToRangeActionDefinition moveAction = BuildMoveToRangeAction(
            "trace_exception_close_in",
            desiredMinDistance: 1,
            desiredMaxDistance: 1,
            aiEvaluationMode: "inline_decide",
            screeningMode: "none"
        );
        BattleState state = BuildFlatState(new Vector2I(7, 3));
        BattleUnitState mover = BuildAiUnit(
            "trace_exception_mover",
            "Trace exception mover",
            "hostile",
            new Vector2I(1, 1),
            "melee_aggressor",
            "engage"
        );
        mover.SetCurrentMovePoints(2);
        BattleUnitState player = BuildManualUnit(
            "trace_exception_target",
            "Trace exception target",
            "player",
            new Vector2I(5, 1)
        );
        AddUnitToState(runtime, state, mover, isEnemy: true);
        AddUnitToState(runtime, state, player, isEnemy: false);
        runtime.SetupStateForTests(state);
        BattleAiContext context = BuildAiContext(runtime, mover);

        BattleAiTraceExceptionProbe.AssertPreservedAndBalanced(
            _test,
            "move-to-range move-cost failure",
            expectedFailure =>
            {
                context.move_cost_callback = (_, _) => throw expectedFailure;
                new BattleAiMoveToRangeActionEvaluator().Evaluate(moveAction, context);
            },
            "_build_path_progress_decision",
            "decide:move_to_range"
        );
    }

    private void TestHighGroundPositionRequiresProgressWhenBeyondBand()
    {
        BattleAiDecision stalledDecision = null;
        BattleAiDecision progressDecision = null;
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEnemyContent();
        BattleRuntimeModule runtime = runtimeScope.Runtime;
        try
        {
            var action = new MoveToAdvantagePositionActionDefinition(
                actionId: "high_ground_progress_gate",
                scoreBucketId: "archer_positioning",
                actionIntent: BattleAiActionIntent.Positioning,
                targetSelector: "nearest_enemy",
                desiredMinDistance: 3,
                desiredMaxDistance: 5,
                rangeSkillIds: Array.Empty<StringName>(),
                minimumSafeDistance: 3,
                safeDistanceMargin: 1,
                minSurvivalMarginGainToEscape: 1,
                minDistanceProgressWhenBeyondBand: 1,
                positioningMode: "high_ground",
                highGroundWeight: 60,
                safetyWeight: 50,
                distanceBandWeight: 20,
                candidateLimit: 96
            );

            stalledDecision = DecideHighGroundProgressCase(
                runtime,
                action,
                new Vector2I(1, 0)
            );
            _test.True(
                stalledDecision == null,
                "射程外 high_ground 不应选择没有缩短目标距离的高地。"
            );

            progressDecision = DecideHighGroundProgressCase(
                runtime,
                action,
                new Vector2I(2, 1)
            );
            _test.Eq(
                progressDecision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(2, 1),
                "射程外 high_ground 仍应允许能缩短目标距离的高地。"
            );
        }
        finally
        {
            DisposeDecision(stalledDecision);
            DisposeDecision(progressDecision);
        }
    }

    private static BattleAiDecision DecideHighGroundProgressCase(
        BattleRuntimeModule runtime,
        MoveToAdvantagePositionActionDefinition action,
        Vector2I highGroundCoord
    )
    {
        BattleState state = null;
        try
        {
            state = BuildFlatState(new Vector2I(8, 3));
            SetHeightOffset(state, highGroundCoord, 1);

            BattleUnitState mover = BuildAiUnit(
                "high_ground_mover",
                "High Ground Mover",
                "hostile",
                new Vector2I(1, 1),
                "",
                "engage"
            );
            mover.SetCurrentMovePoints(2);
            BattleUnitState player = BuildManualUnit(
                "high_ground_target",
                "High Ground Target",
                "player",
                new Vector2I(7, 1)
            );
            AddUnitToStateStatic(runtime, state, mover, isEnemy: true);
            AddUnitToStateStatic(runtime, state, player, isEnemy: false);
            runtime.SetupStateForTests(state);

            return new BattleAiMoveToAdvantageActionEvaluator().Evaluate(
                action,
                BuildAiContext(runtime, mover)
            );
        }
        finally
        {
            runtime?.SetupStateForTests(null);
        }
    }

    private static BattleAiCandidateRequest BuildValidRequest()
    {
        var request = new BattleAiCandidateRequest
        {
            FamilyId = BattleAiCandidateRequest.FamilyMoveToRange,
            ActionId = "move",
            ActionLabel = "move",
            ActionIntent = BattleAiActionIntent.Positioning,
            ScoreBucketId = "positioning",
            ActorUnitId = "actor",
            FocusTargetUnitId = "target",
            DesiredMinDistance = 1,
            DesiredMaxDistance = 2,
            MaxCandidateCount = 3,
        };
        request.SetMoveToRangeSections(
            new MoveToRangePathSearchBudget
            {
                MaxCost = 2,
                MaxDestinations = 3,
                PreferProgress = true,
            },
            new MoveToRangeTacticalParams
            {
                TargetSelector = "nearest_enemy",
                PositionObjectiveKind = "distance_band_progress",
            },
            new MoveToRangeRuntimeMetadata
            {
                ConfiguredDesiredMinDistance = 1,
                ConfiguredDesiredMaxDistance = 2,
                EffectiveAttackRange = -1,
            }
        );
        return request;
    }

    private static BattleAiCandidateRequest BuildProbeRequest()
    {
        var request = new BattleAiCandidateRequest
        {
            FamilyId = BattleAiCandidateRequest.FamilyMoveToRange,
            ActionId = "candidate_probe",
            ActionLabel = "candidate probe",
            ActionIntent = BattleAiActionIntent.Positioning,
            ScoreBucketId = "positioning",
            ActorUnitId = "probe_actor",
            FocusTargetUnitId = "hero",
            DesiredMinDistance = 1,
            DesiredMaxDistance = 2,
            MaxCandidateCount = 4,
        };
        request.SetMoveToRangeSections(
            new MoveToRangePathSearchBudget
            {
                MaxCost = 2,
                MaxDestinations = 4,
                PreferProgress = true,
            },
            new MoveToRangeTacticalParams
            {
                TargetSelector = "nearest_enemy",
                PositionObjectiveKind = "distance_band_progress",
            },
            new MoveToRangeRuntimeMetadata
            {
                ConfiguredDesiredMinDistance = 1,
                ConfiguredDesiredMaxDistance = 2,
                EffectiveAttackRange = -1,
            }
        );
        return request;
    }

    private static MoveToRangeActionDefinition BuildMoveToRangeAction(
        StringName actionId,
        int desiredMinDistance,
        int desiredMaxDistance,
        StringName aiEvaluationMode,
        StringName screeningMode,
        int screeningAllyMinAttackRange = 4,
        int screeningThreatDistanceBuffer = 2
    )
    {
        return new MoveToRangeActionDefinition(
            actionId: actionId,
            scoreBucketId: "positioning",
            actionIntent: BattleAiActionIntent.Positioning,
            aiEvaluationMode: aiEvaluationMode,
            targetSelector: "nearest_enemy",
            desiredMinDistance: desiredMinDistance,
            desiredMaxDistance: desiredMaxDistance,
            rangeSkillIds: Array.Empty<StringName>(),
            screeningMode: screeningMode,
            enableAoeSetupPositioning: true,
            aoeSetupMinTargetCount: 2,
            aoeSetupTargetCountWeight: 140,
            aoeSetupImprovementWeight: 220,
            aoeSetupFriendlyFirePenalty: 1000,
            screeningMinHpBasisPoints: 4000,
            screeningAllyMinAttackRange: screeningAllyMinAttackRange,
            screeningEnemyMaxContactRange: 2,
            screeningThreatDistanceBuffer: screeningThreatDistanceBuffer,
            screeningPathBonus: 45
        );
    }

    private static WaitActionDefinition BuildWaitAction(StringName actionId) =>
        new(
            actionId: actionId,
            scoreBucketId: "",
            actionIntent: BattleAiActionIntent.Positioning,
            activeRestActionBaseScore: 10,
            activeRestMinStaminaResidue: 1
        );

    private static EnemyAiBrainDefinition BuildBrain(
        StringName brainId,
        StringName stateId,
        MoveToRangeActionDefinition moveAction,
        WaitActionDefinition waitAction
    )
    {
        var state = new EnemyAiStateDefinition(
            stateId,
            new EnemyAiActionDefinition[] { moveAction, waitAction },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            brainId,
            stateId,
            BattleAiScoreProfileDefinition.Default,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
    }

    private static BattleRuntimeScope BuildRuntimeWithEnemyContent()
    {
        var gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        var runtime = new BattleRuntimeModule();
        runtime.setup(
            null,
            gameSession.GetSkillDefinitionsTyped(),
            gameSession.GetEnemyTemplateDefinitions(),
            gameSession.GetEnemyAiBrainDefinitions(),
            null
        );
        return new BattleRuntimeScope(runtime, gameSession);
    }

    private static BattleState BuildFlatState(Vector2I mapSize)
    {
        var state = new BattleState
        {
            battle_id = "move_to_range_progress_regression",
            phase = "timeline_running",
            map_size = mapSize,
            timeline = new BattleTimelineState(),
        };
        for (int y = 0; y < mapSize.Y; y++)
        {
            for (int x = 0; x < mapSize.X; x++)
            {
                var cell = new BattleCellState
                {
                    coord = new Vector2I(x, y),
                    base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.Land),
                    base_height = 4,
                    height_offset = 0,
                };
                cell.RecalculateRuntimeValues();
                state.SetCell(cell.coord, cell);
            }
        }
        state.RebuildCellColumns();
        return state;
    }

    private static void SetTerrain(BattleState state, Vector2I coord, BattleTerrainKind terrainKind)
    {
        if (state == null || !state.ContainsCell(coord))
            return;
        BattleCellState cell = state.GetCell(coord);
        if (cell == null)
            return;
        cell.base_terrain = BattleTerrainRules.ToStringName(terrainKind);
        cell.RecalculateRuntimeValues();
        state.RebuildCellColumns();
    }

    private static void SetHeightOffset(BattleState state, Vector2I coord, int heightOffset)
    {
        if (state == null || !state.ContainsCell(coord))
            return;
        BattleCellState cell = state.GetCell(coord);
        if (cell == null)
            return;
        cell.height_offset = heightOffset;
        cell.RecalculateRuntimeValues();
        state.RebuildCellColumns();
    }

    private static BattleAiContext BuildAiContext(BattleRuntimeModule runtime, BattleUnitState unitState)
    {
        runtime._ensure_ai_action_plan_for_unit(unitState);
        runtime.TryGetAiActionPlanForUnit(
            unitState.unit_id,
            out BattleAiRuntimeActionPlan actionPlan
        );
        var aiContext = new BattleAiContext
        {
            state = runtime._state,
            unit_state = unitState,
            grid_service = runtime._grid_service,
            runtime_action_plan = actionPlan,
        };
        aiContext.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
        runtime._bind_ai_helper_services_for_decision(unitState, aiContext);
        return aiContext;
    }

    private static BattleUnitState BuildAiUnit(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord,
        StringName brainId,
        StringName stateId
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = displayName,
            faction_id = factionId,
            control_mode = "ai",
            ai_brain_id = brainId,
            ai_state_id = stateId,
        }.WithCombatResourcesForTest(
            hp: 26,
            mp: 0,
            stamina: 8,
            ap: 2,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 26);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 0);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), 8);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), 0);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 4);
        return unit;
    }

    private static BattleUnitState BuildManualUnit(
        StringName unitId,
        string displayName,
        StringName factionId,
        Vector2I coord
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = displayName,
            faction_id = factionId,
            control_mode = "manual",
        }.WithCombatResourcesForTest(
            hp: 30,
            ap: 2,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 30);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), 6);
        return unit;
    }

    private static void ApplyTestWeaponProjection(
        BattleUnitState unit,
        StringName rangeType,
        int attackRange
    )
    {
        bool usesTwoHands = rangeType == "ranged";
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = usesTwoHands
                    ? "move_to_range_test_bow"
                    : "move_to_range_test_blade",
                weapon_profile_type_id = usesTwoHands ? "longbow" : "longsword",
                weapon_range_type = rangeType,
                weapon_family = usesTwoHands ? "bow" : "sword",
                weapon_current_grip = usesTwoHands ? "two_handed" : "one_handed",
                weapon_attack_range = attackRange,
                weapon_one_handed_dice = usesTwoHands
                    ? new WeaponDice()
                    : new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = usesTwoHands
                    ? new WeaponDice { dice_count = 1, dice_sides = 8 }
                    : new WeaponDice(),
                weapon_is_versatile = false,
                weapon_uses_two_hands = usesTwoHands,
                weapon_physical_damage_tag = usesTwoHands
                    ? "physical_pierce"
                    : "physical_slash",
            }
        );
    }

    private void AddUnitToState(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        bool isEnemy
    )
    {
        state.SetUnit(unit);
        if (isEnemy)
        {
            state.enemy_unit_ids.Add(unit.unit_id);
        }
        else
        {
            state.ally_unit_ids.Add(unit.unit_id);
        }
        bool placed = runtime._grid_service.PlaceUnit(state, unit, unit.GetAnchorCoord(), true);
        _test.True(placed, $"test unit {unit.unit_id} should be placeable.");
    }

    private static void AddUnitToStateStatic(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        bool isEnemy
    )
    {
        state.SetUnit(unit);
        if (isEnemy)
        {
            state.enemy_unit_ids.Add(unit.unit_id);
        }
        else
        {
            state.ally_unit_ids.Add(unit.unit_id);
        }
        if (!runtime._grid_service.PlaceUnit(state, unit, unit.GetAnchorCoord(), true))
        {
            throw new InvalidOperationException($"test unit {unit.unit_id} should be placeable.");
        }
    }

    private static void DisposeDecision(BattleAiDecision decision)
    {
        decision?.ClearOwnedRuntimeReferences();
    }

    private sealed class BattleRuntimeScope : IDisposable
    {
        private readonly GameSession _gameSession;

        internal BattleRuntimeScope(BattleRuntimeModule runtime, GameSession gameSession)
        {
            Runtime = runtime;
            _gameSession = gameSession;
        }

        internal BattleRuntimeModule Runtime { get; }

        public void Dispose()
        {
            Runtime?.SetupStateForTests(null);
            Runtime?.Dispose();
            _gameSession?.Dispose();
        }
    }

}
