using System;
using Godot;

public partial class run_battle_ai_sanitized_view_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestZeroConcealedDecisionWrapsLiveStateZeroCopy();
            TestConcealedDecisionSharesSingleDetachedViewAcrossAllServices();
            TestPreviewPortDoesNotLeakConcealedUnitsOrMutateLiveState();
            TestDefensiveFacingThroughSanitizedViewIgnoresConcealedEnemies();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Battle AI sanitized view regression"));
    }

    private static BattleUnitState BuildAiUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        int movePoints = 6
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, factionId, coord, currentAp: 2, currentHp: 100);
        unit.ControlModeKind = BattleUnitControlMode.Ai;
        unit.SetCurrentMovePoints(movePoints);
        return unit;
    }

    private void TestZeroConcealedDecisionWrapsLiveStateZeroCopy()
    {
        BattleUnitState actor = BuildAiUnit("actor", "player", new Vector2I(1, 2));
        BattleUnitState enemy = BuildAiUnit("enemy", "enemy", new Vector2I(5, 2));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_zero_concealed",
            new Vector2I(8, 8),
            new[] { actor },
            new[] { enemy }
        );

        BattleRuntimeModule runtime = fixture.Runtime;
        SanitizedBattleView sanitizedView = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            runtime._grid_service,
            actor
        );
        _test.True(sanitizedView.IsValid, "zero-concealed sanitized view should be valid.");
        _test.False(
            sanitizedView.IsDetachedObservedCopy,
            "zero-concealed decision should wrap live state zero-copy."
        );
        _test.True(
            ReferenceEquals(sanitizedView.UnsafeUnwrapForSanitizedBridge(), fixture.State),
            "zero-concealed sanitized view should wrap the live BattleState reference directly."
        );

        BattleAiContext aiContext = runtime._prepare_ai_context_for_decision(actor, sanitizedView);
        runtime._bind_ai_helper_services_for_decision(actor, aiContext);

        BattleAiPreviewPortBridgeService previewBridge = runtime._moduleBorrowers.AiPreviewPortBridge;
        _test.True(aiContext.SanitizedView.IsValid, "AiContext should hold a valid SanitizedBattleView.");
        _test.False(
            aiContext.SanitizedView.IsDetachedObservedCopy,
            "AiContext sanitized view should stay zero-copy when no units are concealed."
        );
        _test.True(
            ReferenceEquals(aiContext.PreviewPort, previewBridge),
            "AiContext.PreviewPort should be bound to AiPreviewPortBridge."
        );
        _test.True(
            ReferenceEquals(
                runtime._runtime_services.AiQuery.SanitizedView.UnsafeUnwrapForSanitizedBridge(),
                fixture.State
            ),
            "AiQuery should share the zero-copy live sanitized view."
        );
        _test.True(
            ReferenceEquals(
                runtime._runtime_services.AiScoreContextAdapter.SanitizedView.UnsafeUnwrapForSanitizedBridge(),
                fixture.State
            ),
            "AiScoreContextAdapter should share the zero-copy live sanitized view."
        );
        _test.True(
            previewBridge.HasDecisionScope
                && ReferenceEquals(
                    previewBridge.ActiveSanitizedView.UnsafeUnwrapForSanitizedBridge(),
                    fixture.State
                ),
            "AiPreviewPortBridge should share the zero-copy live sanitized view."
        );
        _test.True(
            runtime._runtime_services.AiQuery.GetUnitSnapshot(enemy.unit_id) != null,
            "AiQuery should see visible enemies on the zero-copy view."
        );
        _test.True(
            runtime._runtime_services.HasAiRuntimeBindings,
            "BattleRuntimeServices should report active AI runtime bindings while bound."
        );

        runtime._runtime_services.ClearRuntimeBindings();

        _test.False(aiContext.SanitizedView.IsValid, "ClearRuntimeBindings must clear AiContext.SanitizedView.");
        _test.True(aiContext.PreviewPort == null, "ClearRuntimeBindings must clear AiContext.PreviewPort.");
        _test.False(aiContext.HasRuntimeBindings, "AiContext.HasRuntimeBindings must be false after clear.");
        _test.False(
            runtime._runtime_services.AiQuery.HasRuntimeBindings,
            "AiQuery.HasRuntimeBindings must be false after clear."
        );
        _test.False(
            runtime._runtime_services.AiScoreContextAdapter.HasRuntimeBindings,
            "AiScoreContextAdapter.HasRuntimeBindings must be false after clear."
        );
        _test.False(
            previewBridge.HasDecisionScope,
            "AiPreviewPortBridge decision scope must be cleared by ClearRuntimeBindings."
        );
        _test.False(
            runtime._runtime_services.HasAiRuntimeBindings,
            "BattleRuntimeServices.HasAiRuntimeBindings must be false after clear."
        );
    }

    private void TestConcealedDecisionSharesSingleDetachedViewAcrossAllServices()
    {
        BattleUnitState actor = BuildAiUnit("actor", "player", new Vector2I(1, 2));
        BattleUnitState hiddenEnemy = BuildAiUnit("hidden_enemy", "enemy", new Vector2I(3, 2));
        BattleUnitState visibleEnemy = BuildAiUnit("visible_enemy", "enemy", new Vector2I(6, 2));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_concealed_shared",
            new Vector2I(8, 8),
            new[] { actor },
            new[] { hiddenEnemy, visibleEnemy }
        );

        BattleRuntimeModule runtime = fixture.Runtime;
        var concealment = new BattleConcealmentService(fixture.State, runtime._grid_service, () => 20);
        concealment.GrantInvisibility(hiddenEnemy, "veil", 60);
        concealment.EmitSound(hiddenEnemy, BattleSoundKind.Footstep);

        SanitizedBattleView sanitizedView = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            runtime._grid_service,
            actor
        );
        BattleState detachedState = sanitizedView.UnsafeUnwrapForSanitizedBridge();
        _test.True(sanitizedView.IsValid, "concealed sanitized view should be valid.");
        _test.True(
            sanitizedView.IsDetachedObservedCopy,
            "concealed decision should allocate a detached observed view."
        );
        _test.False(
            ReferenceEquals(detachedState, fixture.State),
            "concealed sanitized view must not alias the live BattleState."
        );
        _test.False(
            sanitizedView.ContainsUnit(hiddenEnemy.unit_id),
            "concealed enemy must be omitted from SanitizedBattleView."
        );
        _test.True(
            sanitizedView.ContainsUnit(visibleEnemy.unit_id),
            "visible enemy must remain present in SanitizedBattleView."
        );
        _test.True(
            sanitizedView.ObservationClues.Count >= 1,
            "sanitized view should preserve faction observation clues."
        );
        _test.Eq(
            sanitizedView.ObservationClues[0].Coord,
            new Vector2I(3, 2),
            "sanitized view clue should record the last-known sound coordinate."
        );

        BattleAiContext aiContext = runtime._prepare_ai_context_for_decision(actor, sanitizedView);
        runtime._bind_ai_helper_services_for_decision(actor, aiContext);

        BattleAiPreviewPortBridgeService previewBridge = runtime._moduleBorrowers.AiPreviewPortBridge;
        _test.True(
            ReferenceEquals(aiContext.SanitizedView.UnsafeUnwrapForSanitizedBridge(), detachedState),
            "AiContext should receive the exact single detached view."
        );
        _test.True(
            ReferenceEquals(aiContext.state, detachedState),
            "AiContext.state should be aligned to the single detached view."
        );
        _test.True(
            ReferenceEquals(
                runtime._runtime_services.AiQuery.SanitizedView.UnsafeUnwrapForSanitizedBridge(),
                detachedState
            ),
            "AiQuery should share the exact single detached view."
        );
        _test.True(
            ReferenceEquals(
                runtime._runtime_services.AiScoreContextAdapter.SanitizedView.UnsafeUnwrapForSanitizedBridge(),
                detachedState
            ),
            "AiScoreContextAdapter should share the exact single detached view."
        );
        _test.True(
            ReferenceEquals(
                previewBridge.ActiveSanitizedView.UnsafeUnwrapForSanitizedBridge(),
                detachedState
            ),
            "AiPreviewPortBridge should share the exact single detached view."
        );
        _test.True(
            runtime._runtime_services.AiQuery.GetUnitSnapshot(hiddenEnemy.unit_id) == null,
            "AiQuery must not return snapshots for concealed enemies."
        );
        _test.True(
            runtime._runtime_services.AiQuery.GetUnitSnapshot(visibleEnemy.unit_id) != null,
            "AiQuery must still return snapshots for visible enemies."
        );

        MovementReachabilityResult pathToHiddenCell =
            runtime._runtime_services.AiMovementQuery.resolve_current_turn_path_target(
                actor.unit_id,
                actor.GetAnchorCoord(),
                new Vector2I(3, 2),
                6
            );
        _test.True(
            pathToHiddenCell?.Ok == true && pathToHiddenCell.TargetCoord == new Vector2I(3, 2),
            "AiMovementQuery must run against the sanitized view and not treat the concealed enemy's tile as blocked."
        );

        runtime._runtime_services.ClearRuntimeBindings();
        _test.False(
            runtime._runtime_services.HasAiRuntimeBindings,
            "All decision-scoped sanitized bindings should be cleared after ClearRuntimeBindings."
        );
    }

    private void TestPreviewPortDoesNotLeakConcealedUnitsOrMutateLiveState()
    {
        BattleUnitState actor = BuildAiUnit("actor", "player", new Vector2I(1, 2), movePoints: 6);
        BattleUnitState hiddenEnemy = BuildAiUnit("hidden_enemy", "enemy", new Vector2I(3, 2));
        BattleUnitState visibleEnemy = BuildAiUnit("visible_enemy", "enemy", new Vector2I(6, 2));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_preview_port",
            new Vector2I(8, 8),
            new[] { actor },
            new[] { hiddenEnemy, visibleEnemy }
        );

        BattleRuntimeModule runtime = fixture.Runtime;
        var concealment = new BattleConcealmentService(fixture.State, runtime._grid_service, () => 20);
        concealment.GrantInvisibility(hiddenEnemy, "veil", 60);

        SanitizedBattleView sanitizedView = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            runtime._grid_service,
            actor
        );
        BattleAiContext aiContext = runtime._prepare_ai_context_for_decision(actor, sanitizedView);
        runtime._bind_ai_helper_services_for_decision(actor, aiContext);

        var moveOntoHiddenTile = new BattleCommand
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = actor.unit_id,
            target_coord = new Vector2I(3, 2),
        };
        BattlePreview portPreview = aiContext.PreviewPort.PreviewCommand(moveOntoHiddenTile);
        _test.True(
            portPreview?.allowed == true,
            "IBattleAiPreviewPort.PreviewCommand must not leak concealed enemy occupancy."
        );
        _test.Eq(
            actor.GetAnchorCoord(),
            new Vector2I(1, 2),
            "PreviewCommand must not mutate live actor coordinates."
        );
        _test.Eq(
            fixture.State.GetCell(new Vector2I(3, 2)).occupant_unit_id,
            hiddenEnemy.unit_id,
            "PreviewCommand must not mutate live cell occupancy."
        );

        int liveMovePointsBeforeBranch = actor.GetCurrentMovePoints();
        (SanitizedBattleView detachedBranch, BattleUnitState branchActor) =
            BattleAiSanitizedBridge.CreateDetachedBranch(aiContext.SanitizedView);
        _test.True(
            detachedBranch.IsValid && detachedBranch.IsDetachedObservedCopy && branchActor != null,
            "CreateDetachedBranch should produce an isolated sanitized branch and actor."
        );
        branchActor.SetCurrentMovePoints(4);
        BattlePreview detachedPreview = aiContext.PreviewPort.PreviewDetachedCommand(
            detachedBranch,
            moveOntoHiddenTile
        );
        _test.True(
            detachedPreview?.allowed == true,
            "IBattleAiPreviewPort.PreviewDetachedCommand should allow legal movement on the detached sanitized branch."
        );
        _test.Eq(
            actor.GetCurrentMovePoints(),
            liveMovePointsBeforeBranch,
            "PreviewDetachedCommand and branch edits must not mutate live actor resources."
        );

        runtime._runtime_services.ClearRuntimeBindings();

        // Also verify PreviewDetachedCommand refuses a non-detached live view.
        BattleUnitState liveActor = BuildAiUnit("live_actor", "player", new Vector2I(1, 2), movePoints: 6);
        BattleUnitState liveEnemy = BuildAiUnit("live_enemy", "enemy", new Vector2I(6, 2));
        using BattleTestFixture liveFixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_preview_port_reject_live",
            new Vector2I(8, 8),
            new[] { liveActor },
            new[] { liveEnemy }
        );
        SanitizedBattleView zeroCopyLiveView = BattleObservationRules.CreateSanitizedView(
            liveFixture.State,
            liveFixture.Runtime._grid_service,
            liveActor
        );
        IBattleAiPreviewPort livePreviewPort = liveFixture.Runtime._moduleBorrowers.AiPreviewPortBridge;
        bool rejectedLive = false;
        try
        {
            livePreviewPort.PreviewDetachedCommand(
                zeroCopyLiveView,
                new BattleCommand
                {
                    CommandKind = BattleCommandKind.Move,
                    unit_id = liveActor.unit_id,
                    target_coord = new Vector2I(2, 2),
                }
            );
        }
        catch (ArgumentException)
        {
            rejectedLive = true;
        }
        _test.True(
            rejectedLive,
            "PreviewDetachedCommand must reject a zero-copy view wrapping live BattleState."
        );
    }

    private void TestDefensiveFacingThroughSanitizedViewIgnoresConcealedEnemies()
    {
        BattleUnitState actor = BuildAiUnit("actor", "player", new Vector2I(3, 3));
        actor.SetFacing(BattleFacing.North);
        BattleUnitState closerHiddenEnemy = BuildAiUnit("closer_hidden", "enemy", new Vector2I(1, 3));
        BattleUnitState fartherVisibleEnemy = BuildAiUnit("farther_visible", "enemy", new Vector2I(6, 3));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_defensive_facing",
            new Vector2I(8, 8),
            new[] { actor },
            new[] { closerHiddenEnemy, fartherVisibleEnemy }
        );

        BattleRuntimeModule runtime = fixture.Runtime;
        var concealment = new BattleConcealmentService(fixture.State, runtime._grid_service, () => 20);
        concealment.GrantInvisibility(closerHiddenEnemy, "veil", 60);

        SanitizedBattleView sanitizedView = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            runtime._grid_service,
            actor
        );
        _test.Eq(
            BattleFacingRules.ChooseDefensiveFacing(sanitizedView),
            BattleFacing.East,
            "ChooseDefensiveFacing(SanitizedBattleView) should face the visible enemy east and ignore the closer concealed enemy west."
        );

        using BattleEventBatch waitBatch = runtime.IssueCommand(
            new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = actor.unit_id }
        );
        _test.Eq(
            actor.Facing,
            BattleFacing.East,
            "BattleRuntimeModule AI end-of-turn facing must ignore concealed enemies."
        );

        // When only a concealed enemy exists, AI facing must keep its current facing.
        BattleUnitState soloActor = BuildAiUnit("solo_actor", "player", new Vector2I(3, 3));
        soloActor.SetFacing(BattleFacing.North);
        BattleUnitState onlyHiddenEnemy = BuildAiUnit("only_hidden", "enemy", new Vector2I(3, 5));
        using BattleTestFixture soloFixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_defensive_facing_only_hidden",
            new Vector2I(8, 8),
            new[] { soloActor },
            new[] { onlyHiddenEnemy }
        );
        var soloConcealment = new BattleConcealmentService(
            soloFixture.State,
            soloFixture.Runtime._grid_service,
            () => 20
        );
        soloConcealment.GrantInvisibility(onlyHiddenEnemy, "veil", 60);
        SanitizedBattleView soloView = BattleObservationRules.CreateSanitizedView(
            soloFixture.State,
            soloFixture.Runtime._grid_service,
            soloActor
        );
        _test.Eq(
            BattleFacingRules.ChooseDefensiveFacing(soloView),
            BattleFacing.North,
            "ChooseDefensiveFacing(SanitizedBattleView) must keep current facing when all enemies are concealed."
        );
        using BattleEventBatch soloWaitBatch = soloFixture.Runtime.IssueCommand(
            new BattleCommand { CommandKind = BattleCommandKind.Wait, unit_id = soloActor.unit_id }
        );
        _test.Eq(
            soloActor.Facing,
            BattleFacing.North,
            "BattleRuntimeModule AI end-of-turn facing must not turn toward the sole concealed enemy."
        );
    }
}
