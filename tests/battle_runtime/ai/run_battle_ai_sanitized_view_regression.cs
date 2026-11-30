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
            TestConsecutiveConcealedDecisionsKeepObservationSidecarsIsolated();
            TestConcealedViewCowDoesNotGrowWithUnrelatedUnits();
            TestPreviewLeavesUnrelatedUnitsBorrowed();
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

    private void TestConsecutiveConcealedDecisionsKeepObservationSidecarsIsolated()
    {
        BattleUnitState playerObserver = BuildAiUnit("player_observer", "player", new Vector2I(1, 2));
        BattleUnitState enemyObserver = BuildAiUnit("enemy_observer", "enemy", new Vector2I(6, 2));
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_consecutive_observers",
            new Vector2I(8, 8),
            new[] { playerObserver },
            new[] { enemyObserver }
        );

        var concealment = new BattleConcealmentService(
            fixture.State,
            fixture.Runtime._grid_service,
            () => 20
        );
        concealment.GrantInvisibility(playerObserver, "player_veil", 60);
        concealment.GrantInvisibility(enemyObserver, "enemy_veil", 60);

        SanitizedBattleView playerFirst = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            fixture.Runtime._grid_service,
            playerObserver
        );
        SanitizedBattleView playerSecond = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            fixture.Runtime._grid_service,
            playerObserver
        );
        SanitizedBattleView enemyView = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            fixture.Runtime._grid_service,
            enemyObserver
        );
        BattleState playerFirstState = playerFirst.UnsafeUnwrapForSanitizedBridge();
        BattleState playerSecondState = playerSecond.UnsafeUnwrapForSanitizedBridge();
        BattleState enemyState = enemyView.UnsafeUnwrapForSanitizedBridge();

        _test.True(
            playerFirst.IsDetachedObservedCopy && playerSecond.IsDetachedObservedCopy && enemyView.IsDetachedObservedCopy,
            "Each concealed decision must use an observed detached state."
        );
        _test.False(
            ReferenceEquals(playerFirstState, playerSecondState) || ReferenceEquals(playerFirstState, enemyState),
            "Consecutive decisions and different observers must not share a mutable observed BattleState."
        );
        _test.False(
            playerFirstState.SharesBorrowedObservationProjectionsWith(playerSecondState)
                || playerFirstState.SharesBorrowedObservationProjectionsWith(enemyState),
            "Consecutive decisions and different observers must not share frozen observation sidecars."
        );
        _test.True(
            playerFirst.ContainsUnit(playerObserver.unit_id) && !playerFirst.ContainsUnit(enemyObserver.unit_id),
            "Player observer must keep itself and omit the concealed enemy."
        );
        _test.True(
            enemyView.ContainsUnit(enemyObserver.unit_id) && !enemyView.ContainsUnit(playerObserver.unit_id),
            "Enemy observer must keep itself and omit the concealed player."
        );
        _test.True(
            playerFirst.ContainsUnit(playerObserver.unit_id) && !playerFirst.ContainsUnit(enemyObserver.unit_id),
            "Building later observer views must not change the first observer's roster."
        );
        _test.True(
            playerObserver.ConcealmentState.FrozenObservationProjection == null
                && enemyObserver.ConcealmentState.FrozenObservationProjection == null,
            "Observed-decision facts must remain detached from live unit state."
        );

        // The decision bridge must bind the observed state, never silently fall back to the
        // live board's movement cache. Today a fresh observed state intentionally rebuilds its
        // decision-scoped movement snapshot/cache; this is a characterization for any future
        // cache-sharing optimization to replace with an explicit observer-safe contract.
        BattleAiContext firstContext = fixture.Runtime._prepare_ai_context_for_decision(
            playerObserver,
            playerFirst
        );
        fixture.Runtime._bind_ai_helper_services_for_decision(playerObserver, firstContext);
        ActorNavigationGrid firstGrid = fixture.Runtime._runtime_services.AiMovementQuery
            .GetOrBakeActorNavigationGrid(playerObserver.unit_id);
        BattleMovementQueryService.CacheDiagnostics firstCache = fixture.Runtime._runtime_services
            .AiMovementQuery.CaptureCacheDiagnostics();
        MacroNavigationDiagnostics firstMacro = fixture.Runtime._runtime_services.AiMovementQuery
            .CaptureMacroNavigationDiagnostics();
        _test.True(firstGrid != null && firstCache.DecisionBound,
            "First concealed decision must bind a movement cache to its observed state.");
        _test.True(firstMacro.TopologyCacheMisses >= 1,
            "First concealed decision must construct its own macro topology rather than borrow live cache state.");

        fixture.Runtime._runtime_services.ClearRuntimeBindings();
        BattleAiContext secondContext = fixture.Runtime._prepare_ai_context_for_decision(
            playerObserver,
            playerSecond
        );
        fixture.Runtime._bind_ai_helper_services_for_decision(playerObserver, secondContext);
        ActorNavigationGrid secondGrid = fixture.Runtime._runtime_services.AiMovementQuery
            .GetOrBakeActorNavigationGrid(playerObserver.unit_id);
        BattleMovementQueryService.CacheDiagnostics secondCache = fixture.Runtime._runtime_services
            .AiMovementQuery.CaptureCacheDiagnostics();
        MacroNavigationDiagnostics secondMacro = fixture.Runtime._runtime_services.AiMovementQuery
            .CaptureMacroNavigationDiagnostics();
        _test.True(secondGrid != null && secondCache.DecisionBound,
            "Second concealed decision must bind a fresh movement cache to its own observed state.");
        _test.Eq(secondCache.SnapshotRebuildCount, 1L,
            "A new observed state identity must reconstruct one decision movement snapshot.");
        _test.Eq(secondMacro.TopologyCacheHits, 0L,
            "Consecutive concealed decisions must not reuse a macro topology keyed to a prior observed state.");
        _test.True(secondMacro.TopologyCacheMisses >= 1,
            "Consecutive concealed decisions must reconstruct their macro topology after observed-state replacement.");
        fixture.Runtime._runtime_services.ClearRuntimeBindings();
    }

    private void TestConcealedViewCowDoesNotGrowWithUnrelatedUnits()
    {
        BattleUnitState actor = BuildAiUnit("actor", "player", new Vector2I(1, 2));
        BattleUnitState hiddenEnemy = BuildAiUnit("hidden_enemy", "enemy", new Vector2I(3, 2));
        var allies = new BattleUnitState[9];
        var enemies = new BattleUnitState[9];
        for (int index = 0; index < allies.Length; index++)
        {
            allies[index] = BuildAiUnit($"ally_{index}", "player", new Vector2I(1 + index % 3, 4 + index / 3));
            enemies[index] = BuildAiUnit($"enemy_{index}", "enemy", new Vector2I(5 + index % 3, 4 + index / 3));
        }
        var allAllies = new BattleUnitState[allies.Length + 1];
        allAllies[0] = actor;
        Array.Copy(allies, 0, allAllies, 1, allies.Length);
        var allEnemies = new BattleUnitState[enemies.Length + 1];
        allEnemies[0] = hiddenEnemy;
        Array.Copy(enemies, 0, allEnemies, 1, enemies.Length);
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "sanitized_cow_unrelated_growth",
            new Vector2I(8, 8),
            allAllies,
            allEnemies
        );

        var concealment = new BattleConcealmentService(
            fixture.State,
            fixture.Runtime._grid_service,
            () => 20
        );
        concealment.GrantInvisibility(hiddenEnemy, "veil", 60);
        BattlePreviewCopyDiagnostics.Reset();

        SanitizedBattleView view = BattleObservationRules.CreateSanitizedView(
            fixture.State,
            fixture.Runtime._grid_service,
            actor
        );
        BattleState observed = view.UnsafeUnwrapForSanitizedBridge();
        BattlePreviewCopyDiagnosticsSnapshot afterObserved = BattlePreviewCopyDiagnostics.Capture();
        _test.Eq(observed.OwnedUnitOverlayCount, 0,
            "Observed sidecar construction must keep visible unrelated units borrowed.");
        _test.True(
            observed.TryResolveUnitReadOnly(allies[8].unit_id, out BattleUnitState borrowedAlly)
                && ReferenceEquals(borrowedAlly, allies[8]),
            "Observed view must borrow unrelated visible units even on a larger roster."
        );
        if (BattlePreviewCopyDiagnostics.IsEnabled)
        {
            _test.Eq(afterObserved.UnitClones, 0L,
                "Observed sidecar construction must not clone every visible unit as the roster grows.");
            _test.Eq(afterObserved.CellClones, 1L,
                "Observed sidecar construction may clone only the concealed unit's occupied cell to clear it, not cells for unrelated units.");
        }

        (SanitizedBattleView branch, BattleUnitState branchActor) =
            BattleAiSanitizedBridge.CreateDetachedBranch(view);
        BattleState branchState = branch.UnsafeUnwrapForSanitizedBridge();
        BattlePreviewCopyDiagnosticsSnapshot afterBranch = BattlePreviewCopyDiagnostics.Capture();
        _test.True(branchActor != null && branch.ContainsUnit(actor.unit_id),
            "Detached command branch must retain its actor.");
        _test.Eq(branchState.OwnedUnitOverlayCount, 1,
            "Forking an observed sidecar must clone only the decision actor, not unrelated visible units.");
        _test.True(
            branchState.TryResolveUnitReadOnly(allies[8].unit_id, out BattleUnitState branchBorrowedAlly)
                && ReferenceEquals(branchBorrowedAlly, allies[8]),
            "Forked observed branch must keep unrelated visible units borrowed."
        );
        if (BattlePreviewCopyDiagnostics.IsEnabled)
        {
            _test.Eq(afterBranch.UnitClones - afterObserved.UnitClones, 1L,
                "Forking an observed sidecar must add exactly one actor clone regardless of unrelated roster growth.");
        }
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

    private void TestPreviewLeavesUnrelatedUnitsBorrowed()
    {
        foreach (bool concealed in new[] { false, true })
        {
            BattleUnitState actor = BuildAiUnit("actor", "player", new Vector2I(1, 2));
            BattleUnitState ally = BuildAiUnit("ally", "player", new Vector2I(1, 5));
            BattleUnitState target = BuildAiUnit("target", "enemy", new Vector2I(6, 2));
            BattleUnitState subject = BuildAiUnit("subject", "enemy", new Vector2I(3, 2));
            using var fixture = BattleTestFixture.CreateFlatBattle(
                "sanitized_unit_ownership", new Vector2I(8, 8), new[] { actor, ally }, new[] { target, subject });
            if (concealed)
            {
                var concealment = new BattleConcealmentService(fixture.State, fixture.Runtime._grid_service, () => 20);
                concealment.GrantInvisibility(subject, "veil", 60);
            }

            var view = BattleObservationRules.CreateSanitizedView(fixture.State, fixture.Runtime._grid_service, actor);
            var sanitizedState = view.UnsafeUnwrapForSanitizedBridge();
            AssertBorrowed(sanitizedState, "observed board");
            var (branch, _) = BattleAiSanitizedBridge.CreateDetachedBranch(view);
            AssertBorrowed(branch.UnsafeUnwrapForSanitizedBridge(), "forked board");
            var move = fixture.Runtime.PreviewCommandOnSanitizedView(view, new BattleCommand
            {
                CommandKind = BattleCommandKind.Move,
                unit_id = actor.unit_id,
                target_coord = new Vector2I(2, 2),
            });
            _test.True(move?.allowed == true, "the same move should remain legal on both views.");
            AssertBorrowed(sanitizedState, "board after canonical move preview");
            var workingSet = BattleDamagePreviewWorkingSet.CreateDetached(actor, target, sanitizedState);
            _test.True(workingSet?.TargetPreview != null, "damage preview should own its required target.");
            AssertBorrowed(workingSet?.BattleState, "damage working set with default root");

            void AssertBorrowed(BattleState state, string stage)
            {
                _test.True(state != null && state.TryResolveUnitReadOnly(ally.unit_id, out var unit)
                    && ReferenceEquals(unit, ally), $"{stage} should keep the unrelated ally borrowed (concealed={concealed}).");
            }
        }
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
