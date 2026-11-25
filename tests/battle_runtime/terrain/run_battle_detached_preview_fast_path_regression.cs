using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_detached_preview_fast_path_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestDetachedPreviewSkipsCellColumnRebuildWhileLiveKeepsColumns();
            TestUnmodifiedDetachedPreviewSharesReadOnlyRuntimeEdgeFaces();
            TestDetachedPreviewTemporaryEdgeMutationPrivatizesWithoutTouchingLiveRoot();
            TestDetachedPreviewHeightMutationPrivatizesWithoutTouchingLiveRoot();
            TestDetachedPreviewSourceBoundTemporaryEdgeInvalidatesOnDeadOverrideOrUnitRemoval();
            TestMovementServiceFastPathMatchesObservedBehaviorWithAndWithoutConcealment();

            RequestTestExit(_test.Finish("Battle detached preview fast-path regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"Battle detached preview fast-path regression crashed: {exception}"
            );
            RequestTestExit(_test.Finish("Battle detached preview fast-path regression", 1));
        }
    }

    private void TestDetachedPreviewSkipsCellColumnRebuildWhileLiveKeepsColumns()
    {
        BattleState liveState = BuildHeightBoard();
        BattleDetachedPreviewState detached = null;
        try
        {
            var edgeService = new BattleEdgeService();
            _test.Eq(
                liveState.CellColumnCount,
                liveState.CellCount,
                "live board should retain full cell_columns."
            );

            detached = BattleDetachedPreviewState.Create(liveState);
            _test.Eq(
                detached.State.CellCount,
                liveState.CellCount,
                "detached preview should duplicate all surface cells."
            );
            _test.Eq(
                detached.State.CellColumnCount,
                0,
                "detached preview should skip rebuilding cell_columns."
            );
            _test.Eq(
                liveState.CellColumnCount,
                liveState.CellCount,
                "creating detached preview must not disturb live board cell_columns."
            );

            // Even when live runtime edge faces have not been populated yet, querying edges
            // on the detached preview must read surfaceCell.current_height directly without
            // forcing RebuildCellColumns().
            BattleEdgeFaceState detachedDrop = edgeService.GetEdgeFace(
                detached.State,
                new Vector2I(0, 0),
                new Vector2I(1, 0)
            );
            _test.True(detachedDrop != null, "detached preview should build edge face directly from surface cells.");
            _test.Eq(
                detached.State.CellColumnCount,
                0,
                "BattleEdgeService must not rebuild cell_columns on detached preview."
            );
            if (detachedDrop != null)
            {
                _test.Eq(detachedDrop.from_height, 3, "detached edge face should read origin surface current_height.");
                _test.Eq(detachedDrop.to_height, 0, "detached edge face should read neighbor surface current_height.");
                _test.Eq(detachedDrop.height_difference, 3, "detached edge face height_difference should match.");
                _test.Eq(detachedDrop.drop_layers, 3, "detached edge face drop_layers should match.");
            }
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(detached?.State);
            BattleTestFixture.DisposeBattleState(liveState);
        }
    }

    private void TestUnmodifiedDetachedPreviewSharesReadOnlyRuntimeEdgeFaces()
    {
        BattleState liveState = BuildHeightBoard();
        BattleDetachedPreviewState detached = null;
        try
        {
            var edgeService = new BattleEdgeService();
            BattleEdgeFaceState liveEdge = edgeService.GetEdgeFace(
                liveState,
                new Vector2I(0, 0),
                new Vector2I(1, 0)
            );
            _test.True(liveEdge != null, "live board should build runtime edge faces.");
            _test.False(liveState.runtime_edges_dirty, "live board edge cache should be clean after query.");
            _test.True(liveState.RuntimeEdgeFaceCount > 0, "live board should have populated edge faces.");

            IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> liveCacheRef =
                liveState.ProjectRuntimeEdgeFaces();

            detached = BattleDetachedPreviewState.Create(liveState);
            _test.False(
                detached.State.runtime_edges_dirty,
                "unmodified detached preview should borrow clean runtime edge faces without marking dirty."
            );
            _test.Eq(
                detached.State.RuntimeEdgeFaceCount,
                liveState.RuntimeEdgeFaceCount,
                "detached preview should report identical RuntimeEdgeFaceCount."
            );
            _test.True(
                ReferenceEquals(detached.State.ProjectRuntimeEdgeFaces(), liveCacheRef),
                "unmodified detached preview should share read-only reference to live runtime edge faces."
            );

            BattleEdgeFaceState previewEdge = edgeService.GetEdgeFace(
                detached.State,
                new Vector2I(0, 0),
                new Vector2I(1, 0)
            );
            _test.True(
                ReferenceEquals(previewEdge, liveEdge),
                "querying unmodified detached preview should reuse borrowed edge face without rebuilding."
            );
            _test.Eq(
                detached.State.CellColumnCount,
                0,
                "querying borrowed edge faces must keep CellColumnCount == 0."
            );

            // Disposing/clearing the detached preview must release the borrow without mutating live root.
            BattleTestFixture.DisposeBattleState(detached.State);
            detached = null;

            _test.False(
                liveState.runtime_edges_dirty,
                "disposing detached preview must not dirty live root edge cache."
            );
            _test.True(
                liveState.RuntimeEdgeFaceCount > 0,
                "disposing detached preview must not clear live root edge faces."
            );
            _test.True(
                ReferenceEquals(
                    edgeService.GetEdgeFace(liveState, new Vector2I(0, 0), new Vector2I(1, 0)),
                    liveEdge
                ),
                "live root edge face entries must remain intact after detached preview disposal."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(detached?.State);
            BattleTestFixture.DisposeBattleState(liveState);
        }
    }

    private void TestDetachedPreviewTemporaryEdgeMutationPrivatizesWithoutTouchingLiveRoot()
    {
        BattleState liveState = BuildHeightBoard();
        BattleDetachedPreviewState detached = null;
        try
        {
            var edgeService = new BattleEdgeService();
            BattleEdgeFaceState liveFlatBefore = edgeService.GetEdgeFace(
                liveState,
                new Vector2I(1, 0),
                new Vector2I(2, 0)
            );
            _test.True(
                edgeService.IsTraversableBetween(liveState, new Vector2I(1, 0), new Vector2I(2, 0)),
                "flat edge (1,0)->(2,0) should initially be traversable on live board."
            );

            IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> liveCacheRef =
                liveState.ProjectRuntimeEdgeFaces();

            detached = BattleDetachedPreviewState.Create(liveState);
            _test.True(
                ReferenceEquals(detached.State.ProjectRuntimeEdgeFaces(), liveCacheRef),
                "detached preview should initially borrow live edge cache."
            );

            _test.True(
                detached.State.PutTemporaryEdgeFeature(
                    BuildTemporaryWall(new Vector2I(1, 0), Vector2I.Right),
                    refreshExisting: false,
                    maxActiveEdges: 0
                ),
                "detached preview should accept temporary wall."
            );
            _test.True(
                detached.State.runtime_edges_dirty,
                "putting temporary edge feature on detached preview must mark preview dirty."
            );
            _test.False(
                ReferenceEquals(detached.State.ProjectRuntimeEdgeFaces(), liveCacheRef),
                "mutating temporary edge feature must drop shared borrow immediately."
            );

            BattleEdgeFaceState previewWallEdge = edgeService.GetEdgeFace(
                detached.State,
                new Vector2I(1, 0),
                new Vector2I(2, 0)
            );
            _test.False(
                detached.State.runtime_edges_dirty,
                "detached preview edge cache should be clean after private rebuild."
            );
            _test.True(
                previewWallEdge != null && previewWallEdge.HasFeatureFace() && previewWallEdge.BlocksMove(),
                "detached preview should rebuild private edge face with temporary wall."
            );
            _test.False(
                edgeService.IsTraversableBetween(detached.State, new Vector2I(1, 0), new Vector2I(2, 0)),
                "temporary wall should block traversal on detached preview."
            );
            _test.Eq(
                detached.State.CellColumnCount,
                0,
                "rebuilding private edge faces on detached preview must still avoid cell_columns rebuild."
            );

            // Live root must remain 100% untouched.
            _test.False(liveState.runtime_edges_dirty, "live root must stay clean.");
            _test.True(
                ReferenceEquals(liveState.ProjectRuntimeEdgeFaces(), liveCacheRef),
                "live root edge cache reference must remain unchanged."
            );
            BattleEdgeFaceState liveFlatAfter = edgeService.GetEdgeFace(
                liveState,
                new Vector2I(1, 0),
                new Vector2I(2, 0)
            );
            _test.True(
                ReferenceEquals(liveFlatAfter, liveFlatBefore),
                "live root edge face instance must remain untouched."
            );
            _test.True(
                edgeService.IsTraversableBetween(liveState, new Vector2I(1, 0), new Vector2I(2, 0)),
                "live root edge must remain traversable."
            );
            _test.False(
                liveFlatAfter != null && liveFlatAfter.HasFeatureFace(),
                "live root edge must not acquire temporary wall feature."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(detached?.State);
            BattleTestFixture.DisposeBattleState(liveState);
        }
    }

    private void TestDetachedPreviewHeightMutationPrivatizesWithoutTouchingLiveRoot()
    {
        BattleState liveState = BuildHeightBoard();
        BattleDetachedPreviewState detached = null;
        using var gridService = new BattleGridService();
        try
        {
            var edgeService = new BattleEdgeService();
            BattleEdgeFaceState liveFlatBefore = edgeService.GetEdgeFace(
                liveState,
                new Vector2I(1, 0),
                new Vector2I(2, 0)
            );
            _test.True(liveFlatBefore != null && !liveFlatBefore.HasDropFace(), "live edge (1,0)->(2,0) starts flat.");

            IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> liveCacheRef =
                liveState.ProjectRuntimeEdgeFaces();

            detached = BattleDetachedPreviewState.Create(liveState);
            _test.True(
                ReferenceEquals(detached.State.ProjectRuntimeEdgeFaces(), liveCacheRef),
                "detached preview should initially share live edge cache before height change."
            );

            _test.True(
                gridService.ApplyHeightDelta(detached.State, new Vector2I(2, 0), 3),
                "height delta on detached preview should succeed."
            );
            _test.True(
                detached.State.runtime_edges_dirty,
                "height delta on detached preview must mark preview edges dirty."
            );
            _test.False(
                ReferenceEquals(detached.State.ProjectRuntimeEdgeFaces(), liveCacheRef),
                "height delta on detached preview must clear shared edge cache borrow."
            );

            BattleEdgeFaceState previewSteepEdge = edgeService.GetEdgeFace(
                detached.State,
                new Vector2I(1, 0),
                new Vector2I(2, 0)
            );
            _test.True(
                previewSteepEdge != null && previewSteepEdge.height_difference == 3,
                "detached preview edge face should reflect new height difference."
            );
            _test.False(
                edgeService.IsTraversableBetween(detached.State, new Vector2I(1, 0), new Vector2I(2, 0)),
                "raised height cliff should block traversal on detached preview."
            );

            // Live root must remain 100% untouched.
            _test.False(liveState.runtime_edges_dirty, "live root must stay clean after preview height delta.");
            _test.True(
                ReferenceEquals(liveState.ProjectRuntimeEdgeFaces(), liveCacheRef),
                "live root cache reference must stay unchanged after preview height delta."
            );
            _test.Eq(
                liveState.GetCell(new Vector2I(2, 0)).current_height,
                0,
                "live root surface cell height must remain unchanged."
            );
            BattleEdgeFaceState liveFlatAfter = edgeService.GetEdgeFace(
                liveState,
                new Vector2I(1, 0),
                new Vector2I(2, 0)
            );
            _test.True(
                ReferenceEquals(liveFlatAfter, liveFlatBefore),
                "live root edge face must remain identical object."
            );
            _test.True(
                edgeService.IsTraversableBetween(liveState, new Vector2I(1, 0), new Vector2I(2, 0)),
                "live root flat edge must remain traversable."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(detached?.State);
            BattleTestFixture.DisposeBattleState(liveState);
        }
    }

    private void TestDetachedPreviewSourceBoundTemporaryEdgeInvalidatesOnDeadOverrideOrUnitRemoval()
    {
        BattleState liveState = BuildHeightBoard();
        BattleDetachedPreviewState deadOverridePreview = null;
        BattleDetachedPreviewState removedUnitPreview = null;
        BattleUnitState deadCaster = null;
        try
        {
            var edgeService = new BattleEdgeService();
            BattleUnitState caster = BattleTestFixture.BuildUnit("wall_caster", "enemy", new Vector2I(2, 0));
            liveState.SetUnit(caster);
            _test.True(
                liveState.PutTemporaryEdgeFeature(
                    BuildTemporaryWall(new Vector2I(1, 0), Vector2I.Right, sourceUnitId: caster.unit_id),
                    refreshExisting: false,
                    maxActiveEdges: 0
                ),
                "source-bound temporary wall should be installed on live board."
            );
            _test.False(
                edgeService.IsTraversableBetween(liveState, new Vector2I(1, 0), new Vector2I(2, 0)),
                "live board edge should be blocked while caster is alive."
            );

            // Case 1: requiredUnits overrides caster with a dead copy -> must NOT borrow stale wall edge.
            deadCaster = caster.DuplicateForPreview().WithCombatResourcesForTest(hp: 0, isAlive: false);
            deadOverridePreview = BattleDetachedPreviewState.Create(liveState, deadCaster);
            _test.True(
                deadOverridePreview.State.runtime_edges_dirty,
                "dead requiredUnit override for temporary-wall source must not borrow stale edge cache."
            );
            _test.True(
                edgeService.IsTraversableBetween(
                    deadOverridePreview.State,
                    new Vector2I(1, 0),
                    new Vector2I(2, 0)
                ),
                "edge should become traversable when wall source is dead in preview."
            );

            // Case 2: RemoveUnit removes wall source on borrowed preview -> must invalidate borrow.
            removedUnitPreview = BattleDetachedPreviewState.Create(liveState);
            _test.True(
                ReferenceEquals(
                    removedUnitPreview.State.ProjectRuntimeEdgeFaces(),
                    liveState.ProjectRuntimeEdgeFaces()
                ),
                "unmodified preview with living wall source should initially borrow edge cache."
            );
            _test.True(
                removedUnitPreview.State.RemoveUnit(caster.unit_id),
                "removing wall source on preview should succeed."
            );
            _test.True(
                removedUnitPreview.State.runtime_edges_dirty,
                "removing wall source must invalidate borrowed edge cache."
            );
            _test.True(
                edgeService.IsTraversableBetween(
                    removedUnitPreview.State,
                    new Vector2I(1, 0),
                    new Vector2I(2, 0)
                ),
                "edge should become traversable after wall source is removed on preview."
            );
            _test.False(
                edgeService.IsTraversableBetween(liveState, new Vector2I(1, 0), new Vector2I(2, 0)),
                "live root wall must remain intact."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(deadCaster);
            BattleTestFixture.DisposeBattleState(deadOverridePreview?.State);
            BattleTestFixture.DisposeBattleState(removedUnitPreview?.State);
            BattleTestFixture.DisposeBattleState(liveState);
        }
    }

    private void TestMovementServiceFastPathMatchesObservedBehaviorWithAndWithoutConcealment()
    {
        BattleUnitState allyTemplate = BattleTestFixture.BuildUnit("fast_path_ally", "player", new Vector2I(0, 1));
        allyTemplate.SetCurrentMovePoints(6);
        BattleUnitState enemyTemplate = BattleTestFixture.BuildUnit("fast_path_enemy", "enemy", new Vector2I(2, 1));
        enemyTemplate.SetCurrentMovePoints(2);

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "detached_preview_movement_fast_path",
            new Vector2I(5, 3),
            new[] { allyTemplate },
            new[] { enemyTemplate }
        );
        fixture.State.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" })
        );

        BattleUnitState ally = fixture.Allies[0];
        ally.attribute_snapshot.SetValue("move_points", 6);
        ally.SetCurrentMovePoints(6);
        BattleUnitState enemy = fixture.Enemies[0];
        BattleGridService grid = fixture.Runtime._grid_service;
        BattleMovementService movement = fixture.Runtime._movement_service;

        // Warm runtime edge cache so live state is clean before fast-path queries.
        _test.True(
            grid.GetEdgeFace(fixture.State, new Vector2I(0, 1), new Vector2I(1, 1)) != null,
            "live board edge cache should warm cleanly."
        );
        long revisionBefore = fixture.State.MovementGeometryRevision;
        int columnsBefore = fixture.State.CellColumnCount;
        int edgeCountBefore = fixture.State.RuntimeEdgeFaceCount;
        Vector2I allyCoordBefore = ally.GetAnchorCoord();
        StringName enemyCellOccupantBefore = fixture.State.GetCell(new Vector2I(2, 1)).occupant_unit_id;

        // 1) No concealed enemy: fast path runs directly on live state without cloning or mutating.
        _test.True(
            BattleObservationRules.CanTarget(fixture.State, grid, ally, enemy),
            "enemy should initially be visible."
        );
        IReadOnlyList<Vector2I> visibleReachable = movement.GetUnitReachableMoveCoords(ally);
        BattleMovePathResult visiblePathToEnemyCell = movement.ResolveMovePathResultTyped(
            ally,
            new Vector2I(2, 1)
        );
        BattleMovePathResult visiblePathBeyondEnemy = movement.ResolveMovePathResultTyped(
            ally,
            new Vector2I(3, 1)
        );

        _test.False(
            visibleReachable.Contains(new Vector2I(2, 1)),
            "visible enemy cell must not be reachable."
        );
        _test.False(
            visiblePathToEnemyCell.Allowed,
            "path onto visible enemy cell must be rejected."
        );
        _test.True(
            visiblePathBeyondEnemy.Allowed
                && visiblePathBeyondEnemy.Cost == 5
                && !visiblePathBeyondEnemy.Path.Contains(new Vector2I(2, 1)),
            "path beyond visible enemy should detour around (2,1) in 5 steps."
        );
        _test.Eq(
            fixture.State.MovementGeometryRevision,
            revisionBefore,
            "movement fast-path queries must not bump MovementGeometryRevision."
        );
        _test.Eq(
            fixture.State.CellColumnCount,
            columnsBefore,
            "movement fast-path queries must not mutate CellColumnCount."
        );
        _test.Eq(
            fixture.State.RuntimeEdgeFaceCount,
            edgeCountBefore,
            "movement fast-path queries must not disturb RuntimeEdgeFaceCount."
        );
        _test.Eq(
            ally.GetAnchorCoord(),
            allyCoordBefore,
            "movement fast-path queries must not mutate actor anchor coord."
        );
        _test.Eq(
            fixture.State.GetCell(new Vector2I(2, 1)).occupant_unit_id,
            enemyCellOccupantBefore,
            "movement fast-path queries must not mutate cell occupancy."
        );

        // Compare directly against explicit observed preview when no enemy is concealed.
        BattleDetachedPreviewState explicitObserved = BattleObservationRules.CreateObservedPreviewState(
            fixture.State,
            grid,
            ally
        );
        try
        {
            BattleUnitState observedAlly = explicitObserved.GetUnit(ally.unit_id);
            BattleMovePathResult observedDetourPath = grid.ResolveUnitMovePathTyped(
                explicitObserved.State,
                observedAlly,
                observedAlly.GetAnchorCoord(),
                new Vector2I(3, 1),
                movement.GetAvailableMovePoints(observedAlly),
                movement.GetMoveCostForUnitStep
            );
            _test.Eq(
                visiblePathBeyondEnemy.Allowed,
                observedDetourPath.Allowed,
                "fast-path Allowed must match observed preview when no enemy is concealed."
            );
            _test.Eq(
                visiblePathBeyondEnemy.Cost,
                observedDetourPath.Cost,
                "fast-path Cost must match observed preview when no enemy is concealed."
            );
            _test.True(
                visiblePathBeyondEnemy.Path.SequenceEqual(observedDetourPath.Path),
                "fast-path Path must match observed preview when no enemy is concealed."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(explicitObserved.State);
        }

        // 2) Concealed enemy present: must fall back to observed preview and hide enemy occupancy.
        var concealment = new BattleConcealmentService(fixture.State, grid, () => 20);
        concealment.GrantInvisibility(enemy, "veil", 60);
        _test.False(
            BattleObservationRules.CanTarget(fixture.State, grid, ally, enemy),
            "invisible distant enemy must be undetected."
        );

        IReadOnlyList<Vector2I> concealedReachable = movement.GetUnitReachableMoveCoords(ally);
        BattleMovePathResult concealedPathToEnemyCell = movement.ResolveMovePathResultTyped(
            ally,
            new Vector2I(2, 1)
        );
        BattleMovePathResult concealedPathBeyondEnemy = movement.ResolveMovePathResultTyped(
            ally,
            new Vector2I(3, 1)
        );

        _test.True(
            concealedReachable.Contains(new Vector2I(2, 1)),
            "undetected concealed enemy cell must appear reachable in planned movement query."
        );
        _test.True(
            concealedPathToEnemyCell.Allowed && concealedPathToEnemyCell.Cost == 2,
            "planned path onto undetected concealed enemy cell should succeed straight across."
        );
        _test.True(
            concealedPathBeyondEnemy.Allowed
                && concealedPathBeyondEnemy.Cost == 3
                && concealedPathBeyondEnemy.Path.Contains(new Vector2I(2, 1)),
            "planned path beyond undetected concealed enemy should route straight through (2,1)."
        );
        _test.Eq(
            fixture.State.GetCell(new Vector2I(2, 1)).occupant_unit_id,
            enemy.unit_id,
            "concealed movement query must not erase live cell occupancy."
        );

        // 3) Once revealed, fast path resumes and blocks (2,1) identically to initial visible query.
        concealment.Reveal(enemy);
        _test.True(
            BattleObservationRules.CanTarget(fixture.State, grid, ally, enemy),
            "revealed enemy must be observable again."
        );

        IReadOnlyList<Vector2I> revealedReachable = movement.GetUnitReachableMoveCoords(ally);
        BattleMovePathResult revealedPathToEnemyCell = movement.ResolveMovePathResultTyped(
            ally,
            new Vector2I(2, 1)
        );
        BattleMovePathResult revealedPathBeyondEnemy = movement.ResolveMovePathResultTyped(
            ally,
            new Vector2I(3, 1)
        );

        _test.True(
            revealedReachable.SequenceEqual(visibleReachable),
            "reachable coords after reveal must match original visible reachable coords."
        );
        _test.False(
            revealedPathToEnemyCell.Allowed,
            "path onto revealed enemy cell must be blocked again."
        );
        _test.True(
            revealedPathBeyondEnemy.Allowed
                && revealedPathBeyondEnemy.Path.SequenceEqual(visiblePathBeyondEnemy.Path),
            "path beyond revealed enemy must match original detour path."
        );
    }

    private static BattleState BuildHeightBoard()
    {
        var state = new BattleState
        {
            battle_id = "detached_preview_fast_path_height_board",
            phase = "unit_acting",
            map_size = new Vector2I(3, 1),
            timeline = new BattleTimelineState { current_tu = 0 },
        };
        var cells = new List<BattleCellState>
        {
            BuildCell(new Vector2I(0, 0), 3),
            BuildCell(new Vector2I(1, 0), 0),
            BuildCell(new Vector2I(2, 0), 0),
        };
        state.SetCells(cells, rebuildColumns: true);
        return state;
    }

    private static BattleCellState BuildCell(Vector2I coord, int height)
    {
        var cell = new BattleCellState();
        cell.SetCoord(coord);
        cell.SetBaseTerrain("land");
        cell.SetBaseHeight(height);
        cell.SetPassable(true);
        return cell;
    }

    private static BattleTemporaryEdgeFeatureState BuildTemporaryWall(
        Vector2I originCoord,
        Vector2I direction,
        StringName sourceUnitId = null
    )
    {
        return new BattleTemporaryEdgeFeatureState
        {
            OriginCoord = originCoord,
            Direction = direction,
            SourceUnitId = sourceUnitId ?? new StringName(""),
            BindingId = "detached_preview_fast_path_wall",
            ActionId = "detached_preview_fast_path_wall",
            CreatedAtTu = 0,
            ExpiresAtTu = 100,
            Feature = BattleEdgeFeatureState.MakeWall(),
        };
    }
}
