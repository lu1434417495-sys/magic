using System;
using System.Collections.Generic;
using Godot;

public partial class run_ranged_suppressor_range_contract_regression : LifecycleTestSceneTree
{
    private static readonly StringName BrainRangedSuppressor = "ranged_suppressor";
    private static readonly StringName SkillSuppressiveFire = "archer_suppressive_fire";
    private static readonly StringName SkillPinningShot = "archer_pinning_shot";
    private static readonly StringName SkillBasicAttack = "basic_attack";
    private static readonly StringName SkillIceLance = "mage_ice_lance";

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestRangedSuppressorWithLongbowClosesToRange4AndAttacks();
            TestEffectiveRangeBelowConfiguredMinClampsBandInBothModes();
            TestMultiSkillRangeAndExhaustionParityBetweenModes();
            TestGroundAoeInBandNoImprovementDoesNotOscillateButImprovementStillMoves();
            TestHarrierCloseForBasicAttackDoesNotPullInBandArcherIntoMelee();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Ranged suppressor range contract regression"));
    }

    private void TestRangedSuppressorWithLongbowClosesToRange4AndAttacks()
    {
        using RuntimeScope scope = BuildRuntime();
        BattleRuntimeModule runtime = scope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(14, 5));

        BattleUnitState harrier = BuildArcherUnit(
            "harrier_engage",
            "hostile",
            new Vector2I(1, 2),
            BrainRangedSuppressor,
            "engage",
            weaponAttackRange: 4,
            stamina: 120,
            movePoints: 2
        );
        BattleUnitState target = BuildManualTarget("player_target", new Vector2I(7, 2));
        AddUnit(runtime, state, harrier, hostile: true);
        AddUnit(runtime, state, target, hostile: false);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = harrier.unit_id;
        runtime.SetupStateForTests(state);

        BattleAiContext engageContext = BuildAiContext(runtime, harrier);
        BattleAiDecision engageMove = null;
        try
        {
            engageMove = runtime._ai_service
                .ChooseCommand(engageContext, captureTrace: false)
                ?.Decision;
            _test.Eq(
                engageMove?.action_id ?? new StringName(""),
                new StringName("harrier_take_cover"),
                "ranged_suppressor engage state should use harrier_take_cover to enter bow range."
            );
            _test.Eq(
                engageMove?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Move,
                "harrier_take_cover should produce a Move command."
            );
            _test.Eq(
                engageMove?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(3, 2),
                "With ash_longbow range 4, harrier_take_cover must close to distance 4 (3,2), not stall at distance 5 (2,2)."
            );
            _test.Eq(
                engageMove?.score_input?.desired_min_distance ?? -1,
                4,
                "harrier_take_cover should preserve min distance 4 for a range-4 bow."
            );
            _test.Eq(
                engageMove?.score_input?.desired_max_distance ?? -1,
                4,
                "harrier_take_cover should resolve max distance to 4 from range_skill_ids."
            );

            if (engageMove?.command != null)
            {
                BattleAiDecisionCommitter.Commit(harrier, engageMove);
                using BattleEventBatch moveBatch = runtime.IssueCommand(engageMove.command);
                _test.True(moveBatch != null, "harrier_take_cover move should execute cleanly.");
                _test.Eq(
                    harrier.GetAnchorCoord(),
                    new Vector2I(3, 2),
                    "harrier should now stand at distance 4 from target."
                );
            }
        }
        finally
        {
            DisposeDecision(engageMove);
            ClearContext(runtime, engageContext);
        }

        BattleAiContext attackContext = BuildAiContext(runtime, harrier);
        BattleAiDecision attackDecision = null;
        try
        {
            attackDecision = runtime._ai_service
                .ChooseCommand(attackContext, captureTrace: false)
                ?.Decision;
            _test.Eq(
                attackDecision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Skill,
                "After moving to distance 4 with a range-4 bow, ranged_suppressor should execute a ranged attack."
            );
            _test.Eq(
                attackDecision?.command?.target_unit_id ?? new StringName(""),
                target.unit_id,
                "Follow-up attack should target the enemy at distance 4."
            );
            StringName chosenSkill = attackDecision?.command?.skill_id ?? new StringName("");
            _test.True(
                chosenSkill == SkillPinningShot || chosenSkill == SkillBasicAttack,
                $"Follow-up attack should use pinning shot or basic attack. actual={chosenSkill}"
            );
            if (attackDecision?.command != null)
            {
                BattleAiDecisionCommitter.Commit(harrier, attackDecision);
                using BattleEventBatch attackBatch = runtime.IssueCommand(attackDecision.command);
                _test.True(attackBatch != null, "Follow-up attack at distance 4 should execute cleanly.");
            }
        }
        finally
        {
            DisposeDecision(attackDecision);
            ClearContext(runtime, attackContext);
        }

        // Verify pressure state harrier_keep_range from distance 5 also closes to distance 4 (not staying at 5 or rushing to 1).
        using RuntimeScope pressureScope = BuildRuntime();
        BattleRuntimeModule pressureRuntime = pressureScope.Runtime;
        BattleState pressureState = BuildFlatState(new Vector2I(14, 5));
        BattleUnitState pressureHarrier = BuildArcherUnit(
            "harrier_pressure",
            "hostile",
            new Vector2I(2, 2),
            BrainRangedSuppressor,
            "pressure",
            weaponAttackRange: 4,
            stamina: 120,
            movePoints: 2
        );
        BattleUnitState pressureTarget = BuildManualTarget("pressure_target", new Vector2I(7, 2));
        AddUnit(pressureRuntime, pressureState, pressureHarrier, hostile: true);
        AddUnit(pressureRuntime, pressureState, pressureTarget, hostile: false);
        pressureState.PhaseKind = BattlePhaseKind.UnitActing;
        pressureState.active_unit_id = pressureHarrier.unit_id;
        pressureRuntime.SetupStateForTests(pressureState);

        BattleAiContext pressureContext = BuildAiContext(pressureRuntime, pressureHarrier);
        BattleAiDecision pressureMove = null;
        try
        {
            pressureMove = pressureRuntime._ai_service
                .ChooseCommand(pressureContext, captureTrace: false)
                ?.Decision;
            _test.Eq(
                pressureMove?.action_id ?? new StringName(""),
                new StringName("harrier_keep_range"),
                "In pressure state at distance 5 with a range-4 bow, harrier_keep_range should move into bow range."
            );
            _test.Eq(
                pressureMove?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(3, 2),
                "harrier_keep_range should land at distance 4 (3,2), not stay at 5 or rush into melee."
            );
        }
        finally
        {
            DisposeDecision(pressureMove);
            ClearContext(pressureRuntime, pressureContext);
        }
    }

    private void TestEffectiveRangeBelowConfiguredMinClampsBandInBothModes()
    {
        foreach (bool forceCandidateRequest in new[] { true, false })
        {
            string modeLabel = forceCandidateRequest ? "candidate_request" : "inline_decide";
            using RuntimeScope scope = BuildRuntime();
            BattleRuntimeModule runtime = scope.Runtime;
            MoveToRangeActionDefinition moveAction = BuildMoveToRangeAction(
                actionId: "shortbow_clamp_probe",
                desiredMinDistance: 4,
                desiredMaxDistance: 5,
                rangeSkillIds: new[] { SkillPinningShot, SkillBasicAttack },
                aiEvaluationMode: forceCandidateRequest ? "candidate_request" : "inline_decide",
                enableAoeSetupPositioning: false
            );
            EnemyAiBrainDefinition brain = BuildBrain("shortbow_clamp_brain", moveAction);
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain }
            );

            BattleState state = BuildFlatState(new Vector2I(12, 5));
            BattleUnitState actor = BuildArcherUnit(
                "shortbow_actor",
                "hostile",
                new Vector2I(1, 2),
                brain.BrainId,
                "engage",
                weaponAttackRange: 3,
                stamina: 80,
                movePoints: 2
            );
            BattleUnitState target = BuildManualTarget("shortbow_target", new Vector2I(6, 2));
            AddUnit(runtime, state, actor, hostile: true);
            AddUnit(runtime, state, target, hostile: false);
            runtime.SetupStateForTests(state);

            BattleAiContext context = BuildAiContext(runtime, actor);
            BattleAiDecision decision = null;
            try
            {
                decision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                    moveAction,
                    context,
                    forceCandidateRequestEvaluation: forceCandidateRequest
                );
                _test.Eq(
                    decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                    BattleCommandKind.Move,
                    $"[{modeLabel}] effective range 3 vs [4,5] should produce a Move command."
                );
                _test.Eq(
                    decision?.score_input?.desired_min_distance ?? -1,
                    3,
                    $"[{modeLabel}] effective range 3 < configured min 4 must clamp desired_min_distance down to 3."
                );
                _test.Eq(
                    decision?.score_input?.desired_max_distance ?? -1,
                    3,
                    $"[{modeLabel}] effective range 3 < configured min 4 must resolve desired_max_distance to 3."
                );
                _test.Eq(
                    decision?.command?.target_coord ?? new Vector2I(-1, -1),
                    new Vector2I(3, 2),
                    $"[{modeLabel}] unit should land at distance 3 (3,2), not out-of-range distance 4 (2,2)."
                );
            }
            finally
            {
                DisposeDecision(decision);
                ClearContext(runtime, context);
            }
        }
    }

    private void TestMultiSkillRangeAndExhaustionParityBetweenModes()
    {
        foreach (bool forceCandidateRequest in new[] { true, false })
        {
            string modeLabel = forceCandidateRequest ? "candidate_request" : "inline_decide";

            // 1) Multi-skill Mathf.Max: ground AoE (cast range 4) + longer unit skill (range 5) -> resolves max 5 in both modes.
            using (RuntimeScope scope = BuildRuntime())
            {
                BattleRuntimeModule runtime = scope.Runtime;
                MoveToRangeActionDefinition moveAction = BuildMoveToRangeAction(
                    actionId: "multi_skill_max_probe",
                    desiredMinDistance: 1,
                    desiredMaxDistance: 3,
                    rangeSkillIds: new[] { SkillSuppressiveFire, SkillIceLance },
                    aiEvaluationMode: forceCandidateRequest ? "candidate_request" : "inline_decide",
                    enableAoeSetupPositioning: true
                );
                EnemyAiBrainDefinition brain = BuildBrain("multi_skill_max_brain", moveAction);
                runtime.ReplaceEnemyAiBrainsTyped(
                    new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain }
                );

                BattleState state = BuildFlatState(new Vector2I(14, 5));
                BattleUnitState actor = BuildArcherUnit(
                    "multi_skill_actor",
                    "hostile",
                    new Vector2I(1, 2),
                    brain.BrainId,
                    "engage",
                    weaponAttackRange: 4,
                    stamina: 80,
                    movePoints: 2
                );
                GrantMageSkill(actor, SkillIceLance, level: 1, mp: 200);
                BattleUnitState target = BuildManualTarget("multi_skill_target", new Vector2I(8, 2));
                AddUnit(runtime, state, actor, hostile: true);
                AddUnit(runtime, state, target, hostile: false);
                runtime.SetupStateForTests(state);

                BattleAiContext context = BuildAiContext(runtime, actor);
                BattleAiDecision decision = null;
                try
                {
                    decision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                        moveAction,
                        context,
                        forceCandidateRequestEvaluation: forceCandidateRequest
                    );
                    _test.Eq(
                        decision?.score_input?.desired_max_distance ?? -1,
                        5,
                        $"[{modeLabel}] multi-skill range_skill_ids with ground AoE (4) + unit skill (5) must resolve max 5."
                    );
                    _test.Eq(
                        decision?.command?.target_coord ?? new Vector2I(-1, -1),
                        new Vector2I(3, 2),
                        $"[{modeLabel}] actor should land at distance 5 (3,2)."
                    );
                }
                finally
                {
                    DisposeDecision(decision);
                    ClearContext(runtime, context);
                }

                // 2) Cooldown on longer skill (mage_ice_lance): falls back to remaining castable skill (archer_suppressive_fire cast range 4).
                actor.SetCooldownTyped(SkillIceLance, 15);
                BattleAiContext cooldownContext = BuildAiContext(runtime, actor);
                BattleAiDecision cooldownDecision = null;
                try
                {
                    cooldownDecision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                        moveAction,
                        cooldownContext,
                        forceCandidateRequestEvaluation: forceCandidateRequest
                    );
                    _test.Eq(
                        cooldownDecision?.score_input?.desired_max_distance ?? -1,
                        4,
                        $"[{modeLabel}] when mage_ice_lance (range 5) is on cooldown, range must fall back to castable archer_suppressive_fire (cast range 4)."
                    );
                }
                finally
                {
                    DisposeDecision(cooldownDecision);
                    ClearContext(runtime, cooldownContext);
                }

                // 3) All skills in range_skill_ids blocked: falls back to authored configured band [1, 3].
                actor.SetCooldownTyped(SkillSuppressiveFire, 80);
                BattleAiContext allBlockedContext = BuildAiContext(runtime, actor);
                BattleAiDecision allBlockedDecision = null;
                try
                {
                    allBlockedDecision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                        moveAction,
                        allBlockedContext,
                        forceCandidateRequestEvaluation: forceCandidateRequest
                    );
                    _test.Eq(
                        allBlockedDecision?.score_input?.desired_min_distance ?? -1,
                        1,
                        $"[{modeLabel}] when all range_skill_ids are blocked, desired_min_distance should fall back to configured 1."
                    );
                    _test.Eq(
                        allBlockedDecision?.score_input?.desired_max_distance ?? -1,
                        3,
                        $"[{modeLabel}] when all range_skill_ids are blocked, desired_max_distance should fall back to configured 3."
                    );
                }
                finally
                {
                    DisposeDecision(allBlockedDecision);
                    ClearContext(runtime, allBlockedContext);
                }
            }

            // 4) Unowned skill in range_skill_ids is ignored in both modes (does not inflate range from 3 to 5).
            using (RuntimeScope unownedScope = BuildRuntime())
            {
                BattleRuntimeModule runtime = unownedScope.Runtime;
                MoveToRangeActionDefinition moveAction = BuildMoveToRangeAction(
                    actionId: "unowned_skill_filter_probe",
                    desiredMinDistance: 4,
                    desiredMaxDistance: 5,
                    rangeSkillIds: new[] { SkillIceLance, SkillBasicAttack },
                    aiEvaluationMode: forceCandidateRequest ? "candidate_request" : "inline_decide",
                    enableAoeSetupPositioning: false
                );
                EnemyAiBrainDefinition brain = BuildBrain("unowned_skill_filter_brain", moveAction);
                runtime.ReplaceEnemyAiBrainsTyped(
                    new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain }
                );

                BattleState state = BuildFlatState(new Vector2I(12, 5));
                BattleUnitState actor = BuildArcherUnit(
                    "unowned_skill_actor",
                    "hostile",
                    new Vector2I(1, 2),
                    brain.BrainId,
                    "engage",
                    weaponAttackRange: 3,
                    stamina: 80,
                    movePoints: 2
                );
                // Intentionally does NOT know mage_ice_lance.
                BattleUnitState target = BuildManualTarget("unowned_skill_target", new Vector2I(6, 2));
                AddUnit(runtime, state, actor, hostile: true);
                AddUnit(runtime, state, target, hostile: false);
                runtime.SetupStateForTests(state);

                BattleAiContext context = BuildAiContext(runtime, actor);
                BattleAiDecision decision = null;
                try
                {
                    decision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                        moveAction,
                        context,
                        forceCandidateRequestEvaluation: forceCandidateRequest
                    );
                    _test.Eq(
                        decision?.score_input?.desired_min_distance ?? -1,
                        3,
                        $"[{modeLabel}] unowned mage_ice_lance must be skipped so range-3 basic_attack clamps min to 3."
                    );
                    _test.Eq(
                        decision?.score_input?.desired_max_distance ?? -1,
                        3,
                        $"[{modeLabel}] unowned mage_ice_lance must be skipped so range-3 basic_attack resolves max to 3."
                    );
                    _test.Eq(
                        decision?.command?.target_coord ?? new Vector2I(-1, -1),
                        new Vector2I(3, 2),
                        $"[{modeLabel}] unit should advance to distance 3 (3,2)."
                    );
                }
                finally
                {
                    DisposeDecision(decision);
                    ClearContext(runtime, context);
                }
            }
        }
    }

    private void TestGroundAoeInBandNoImprovementDoesNotOscillateButImprovementStillMoves()
    {
        MoveToRangeActionDefinition aoeAction = BuildMoveToRangeAction(
            actionId: "aoe_in_band_probe",
            desiredMinDistance: 3,
            desiredMaxDistance: 4,
            rangeSkillIds: new[] { SkillSuppressiveFire, SkillPinningShot, SkillBasicAttack },
            aiEvaluationMode: "candidate_request",
            enableAoeSetupPositioning: true
        );

        // 1) Already in band [3,4] at distance 4 with only 1 enemy (0 AoE setup improvement): MUST return null (no oscillation).
        using (RuntimeScope scope = BuildRuntime())
        {
            BattleRuntimeModule runtime = scope.Runtime;
            EnemyAiBrainDefinition brain = BuildBrain("aoe_in_band_no_gain_brain", aoeAction);
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain }
            );

            BattleState state = BuildFlatState(new Vector2I(12, 7));
            BattleUnitState actor = BuildArcherUnit(
                "aoe_no_gain_actor",
                "hostile",
                new Vector2I(2, 3),
                brain.BrainId,
                "engage",
                weaponAttackRange: 4,
                stamina: 80,
                movePoints: 2
            );
            BattleUnitState enemy1 = BuildManualTarget("aoe_no_gain_enemy", new Vector2I(5, 2));
            AddUnit(runtime, state, actor, hostile: true);
            AddUnit(runtime, state, enemy1, hostile: false);
            runtime.SetupStateForTests(state);

            BattleAiContext context = BuildAiContext(runtime, actor);
            BattleAiDecision decision = null;
            try
            {
                decision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                    aoeAction,
                    context,
                    forceCandidateRequestEvaluation: true
                );
                _test.True(
                    decision == null,
                    $"In-band ground AoE move_to_range with 0 setup improvement must return null instead of oscillating. actual={decision?.command?.target_coord}"
                );
            }
            finally
            {
                DisposeDecision(decision);
                ClearContext(runtime, context);
            }
        }

        // 2) Already in band [3,4] at distance 4 with 2 enemies at (5,2) and (7,2):
        //    From (2,3), center (6,2) is distance 5 > cast range 4 (0 hits); moving 1 step to (2,2) or (3,3) puts (6,2) at distance 4 and covers both!
        using (RuntimeScope scope = BuildRuntime())
        {
            BattleRuntimeModule runtime = scope.Runtime;
            EnemyAiBrainDefinition brain = BuildBrain("aoe_in_band_gain_brain", aoeAction);
            runtime.ReplaceEnemyAiBrainsTyped(
                new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain }
            );

            BattleState state = BuildFlatState(new Vector2I(12, 7));
            BattleUnitState actor = BuildArcherUnit(
                "aoe_gain_actor",
                "hostile",
                new Vector2I(2, 3),
                brain.BrainId,
                "engage",
                weaponAttackRange: 4,
                stamina: 80,
                movePoints: 1
            );
            BattleUnitState enemy1 = BuildManualTarget("aoe_gain_enemy_1", new Vector2I(5, 2));
            BattleUnitState enemy2 = BuildManualTarget("aoe_gain_enemy_2", new Vector2I(7, 2));
            AddUnit(runtime, state, actor, hostile: true);
            AddUnit(runtime, state, enemy1, hostile: false);
            AddUnit(runtime, state, enemy2, hostile: false);
            runtime.SetupStateForTests(state);

            BattleAiContext gainContext = BuildAiContext(runtime, actor);
            BattleAiDecision gainDecision = null;
            try
            {
                gainDecision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                    aoeAction,
                    gainContext,
                    forceCandidateRequestEvaluation: true
                );
                _test.Eq(
                    gainDecision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                    BattleCommandKind.Move,
                    "In-band ground AoE move_to_range with genuine 2-target setup improvement must still reposition."
                );
                BattleAiScoreRuntimeMetadata metadata =
                    gainDecision?.score_input?.runtime_action_metadata;
                _test.True(
                    (metadata?.aoe_setup_bonus ?? 0) > 0,
                    "Chosen in-band AoE setup move should carry positive aoe_setup_bonus."
                );
                _test.Eq(
                    metadata?.aoe_setup_enemy_hit_count ?? 0,
                    2,
                    "Chosen in-band AoE setup move should cover both enemies."
                );
                _test.Eq(
                    metadata?.aoe_setup_center ?? new Vector2I(-1, -1),
                    new Vector2I(6, 2),
                    "Chosen in-band AoE setup center should be the line midpoint (6,2)."
                );

                // After arriving at the improved tile, a subsequent evaluation has 0 further gain and must stop (no oscillation).
                if (gainDecision?.command != null)
                {
                    Vector2I setupCoord = gainDecision.command.target_coord;
                    bool placed = runtime.GetGridService().PlaceUnit(state, actor, setupCoord, true);
                    _test.True(placed, "Should place actor at chosen AoE setup coord for stability check.");
                    runtime.SetupStateForTests(state);
                }
            }
            finally
            {
                DisposeDecision(gainDecision);
                ClearContext(runtime, gainContext);
            }

            BattleAiContext settledContext = BuildAiContext(runtime, actor);
            BattleAiDecision settledDecision = null;
            try
            {
                settledDecision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                    aoeAction,
                    settledContext,
                    forceCandidateRequestEvaluation: true
                );
                _test.True(
                    settledDecision == null,
                    $"Once standing on the optimal AoE setup tile, re-evaluating must return null (no oscillation). actual={settledDecision?.command?.target_coord}"
                );
            }
            finally
            {
                DisposeDecision(settledDecision);
                ClearContext(runtime, settledContext);
            }

            // 3) If archer_suppressive_fire is on cooldown, even from (2,3) with 2 enemies, AoE setup must NOT trigger!
            runtime.GetGridService().PlaceUnit(state, actor, new Vector2I(2, 3), true);
            actor.SetCooldownTyped(SkillSuppressiveFire, 80);
            runtime.SetupStateForTests(state);
            BattleAiContext cooldownContext = BuildAiContext(runtime, actor);
            BattleAiDecision cooldownDecision = null;
            try
            {
                cooldownDecision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                    aoeAction,
                    cooldownContext,
                    forceCandidateRequestEvaluation: true
                );
                _test.True(
                    cooldownDecision == null,
                    "When archer_suppressive_fire is on cooldown, candidate_request must not trigger in-band AoE setup movement."
                );
            }
            finally
            {
                DisposeDecision(cooldownDecision);
                ClearContext(runtime, cooldownContext);
            }
        }
    }

    private void TestHarrierCloseForBasicAttackDoesNotPullInBandArcherIntoMelee()
    {
        using RuntimeScope scope = BuildRuntime();
        BattleRuntimeModule runtime = scope.Runtime;
        BattleState state = BuildFlatState(new Vector2I(12, 5));

        // 1) Bow-equipped ranged_suppressor at distance 4 with pinning shot on cooldown and stamina too low for any attack (< 8):
        //    Must choose Wait (active rest), NOT harrier_close_for_basic_attack toward distance 1.
        BattleUnitState harrier = BuildArcherUnit(
            "harrier_stamina_starved",
            "hostile",
            new Vector2I(2, 2),
            BrainRangedSuppressor,
            "pressure",
            weaponAttackRange: 4,
            stamina: 4,
            movePoints: 2
        );
        harrier.SetCooldownTyped(SkillPinningShot, 90);
        BattleUnitState target = BuildManualTarget("player_close_check", new Vector2I(6, 2));
        AddUnit(runtime, state, harrier, hostile: true);
        AddUnit(runtime, state, target, hostile: false);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = harrier.unit_id;
        runtime.SetupStateForTests(state);

        BattleAiContext starvedContext = BuildAiContext(runtime, harrier);
        BattleAiDecision starvedDecision = null;
        try
        {
            starvedDecision = runtime._ai_service
                .ChooseCommand(starvedContext, captureTrace: false)
                ?.Decision;
            _test.Eq(
                starvedDecision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Wait,
                $"In-bow-range ranged_suppressor with unaffordable attacks must Wait/rest, not walk toward melee via {starvedDecision?.action_id}."
            );
            _test.Eq(
                starvedDecision?.action_id ?? new StringName(""),
                new StringName("harrier_wait"),
                "Stamina-starved in-band ranged_suppressor should select harrier_wait."
            );
        }
        finally
        {
            DisposeDecision(starvedDecision);
            ClearContext(runtime, starvedContext);
        }

        // 2) Direct check on harrier_close_for_basic_attack when basic_attack IS castable (stamina 20) at distance 4 with bow range 4:
        //    range_skill_ids: ["basic_attack"] resolves [1, 4], so distance 4 is already in-band -> returns null.
        EnemyAiBrainDefinition suppressorBrain =
            GameSessionTestFactory.GetProcessSnapshot().EnemyBrains[BrainRangedSuppressor];
        MoveToRangeActionDefinition closeAction = FindMoveToRangeAction(
            suppressorBrain,
            "pressure",
            "harrier_close_for_basic_attack"
        );
        _test.True(closeAction != null, "ranged_suppressor pressure state should define harrier_close_for_basic_attack.");
        if (closeAction == null)
            return;

        harrier.SetCurrentStamina(20);
        BattleAiContext bowContext = BuildAiContext(runtime, harrier);
        BattleAiDecision bowCloseDecision = null;
        try
        {
            bowCloseDecision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                closeAction,
                bowContext,
                forceCandidateRequestEvaluation: true
            );
            _test.True(
                bowCloseDecision == null,
                $"harrier_close_for_basic_attack must return null at distance 4 for a range-4 bow. actual={bowCloseDecision?.command?.target_coord}"
            );
        }
        finally
        {
            DisposeDecision(bowCloseDecision);
            ClearContext(runtime, bowContext);
        }

        // 3) Same harrier_close_for_basic_attack with a range-1 melee weapon at distance 4 still resolves [1, 1] and closes in!
        ApplyWeaponProjection(harrier, rangeType: "melee", attackRange: 1);
        BattleAiContext meleeContext = BuildAiContext(runtime, harrier);
        BattleAiDecision meleeCloseDecision = null;
        try
        {
            meleeCloseDecision = new BattleAiMoveToRangeActionEvaluator().Evaluate(
                closeAction,
                meleeContext,
                forceCandidateRequestEvaluation: true
            );
            _test.Eq(
                meleeCloseDecision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.Move,
                "harrier_close_for_basic_attack should still move inward when holding a range-1 melee weapon."
            );
            _test.Eq(
                meleeCloseDecision?.score_input?.desired_max_distance ?? -1,
                1,
                "Range-1 melee weapon should resolve harrier_close_for_basic_attack band to [1, 1]."
            );
            _test.Eq(
                meleeCloseDecision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(4, 2),
                "Range-1 melee unit at (2,2) with 2 MP should advance to (4,2) toward (6,2)."
            );
        }
        finally
        {
            DisposeDecision(meleeCloseDecision);
            ClearContext(runtime, meleeContext);
        }
    }

    private static MoveToRangeActionDefinition FindMoveToRangeAction(
        EnemyAiBrainDefinition brain,
        StringName stateId,
        StringName actionId
    )
    {
        if (brain == null || !brain.TryGetState(stateId, out EnemyAiStateDefinition state))
            return null;
        foreach (EnemyAiActionDefinition action in state.Actions)
        {
            if (action is MoveToRangeActionDefinition moveAction && moveAction.ActionId == actionId)
                return moveAction;
        }
        return null;
    }

    private static MoveToRangeActionDefinition BuildMoveToRangeAction(
        StringName actionId,
        int desiredMinDistance,
        int desiredMaxDistance,
        IReadOnlyList<StringName> rangeSkillIds,
        StringName aiEvaluationMode,
        bool enableAoeSetupPositioning
    ) => new(
        actionId: actionId,
        scoreBucketId: "",
        actionIntent: BattleAiActionIntent.Positioning,
        aiEvaluationMode: aiEvaluationMode,
        targetSelector: "nearest_enemy",
        desiredMinDistance: desiredMinDistance,
        desiredMaxDistance: desiredMaxDistance,
        rangeSkillIds: rangeSkillIds,
        screeningMode: "none",
        enableAoeSetupPositioning: enableAoeSetupPositioning,
        aoeSetupMinTargetCount: 2,
        aoeSetupTargetCountWeight: 140,
        aoeSetupImprovementWeight: 220,
        aoeSetupFriendlyFirePenalty: 1000,
        screeningMinHpBasisPoints: 4000,
        screeningAllyMinAttackRange: 4,
        screeningEnemyMaxContactRange: 2,
        screeningThreatDistanceBuffer: 2,
        screeningPathBonus: 45
    );

    private static EnemyAiBrainDefinition BuildBrain(
        StringName brainId,
        MoveToRangeActionDefinition moveAction
    )
    {
        var waitAction = new WaitActionDefinition(
            actionId: "probe_wait",
            scoreBucketId: "",
            actionIntent: BattleAiActionIntent.Positioning,
            activeRestActionBaseScore: 10,
            activeRestMinStaminaResidue: 1
        );
        var state = new EnemyAiStateDefinition(
            "engage",
            new EnemyAiActionDefinition[] { moveAction, waitAction },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        return new EnemyAiBrainDefinition(
            brainId,
            state.StateId,
            BattleAiScoreProfileDefinition.Default,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
    }

    private static BattleUnitState BuildArcherUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        StringName brainId,
        StringName stateId,
        int weaponAttackRange,
        int stamina,
        int movePoints
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
            control_mode = "ai",
            ai_brain_id = brainId,
            ai_state_id = stateId,
        }.WithCombatResourcesForTest(
            hp: 60,
            mp: 0,
            stamina: stamina,
            ap: 2,
            movePoints: movePoints,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 14);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 60);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), 120);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), 6);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 6);

        unit.AddKnownActiveSkill(SkillSuppressiveFire);
        unit.SetKnownSkillLevelTyped(SkillSuppressiveFire, 1);
        unit.AddKnownActiveSkill(SkillPinningShot);
        unit.SetKnownSkillLevelTyped(SkillPinningShot, 1);
        unit.AddKnownActiveSkill(SkillBasicAttack);
        unit.SetKnownSkillLevelTyped(SkillBasicAttack, 1);

        ApplyWeaponProjection(unit, rangeType: "ranged", attackRange: weaponAttackRange);
        return unit;
    }

    private static void GrantMageSkill(BattleUnitState unit, StringName skillId, int level, int mp)
    {
        unit.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), mp);
        unit.SetCurrentMp(mp);
        unit.AddKnownActiveSkill(skillId);
        unit.SetKnownSkillLevelTyped(skillId, level);
    }

    private static BattleUnitState BuildManualTarget(StringName unitId, Vector2I coord)
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = "player",
            control_mode = "manual",
        }.WithCombatResourcesForTest(
            hp: 40,
            mp: 0,
            stamina: 40,
            ap: 2,
            movePoints: 2,
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        foreach (StringName attributeId in UnitBaseAttributes.GetBaseAttributeIdsTyped())
            unit.attribute_snapshot.SetValue(attributeId, 10);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), 40);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), 40);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), 2);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AttackBonus), 4);
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass), 4);
        ApplyWeaponProjection(unit, rangeType: "melee", attackRange: 1);
        return unit;
    }

    private static void ApplyWeaponProjection(
        BattleUnitState unit,
        StringName rangeType,
        int attackRange
    )
    {
        bool isRanged = rangeType == "ranged";
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = isRanged ? "ash_longbow" : "test_sword",
                weapon_profile_type_id = isRanged ? "longbow" : "longsword",
                weapon_range_type = rangeType,
                weapon_family = isRanged ? "bow" : "sword",
                weapon_current_grip = isRanged ? "two_handed" : "one_handed",
                weapon_attack_range = attackRange,
                weapon_one_handed_dice = isRanged
                    ? new WeaponDice()
                    : new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_two_handed_dice = isRanged
                    ? new WeaponDice { dice_count = 1, dice_sides = 8 }
                    : new WeaponDice(),
                weapon_is_versatile = false,
                weapon_uses_two_hands = isRanged,
                weapon_physical_damage_tag = isRanged ? "physical_pierce" : "physical_slash",
            }
        );
    }

    private static RuntimeScope BuildRuntime()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        var runtime = new BattleRuntimeModule();
        runtime.setup(
            null,
            session.GetSkillDefinitionsTyped(),
            session.GetEnemyTemplateDefinitions(),
            session.GetEnemyAiBrainDefinitions(),
            null
        );
        return new RuntimeScope(runtime, session);
    }

    private static BattleState BuildFlatState(Vector2I mapSize)
    {
        var state = new BattleState
        {
            battle_id = "ranged_suppressor_range_contract_regression",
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
                };
                cell.RecalculateRuntimeValues();
                state.SetCell(cell.coord, cell);
            }
        }
        state.RebuildCellColumns();
        return state;
    }

    private void AddUnit(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState unit,
        bool hostile
    )
    {
        state.SetUnit(unit);
        if (hostile)
            state.enemy_unit_ids.Add(unit.unit_id);
        else
            state.ally_unit_ids.Add(unit.unit_id);
        _test.True(
            runtime.GetGridService().PlaceUnit(state, unit, unit.GetAnchorCoord(), true),
            $"Fixture unit {unit.unit_id} should be placeable."
        );
    }

    private static BattleAiContext BuildAiContext(BattleRuntimeModule runtime, BattleUnitState actor)
    {
        runtime._ensure_ai_action_plan_for_unit(actor);
        runtime.TryGetAiActionPlanForUnit(actor.unit_id, out BattleAiRuntimeActionPlan plan);
        var context = new BattleAiContext
        {
            state = runtime._state,
            unit_state = actor,
            grid_service = runtime.GetGridService(),
            runtime_action_plan = plan,
        };
        context.SetSkillDefinitions(runtime.GetSkillDefinitionIndexTyped());
        runtime._bind_ai_helper_services_for_decision(actor, context);
        return context;
    }

    private static void ClearContext(BattleRuntimeModule runtime, BattleAiContext context)
    {
        context?.ClearRuntimeBindings();
        runtime?._runtime_services?.ClearRuntimeBindings();
    }

    private static void DisposeDecision(BattleAiDecision decision)
    {
        decision?.ClearOwnedRuntimeReferences();
    }

    private sealed class RuntimeScope : IDisposable
    {
        private readonly GameSession _session;

        internal RuntimeScope(BattleRuntimeModule runtime, GameSession session)
        {
            Runtime = runtime;
            _session = session;
        }

        internal BattleRuntimeModule Runtime { get; }

        public void Dispose()
        {
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?._state);
            _session?.Dispose();
        }
    }
}
