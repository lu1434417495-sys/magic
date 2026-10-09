using System;
using Godot;

public partial class run_movement_query_typed_result_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        TestMovementQueryResultsExposeTypedCollections();
        TestActorPathWorkspaceReusesExactTreeAcrossFocusTargets();
        TestPathTargetPrefersCheapestRouteUnderNonUniformCost();
        TestPathTargetPrefersFewestStepsAtEqualCost();
        TestPathTargetUsesStableCoordOrderAtEqualCostAndSteps();
        RequestTestExit(_test.Finish("Movement query typed result regression"));
    }

    private void TestMovementQueryResultsExposeTypedCollections()
    {
        var service = new BattleMovementQueryService();
        var gridService = new BattleGridService();
        BattleState state = BuildState(new Vector2I(3, 1));
        BattleUnitState actor = BuildUnit("actor", "player", new Vector2I(0, 0));
        BattleUnitState target = BuildUnit("target", "enemy", new Vector2I(2, 0));
        InstallUnit(gridService, state, actor);
        InstallUnit(gridService, state, target);

        service.BeginBattle(1);
        service.Setup(1, state, gridService, FixedMoveCost);

        MovementReachabilityResult reachable = service.CollectReachableAnchors(
            actor.unit_id,
            actor.GetAnchorCoord(),
            1
        );
        _test.True(reachable.Ok, "reachable query 应成功。");
        _test.Eq(reachable.Coords[0], new Vector2I(1, 0), "reachable query 应返回 typed 坐标。");

        MovementDistanceBandResult distanceBand = service.CollectDistanceBandDestinations(
            actor.unit_id,
            target.unit_id,
            1,
            1
        );
        _test.True(distanceBand.Ok, "distance band query 应成功。");
        _test.Eq(distanceBand.Coords[0], new Vector2I(1, 0), "distance band query 应返回 typed 坐标。");

        MovementPathTargetResult pathTargets = service.CollectDistanceBandPathTargetsTyped(
            actor.unit_id,
            target.unit_id,
            1,
            1,
            1,
            0,
            4,
            0,
            false,
            true
        );
        _test.True(pathTargets.Ok, "path target query 应成功。");
        _test.True(pathTargets.Candidates.Count > 0, "path target query 应返回候选。");
        MovementPathTargetCandidate candidate = pathTargets.Candidates[0];
        _test.Eq(candidate.Coord, new Vector2I(1, 0), "path target query 应返回 typed 目标坐标。");
        _test.Eq(candidate.PathCost, 1, "path target query 应返回 typed path cost。");

        BattleMovementQueryService.CacheDiagnostics firstDiagnostics =
            service.CaptureCacheDiagnostics();
        _test.Eq(firstDiagnostics.PathTargetCacheMissCount, 1L, "首次 path query 应记一次 miss。");
        _test.Eq(firstDiagnostics.PathTargetCacheHitCount, 0L, "首次 path query 不应命中 cache。");

        service.ClearRuntimeBindings();
        _test.False(
            service.CaptureCacheDiagnostics().DecisionBound,
            "decision unbind 后不应保留 live state/grid/callback borrower。"
        );
        service.Setup(1, state, gridService, FixedMoveCost);
        MovementPathTargetResult cachedPathTargets = service.CollectDistanceBandPathTargetsTyped(
            actor.unit_id,
            target.unit_id,
            1,
            1,
            1,
            0,
            4,
            0,
            false,
            true
        );
        BattleMovementQueryService.CacheDiagnostics reboundDiagnostics =
            service.CaptureCacheDiagnostics();
        _test.True(cachedPathTargets.Ok, "same-epoch decision rebind 后 path query 应成功。");
        _test.Eq(
            reboundDiagnostics.SnapshotRebuildCount,
            firstDiagnostics.SnapshotRebuildCount,
            "相同 geometry revision 的 decision rebind 不应重建 snapshot。"
        );
        _test.Eq(reboundDiagnostics.PathTargetCacheHitCount, 1L, "跨 decision 应复用纯 path cache。");

        service.Dispose();
    }

    private void TestActorPathWorkspaceReusesExactTreeAcrossFocusTargets()
    {
        var service = new BattleMovementQueryService();
        var gridService = new BattleGridService();
        BattleState state = BuildState(new Vector2I(8, 3));
        BattleUnitState actor = BuildUnit("workspace_actor", "player", new Vector2I(0, 1));
        BattleUnitState firstTarget = BuildUnit(
            "workspace_target_near",
            "enemy",
            new Vector2I(3, 0)
        );
        BattleUnitState secondTarget = BuildUnit(
            "workspace_target_far",
            "enemy",
            new Vector2I(7, 2)
        );
        InstallUnit(gridService, state, actor);
        InstallUnit(gridService, state, firstTarget);
        InstallUnit(gridService, state, secondTarget);
        service.Setup(2, state, gridService, FixedMoveCost);

        var emptyOverlay = new BattleVirtualBoardOverlay();
        MovementPathTargetResult firstReference =
            service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                firstTarget.unit_id,
                1,
                2,
                3,
                0,
                6,
                0,
                false,
                true,
                emptyOverlay
            );
        MovementPathTargetResult secondReference =
            service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                secondTarget.unit_id,
                1,
                2,
                3,
                0,
                6,
                0,
                false,
                true,
                emptyOverlay
            );
        service.CollectDistanceBandPathTargetsTyped(
            actor.unit_id,
            firstTarget.unit_id,
            1,
            2,
            3,
            64,
            6,
            0,
            false,
            true
        );
        BattleMovementQueryService.CacheDiagnostics fallbackDiagnostics =
            service.CaptureCacheDiagnostics();
        _test.Eq(
            fallbackDiagnostics.ActorPathWorkspaceBuildCount,
            0L,
            "overlay 与 maxNodes 有界查询不得创建共享 actor workspace。"
        );
        _test.Eq(
            fallbackDiagnostics.ActorPathWorkspaceReuseCount,
            0L,
            "overlay 与 maxNodes 有界查询不得复用共享 actor workspace。"
        );

        MovementPathTargetResult firstOptimized =
            service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                firstTarget.unit_id,
                1,
                2,
                3,
                0,
                6,
                0,
                false,
                true
            );
        BattleMovementQueryService.CacheDiagnostics firstDiagnostics =
            service.CaptureCacheDiagnostics();
        MovementPathTargetResult secondOptimized =
            service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                secondTarget.unit_id,
                1,
                2,
                3,
                0,
                6,
                0,
                false,
                true
            );
        BattleMovementQueryService.CacheDiagnostics secondDiagnostics =
            service.CaptureCacheDiagnostics();

        AssertPathTargetGameplayEqual(
            firstOptimized,
            firstReference,
            "首个 focus target"
        );
        AssertPathTargetGameplayEqual(
            secondOptimized,
            secondReference,
            "后续 focus target"
        );
        _test.Eq(
            firstDiagnostics.ActorPathWorkspaceBuildCount,
            1L,
            "首个默认 path query 应构建一次 actor workspace。"
        );
        _test.Eq(
            secondDiagnostics.ActorPathWorkspaceBuildCount,
            1L,
            "切换 focus target 不应重建 actor workspace。"
        );
        _test.True(
            secondDiagnostics.ActorPathWorkspaceReuseCount
                > firstDiagnostics.ActorPathWorkspaceReuseCount,
            "后续 focus target 应续跑同一 actor workspace。"
        );
        service.Dispose();
    }

    private void AssertPathTargetGameplayEqual(
        MovementPathTargetResult actual,
        MovementPathTargetResult expected,
        string label
    )
    {
        _test.Eq(actual.Ok, expected.Ok, $"{label} 应保留 query 成功状态。");
        _test.Eq(
            actual.RejectReason,
            expected.RejectReason,
            $"{label} 应保留 reject reason。"
        );
        _test.Eq(
            actual.DestinationCount,
            expected.DestinationCount,
            $"{label} 应保留 destination count。"
        );
        _test.Eq(
            actual.ReachedDestinationCount,
            expected.ReachedDestinationCount,
            $"{label} 应保留 reached destination count。"
        );
        _test.Eq(
            actual.UnreachableDestinationCount,
            expected.UnreachableDestinationCount,
            $"{label} 应保留 unreachable destination count。"
        );
        _test.Eq(
            actual.PathRejectCount,
            expected.PathRejectCount,
            $"{label} 应保留 path reject count。"
        );
        _test.Eq(
            actual.SkippedOriginCount,
            expected.SkippedOriginCount,
            $"{label} 应保留 skipped origin count。"
        );
        _test.Eq(
            actual.Candidates.Count,
            expected.Candidates.Count,
            $"{label} 应保留候选数量。"
        );
        int count = Math.Min(actual.Candidates.Count, expected.Candidates.Count);
        for (int index = 0; index < count; index++)
        {
            MovementPathTargetCandidate actualCandidate = actual.Candidates[index];
            MovementPathTargetCandidate expectedCandidate = expected.Candidates[index];
            _test.Eq(
                actualCandidate.DestinationCoord,
                expectedCandidate.DestinationCoord,
                $"{label} candidate[{index}] 应保留 destination。"
            );
            _test.Eq(
                actualCandidate.Coord,
                expectedCandidate.Coord,
                $"{label} candidate[{index}] 应保留落点。"
            );
            _test.Eq(
                actualCandidate.PathCost,
                expectedCandidate.PathCost,
                $"{label} candidate[{index}] 应保留 path cost。"
            );
            _test.Eq(
                actualCandidate.PathLength,
                expectedCandidate.PathLength,
                $"{label} candidate[{index}] 应保留 path length。"
            );
            _test.Eq(
                actualCandidate.SpentCost,
                expectedCandidate.SpentCost,
                $"{label} candidate[{index}] 应保留 spent cost。"
            );
        }
    }

    private void TestPathTargetPrefersCheapestRouteUnderNonUniformCost()
    {
        var service = new BattleMovementQueryService();
        var gridService = new BattleGridService();
        BattleState state = BuildState(new Vector2I(5, 2));
        BattleUnitState actor = BuildUnit("terrace_actor", "player", new Vector2I(0, 0));
        InstallUnit(gridService, state, actor);
        service.Setup(3, state, gridService, TerracedMoveCost);

        MovementReachabilityResult result = service.resolve_current_turn_path_target(
            actor.unit_id,
            actor.GetAnchorCoord(),
            new Vector2I(4, 0),
            2
        );
        _test.True(result.Ok, "非均匀代价下 path target 查询应成功。");
        _test.Eq(result.Cost, 6, "应返回最小总代价 6（经 y=1 绕行 6 步），而不是 10（直行 4 步）。");
        _test.Eq(result.Path.Count, 7, "最小代价路径应含 7 个坐标。");
        _test.Eq(
            result.TargetCoord,
            new Vector2I(1, 1),
            "移动点数 2 时应走到 (1,1)，而不是因直行首步代价 3 停在原点。"
        );
        service.Dispose();
    }

    private void TestPathTargetPrefersFewestStepsAtEqualCost()
    {
        var service = new BattleMovementQueryService();
        var gridService = new BattleGridService();
        BattleState state = BuildState(new Vector2I(5, 2));
        BattleUnitState actor = BuildUnit("equal_cost_actor", "player", new Vector2I(0, 1));
        InstallUnit(gridService, state, actor);
        service.Setup(4, state, gridService, EqualCostDetourMoveCost);

        MovementReachabilityResult result = service.resolve_current_turn_path_target(
            actor.unit_id,
            actor.GetAnchorCoord(),
            new Vector2I(4, 1),
            99
        );
        _test.True(result.Ok, "等代价分叉下 path target 查询应成功。");
        _test.Eq(result.Cost, 6, "直行与经 y=0 绕行的总代价同为 6。");
        _test.Eq(
            result.Path.Count,
            5,
            "等代价时应取步数最少的直行路径（5 个坐标），而不是绕行的 7 个。"
        );
        _test.Eq(result.Path[1], new Vector2I(1, 1), "直行路径第二格应为 (1,1)。");
        service.Dispose();
    }

    private void TestPathTargetUsesStableCoordOrderAtEqualCostAndSteps()
    {
        var service = new BattleMovementQueryService();
        var gridService = new BattleGridService();
        BattleState state = BuildState(new Vector2I(2, 2));
        BattleUnitState actor = BuildUnit("stable_order_actor", "player", new Vector2I(1, 1));
        InstallUnit(gridService, state, actor);
        service.Setup(5, state, gridService, FixedMoveCost);

        MovementReachabilityResult result = service.resolve_current_turn_path_target(
            actor.unit_id,
            actor.GetAnchorCoord(),
            new Vector2I(0, 0),
            99
        );
        _test.True(result.Ok, "等代价等步数下 path target 查询应成功。");
        _test.Eq(result.Path.Count, 3, "(1,1) 到 (0,0) 应为 2 步。");
        _test.Eq(
            result.Path[1],
            new Vector2I(1, 0),
            "(代价, 步数) 相同时应由 (Y, X) 稳定为经 (1,0)；该合同只保证可复现，不保证整条路径坐标序最小。"
        );
        service.Dispose();
    }

    private static BattleState BuildState(Vector2I mapSize)
    {
        var state = new BattleState { map_size = mapSize };
        for (int y = 0; y < mapSize.Y; y++)
        {
            for (int x = 0; x < mapSize.X; x++)
            {
                Vector2I coord = new(x, y);
                state.SetCell(
                    coord,
                    new BattleCellState
                    {
                        coord = coord,
                        passable = true,
                        base_terrain = BattleTerrainRules.ToStringName(BattleTerrainKind.Land),
                    }
                );
            }
        }
        return state;
    }

    private static BattleUnitState BuildUnit(StringName unitId, StringName factionId, Vector2I coord)
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            faction_id = factionId,
        }.WithCombatResourcesForTest(
            isAlive: true
        );
        unit.SetAnchorCoord(coord);
        unit.SetCurrentMovePoints(3);
        return unit;
    }

    private static void InstallUnit(
        BattleGridService gridService,
        BattleState state,
        BattleUnitState unit
    )
    {
        state.SetUnit(unit);
        gridService.PlaceUnit(state, unit, unit.GetAnchorCoord(), true);
    }

    private static int FixedMoveCost(StringName unitId, Vector2I fromCoord, Vector2I toCoord) => 1;

    // 进入 (1,0)/(2,0)/(3,0) 代价 3，其余 1：
    // (0,0)→(4,0) 直行 4 步 = 3+3+3+1 = 10，经 y=1 绕行 6 步 = 6。
    private static int TerracedMoveCost(StringName unitId, Vector2I fromCoord, Vector2I toCoord) =>
        toCoord.Y == 0 && toCoord.X >= 1 && toCoord.X <= 3 ? 3 : 1;

    // 进入 (2,1) 代价 3，其余 1：
    // (0,1)→(4,1) 直行 4 步与经 y=0 绕行 6 步的总代价同为 6，用于锁定次级排序。
    private static int EqualCostDetourMoveCost(
        StringName unitId,
        Vector2I fromCoord,
        Vector2I toCoord
    ) => toCoord == new Vector2I(2, 1) ? 3 : 1;
}
