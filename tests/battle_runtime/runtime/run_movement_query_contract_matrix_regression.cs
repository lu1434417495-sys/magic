using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_movement_query_contract_matrix_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestUnboundAndMissingUnitContracts();
            TestReachabilityDistanceBandsOverlaysAndProjection();
            TestPathTargetBudgetsPrefixAndCacheIsolation();
            TestInvalidMoveCostAndUnreachableFailures();
            TestApproachScreeningAndLocalCostQueries();
            TestBoundedCrossTurnPathTargetContracts();
            TestSpatialMovementPathTargetsAndBudgets();
        }
        catch (Exception exception)
        {
            _test.Fail($"Movement query contract matrix crashed: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Movement query contract matrix regression"));
        }
    }

    private void TestUnboundAndMissingUnitContracts()
    {
        using var service = new BattleMovementQueryService();

        MovementReachabilityResult reachable = service.CollectReachableAnchors(
            "missing",
            Vector2I.Zero,
            3
        );
        AssertFailure(reachable, "reachable_anchors", "missing_unit", "unbound reachable");

        MovementDistanceBandResult band = service.CollectDistanceBandDestinations(
            "missing",
            "target",
            1,
            2
        );
        AssertFailure(band, "distance_band_destinations", "missing_unit", "unbound band");

        MovementPathTargetResult targets = service.CollectDistanceBandPathTargetsTyped(
            "missing",
            "target",
            1,
            2,
            3,
            0,
            0,
            0,
            false,
            true
        );
        _test.False(targets.Ok, "Unbound typed path target query must fail closed.");
        _test.Eq(targets.RejectReason, new StringName("missing_unit"), "Typed path target rejection is stable.");
        _test.Eq(targets.PathRejectCount, 1, "Typed failure reports one rejected path.");

        _test.Eq(service.GetOrBakeActorNavigationGrid("missing"), null, "Missing actor has no navigation grid.");
        _test.Eq(service.FindCrossTurnApproachTargets("missing", "target", 1, 1, 2).Count, 0, "Missing actor has no cross-turn approaches.");

        var virtualOccupancy = new ActorNavigationGrid.VirtualOccupancySpec(
            Array.Empty<Vector2I>(),
            Array.Empty<Vector2I>(),
            "",
            useBlocker: false
        );
        _test.Eq(
            service.ResolveScreeningPathCost("missing", new[] { Vector2I.Zero }, 3, in virtualOccupancy),
            int.MaxValue,
            "Missing screening actor returns infinite cost."
        );
        ActorNavigationGrid.LocalApproachResult local = service.ComputeLocalApproachCost(
            "missing",
            new[] { Vector2I.Zero }
        );
        _test.Eq(local.Cost, int.MaxValue, "Missing local-approach actor returns infinite cost.");
        _test.False(local.TouchedAnyMarkedCoord, "Missing local approach cannot touch a marked coord.");
        _test.Eq(local.VisitedCount, 0, "Missing local approach visits no nodes.");

        var missingCosts = new Dictionary<Vector2I, int> { [Vector2I.Zero] = 9 };
        _test.False(
            service.CollectReachableAnchorCosts("missing", Vector2I.Zero, 3, missingCosts),
            "Missing actor cannot produce typed reachable costs."
        );
        _test.Eq(missingCosts.Count, 0, "Failed reachable-cost query still clears caller output.");

        bool builtMissingBudget = service.TryBuildPathSearchBudgetTyped(
            "missing",
            BattleMovementQueryService.MovementQueryOptions.ForPathSearchBudget(7, true, true),
            out BattleMovementQueryService.PathSearchBudgetSnapshot missingBudget
        );
        _test.True(builtMissingBudget, "A missing actor still receives a normalized zero-cost query budget.");
        _test.Eq(missingBudget.MaxCost, 0, "Missing actor budget has no movement allowance.");
        _test.Eq(missingBudget.MaxDestinations, 7, "Candidate cap survives budget normalization.");
        _test.True(missingBudget.IncludeOrigin, "Explicit include-origin survives budget normalization.");
        _test.True(missingBudget.PreferProgress, "Explicit progress preference survives budget normalization.");

        bool rejectedSentinelEpoch = false;
        try
        {
            service.BeginBattle(long.MinValue);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejectedSentinelEpoch = true;
        }
        _test.True(rejectedSentinelEpoch, "The sentinel battle epoch must be rejected.");
    }

    private void TestReachabilityDistanceBandsOverlaysAndProjection()
    {
        BattleState state = BuildState("movement_matrix_overlay", new Vector2I(7, 3));
        using var grid = new BattleGridService();
        using var service = new BattleMovementQueryService();
        try
        {
            BattleUnitState actor = BuildUnit("overlay_actor", "player", new Vector2I(0, 1), 4);
            BattleUnitState blocker = BuildUnit("overlay_blocker", "enemy", new Vector2I(2, 1), 1);
            BattleUnitState target = BuildUnit("overlay_target", "enemy", new Vector2I(6, 1), 1);
            InstallUnit(grid, state, actor);
            InstallUnit(grid, state, blocker);
            InstallUnit(grid, state, target);
            service.Setup(101, state, grid, UnitMoveCost);

            MovementReachabilityResult blocked = service.CollectReachableAnchors(
                actor.unit_id,
                actor.GetAnchorCoord(),
                4
            );
            _test.True(blocked.Ok, "Baseline reachable query succeeds.");
            _test.False(blocked.Coords.Contains(new Vector2I(2, 1)), "Live enemy occupancy is not a legal landing.");
            _test.False(blocked.Coords.Contains(actor.GetAnchorCoord()), "Origin is excluded by default.");

            var overlay = new BattleVirtualBoardOverlay();
            overlay.ReleaseUnit(blocker.unit_id);
            overlay.PlaceUnit("virtual_blocker", new Vector2I(4, 0), Vector2I.One);
            var options = BattleMovementQueryService.MovementQueryOptions.ForPathSearchBudget(
                3,
                includeOrigin: true,
                preferProgress: false
            );
            MovementReachabilityResult overlaid = service.CollectReachableAnchors(
                actor.unit_id,
                actor.GetAnchorCoord(),
                4,
                overlay,
                options
            );
            _test.True(overlaid.Ok, "Overlay reachable query succeeds.");
            _test.Eq(overlaid.Coords.Count, 3, "Reachable result honors its candidate cap.");
            _test.Eq(overlaid.OverlayOverrideCount, 1, "Reachable result reports virtual occupancy count.");
            _test.True(overlaid.Coords.Contains(new Vector2I(4, 1)), "Released blocker permits traversal to the far side.");

            var costs = new Dictionary<Vector2I, int> { [new Vector2I(99, 99)] = 99 };
            _test.True(
                service.CollectReachableAnchorCosts(
                    actor.unit_id,
                    actor.GetAnchorCoord(),
                    2,
                    costs,
                    includeOrigin: true,
                    overlay
                ),
                "Typed reachable-cost query succeeds with an overlay."
            );
            _test.False(costs.ContainsKey(new Vector2I(99, 99)), "Reachable-cost output is replaced, not appended.");
            _test.Eq(costs[actor.GetAnchorCoord()], 0, "Reachable-cost output includes the requested origin.");
            _test.Eq(costs[new Vector2I(2, 1)], 2, "Released occupancy exposes the actual path cost.");

            MovementDistanceBandResult band = service.CollectDistanceBandDestinations(
                actor.unit_id,
                target.unit_id,
                1,
                2,
                overlay,
                BattleMovementQueryService.MovementQueryOptions.ForPathSearchBudget(2, false, false)
            );
            _test.True(band.Ok, "Distance-band destination query succeeds.");
            _test.Eq(band.Coords.Count, 2, "Distance-band scan honors its destination cap.");
            _test.Eq(band.OverlayOverrideCount, 1, "Distance-band result carries overlay telemetry.");
            _test.True(band.Coords.All(coord => Manhattan(coord, target.GetAnchorCoord()) is >= 1 and <= 2), "Every returned anchor is inside the requested band.");

            MovementDistanceBandResult bandPath = service.resolve_distance_band_path_cost(
                actor.unit_id,
                target.unit_id,
                1,
                1,
                overlay
            );
            _test.True(bandPath.Ok, "Distance-band path-cost query crosses released occupancy.");
            _test.Eq(bandPath.TargetCoord, new Vector2I(5, 1), "Nearest one-cell band endpoint is selected.");
            _test.Eq(bandPath.Cost, 5, "Distance-band path reports full route cost.");
            _test.Eq(bandPath.Path.Count, 6, "Distance-band path includes origin and endpoint.");
            _test.True(bandPath.TargetCoordValid, "Successful path-cost result marks its endpoint valid.");

            MovementReachabilityResult prefix = service.resolve_current_turn_path_target(
                actor.unit_id,
                actor.GetAnchorCoord(),
                new Vector2I(5, 1),
                2,
                overlay
            );
            _test.True(prefix.Ok, "Current-turn prefix query succeeds.");
            _test.Eq(prefix.TargetCoord, new Vector2I(2, 1), "Current-turn prefix stops at the paid two-step anchor.");
            _test.Eq(prefix.Cost, 5, "Prefix result preserves the full route cost.");
            _test.Eq(prefix.OverlayOverrideCount, 1, "Prefix result carries overlay telemetry.");

            AssertReachabilityProjection(prefix);
            AssertDistanceProjection(bandPath);
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private void TestPathTargetBudgetsPrefixAndCacheIsolation()
    {
        BattleState state = BuildState("movement_matrix_paths", new Vector2I(9, 3));
        using var grid = new BattleGridService();
        using var service = new BattleMovementQueryService();
        try
        {
            BattleUnitState actor = BuildUnit("path_actor", "player", new Vector2I(0, 1), 2);
            BattleUnitState nearTarget = BuildUnit("path_near", "enemy", new Vector2I(6, 1), 1);
            BattleUnitState farTarget = BuildUnit("path_far", "enemy", new Vector2I(8, 1), 1);
            InstallUnit(grid, state, actor);
            InstallUnit(grid, state, nearTarget);
            InstallUnit(grid, state, farTarget);
            service.Setup(102, state, grid, TerracedMoveCost);

            _test.True(
                service.TryBuildPathSearchBudgetTyped(
                    actor.unit_id,
                    BattleMovementQueryService.MovementQueryOptions.ForPathSearchBudget(4, false, true),
                    out BattleMovementQueryService.PathSearchBudgetSnapshot actorBudget
                ),
                "Live actor receives a typed path-search budget."
            );
            _test.Eq(actorBudget.MaxCost, 2, "Actor budget reads current movement points.");
            _test.Eq(actorBudget.MaxDestinations, 4, "Actor budget preserves the requested candidate cap.");
            _test.False(actorBudget.IncludeOrigin, "Actor budget preserves explicit origin exclusion.");
            _test.True(actorBudget.PreferProgress, "Actor budget preserves explicit progress preference.");

            MovementPathTargetResult first = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                nearTarget.unit_id,
                1,
                1,
                2,
                0,
                3,
                0,
                false,
                true
            );
            _test.True(first.Ok, "Typed path-target query succeeds.");
            _test.True(first.DestinationCount > 0, "Path-target query scans real band destinations.");
            _test.True(first.ReachedDestinationCount > 0, "Path-target query reaches at least one band destination.");
            _test.True(first.Candidates.Count is > 0 and <= 3, "Path-target query returns the capped candidate set.");
            _test.True(first.SearchVisitedCount > 0, "Path-target telemetry reports graph search work.");
            _test.True(first.DestinationScanCount > 0, "Path-target telemetry reports destination scanning.");
            _test.True(first.RelaxCount > 0, "Path-target telemetry reports relaxed edges.");
            _test.True(first.Candidates.All(candidate => candidate.SpentCost <= 2), "Every current-turn landing respects movement allowance.");
            _test.True(first.Candidates.Any(candidate => candidate.PathCost > candidate.SpentCost), "At least one candidate distinguishes full-route and current-turn cost.");

            MovementPathTargetResult optionsQuery = service.CollectDistanceBandPathTargets(
                actor.unit_id,
                nearTarget.unit_id,
                1,
                1,
                2,
                options: BattleMovementQueryService.MovementQueryOptions.ForPathSearchBudget(
                    1,
                    false,
                    false
                )
            );
            _test.True(optionsQuery.Ok, "Options-based path-target query succeeds through its typed owner.");
            _test.Eq(optionsQuery.Candidates.Count, 1, "Options-based query honors its candidate cap.");

            MovementPathTargetCandidate returnedCandidate = first.Candidates[0];
            Vector2I cachedCoord = returnedCandidate.Coord;
            int cachedCost = returnedCandidate.PathCost;
            returnedCandidate.Coord = new Vector2I(99, 99);
            returnedCandidate.PathCost = 999;
            first.Candidates.Add(null);

            MovementPathTargetResult cached = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                nearTarget.unit_id,
                1,
                1,
                2,
                0,
                3,
                0,
                false,
                true
            );
            _test.True(cached.Ok, "Cached path-target query succeeds.");
            _test.Eq(cached.Candidates[0].Coord, cachedCoord, "Cached result owns an isolated candidate clone.");
            _test.Eq(cached.Candidates[0].PathCost, cachedCost, "Caller mutation cannot poison cached costs.");
            _test.False(cached.Candidates.Any(candidate => candidate == null), "Caller-added null cannot poison the cached candidate list.");
            BattleMovementQueryService.CacheDiagnostics diagnostics = service.CaptureCacheDiagnostics();
            _test.True(diagnostics.PathTargetCacheMissCount >= 1, "First typed query records a cache miss.");
            _test.True(diagnostics.PathTargetCacheHitCount >= 1, "Repeated typed query records a cache hit.");

            using (GDictionary projected = first.ToDictionary())
            using (GArray targetCoords = projected["target_coords"].AsGodotArray())
            using (GDictionary telemetry = projected["telemetry"].AsGodotDictionary())
            {
                _test.Eq(targetCoords.Count, first.Candidates.Count - 1, "Path projection skips a caller-supplied null candidate.");
                _test.Eq(telemetry["candidate_count"].AsInt32(), targetCoords.Count, "Projected candidate telemetry matches payload length.");
                _test.Eq(telemetry["query_kind"].AsStringName(), new StringName("distance_band_path_targets"), "Path projection exposes stable query kind.");
                _test.Eq(telemetry["relax_count"].AsInt32(), first.RelaxCount, "Path projection preserves relaxation telemetry.");
            }

            MovementPathTargetResult exhausted = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                farTarget.unit_id,
                1,
                1,
                2,
                1,
                0,
                0,
                false,
                true
            );
            _test.False(exhausted.Ok, "A one-node search budget fails before a distant band is reached.");
            _test.Eq(exhausted.RejectReason, new StringName("budget_exhausted"), "Node-budget failure reason is stable.");

            MovementPathTargetResult emptyBand = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                nearTarget.unit_id,
                20,
                20,
                2,
                0,
                0,
                0,
                false,
                false
            );
            _test.True(emptyBand.Ok, "An off-board distance band is a successful empty result.");
            _test.Eq(emptyBand.DestinationCount, 0, "Off-board distance band has no destinations.");
            _test.Eq(emptyBand.Candidates.Count, 0, "Off-board distance band has no candidates.");

            MovementDistanceBandResult alreadyInBand = service.resolve_distance_band_path_cost(
                actor.unit_id,
                nearTarget.unit_id,
                6,
                6
            );
            _test.True(alreadyInBand.Ok, "An actor already in range receives a zero-cost path.");
            _test.Eq(alreadyInBand.Cost, 0, "Already-in-band path costs zero.");
            _test.Eq(alreadyInBand.Path.Count, 1, "Already-in-band path contains only the origin.");
            _test.Eq(alreadyInBand.TargetCoord, actor.GetAnchorCoord(), "Already-in-band endpoint is the origin.");

            MovementReachabilityResult zeroPrefix = service.resolve_current_turn_path_target(
                actor.unit_id,
                actor.GetAnchorCoord(),
                new Vector2I(5, 1),
                -3
            );
            _test.True(zeroPrefix.Ok, "Negative movement allowance is normalized, not rejected.");
            _test.Eq(zeroPrefix.TargetCoord, actor.GetAnchorCoord(), "Normalized zero allowance keeps the actor at origin.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private void TestInvalidMoveCostAndUnreachableFailures()
    {
        BattleState state = BuildState("movement_matrix_failure", new Vector2I(4, 1));
        using var grid = new BattleGridService();
        using var service = new BattleMovementQueryService();
        try
        {
            BattleUnitState actor = BuildUnit("failure_actor", "player", Vector2I.Zero, 3);
            BattleUnitState target = BuildUnit("failure_target", "enemy", new Vector2I(3, 0), 1);
            InstallUnit(grid, state, actor);
            InstallUnit(grid, state, target);
            service.Setup(103, state, grid, InvalidMoveCost);

            CaptureExpectedMovementDiagnostics(
                expectedCount: 4,
                "normal invalid-cost queries",
                () =>
                {
                    MovementReachabilityResult reachable = service.CollectReachableAnchors(
                        actor.unit_id,
                        actor.GetAnchorCoord(),
                        3
                    );
                    AssertFailure(reachable, "reachable_anchors", "invalid_move_cost", "invalid-cost reachable");

                    MovementReachabilityResult path = service.resolve_current_turn_path_target(
                        actor.unit_id,
                        actor.GetAnchorCoord(),
                        new Vector2I(2, 0),
                        3
                    );
                    AssertFailure(path, "current_turn_path_target", "invalid_move_cost", "invalid-cost path");

                    MovementDistanceBandResult bandPath = service.resolve_distance_band_path_cost(
                        actor.unit_id,
                        target.unit_id,
                        1,
                        1
                    );
                    AssertFailure(bandPath, "distance_band_path_cost", "invalid_move_cost", "invalid-cost band path");

                    MovementPathTargetResult targets = service.CollectDistanceBandPathTargetsTyped(
                        actor.unit_id,
                        target.unit_id,
                        1,
                        1,
                        3,
                        0,
                        0,
                        0,
                        false,
                        true
                    );
                    _test.False(targets.Ok, "Invalid move cost fails typed path-target query.");
                    _test.Eq(targets.RejectReason, new StringName("invalid_move_cost"), "Typed invalid-cost reason is stable.");
                }
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }

        BattleState blockedState = BuildState("movement_matrix_unreachable", new Vector2I(5, 1));
        using var blockedGrid = new BattleGridService();
        using var blockedService = new BattleMovementQueryService();
        try
        {
            BattleUnitState actor = BuildUnit("blocked_actor", "player", Vector2I.Zero, 5);
            BattleUnitState target = BuildUnit("blocked_target", "enemy", new Vector2I(4, 0), 1);
            InstallUnit(blockedGrid, blockedState, actor);
            InstallUnit(blockedGrid, blockedState, target);
            SetTerrainEnterable(blockedState, new Vector2I(2, 0), enterable: false);
            blockedService.Setup(104, blockedState, blockedGrid, UnitMoveCost);

            MovementDistanceBandResult unreachableBand = blockedService.resolve_distance_band_path_cost(
                actor.unit_id,
                target.unit_id,
                1,
                1
            );
            AssertFailure(unreachableBand, "distance_band_path_cost", "unreachable", "blocked band path");

            MovementReachabilityResult unreachablePath = blockedService.resolve_current_turn_path_target(
                actor.unit_id,
                actor.GetAnchorCoord(),
                new Vector2I(3, 0),
                5
            );
            AssertFailure(unreachablePath, "current_turn_path_target", "unreachable", "blocked direct path");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(blockedState);
        }
    }

    private void TestApproachScreeningAndLocalCostQueries()
    {
        BattleState state = BuildState("movement_matrix_approach", new Vector2I(8, 4));
        using var grid = new BattleGridService();
        using var service = new BattleMovementQueryService();
        try
        {
            BattleUnitState actor = BuildUnit("approach_actor", "player", new Vector2I(0, 1), 2);
            BattleUnitState ally = BuildUnit("approach_ally", "player", new Vector2I(2, 1), 1);
            BattleUnitState target = BuildUnit("approach_target", "enemy", new Vector2I(7, 1), 1);
            InstallUnit(grid, state, actor);
            InstallUnit(grid, state, ally);
            InstallUnit(grid, state, target);
            service.Setup(105, state, grid, UnitMoveCost);

            List<ActorNavigationGrid.CrossTurnApproachCandidate> approaches =
                service.FindCrossTurnApproachTargets(
                    actor.unit_id,
                    target.unit_id,
                    -2,
                    1,
                    currentTurnMoveBudget: 2,
                    maxNodes: 200,
                    allyCrowdPenalty: 3,
                    includeOrigin: true
                );
            _test.True(approaches.Count > 0, "Cross-turn query returns real approach candidates.");
            _test.True(approaches.All(candidate => candidate.CurrentTurnSpentCost <= 2), "Cross-turn landings honor current-turn allowance.");
            _test.True(approaches.Any(candidate => candidate.TotalPathCost > candidate.CurrentTurnSpentCost), "Cross-turn result separates total and current-turn costs.");
            _test.Eq(
                service.FindCrossTurnApproachTargets(actor.unit_id, target.unit_id, 20, 20, 2).Count,
                0,
                "An off-board cross-turn distance band returns no approaches."
            );

            var noOverrides = new ActorNavigationGrid.VirtualOccupancySpec(
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                "",
                useBlocker: false
            );
            int normalScreening = service.ResolveScreeningPathCost(
                actor.unit_id,
                new[] { new Vector2I(5, 1), new Vector2I(5, 2) },
                20,
                in noOverrides
            );
            _test.True(normalScreening < int.MaxValue, "Screening query resolves at least one real destination.");

            var blockedDestination = new ActorNavigationGrid.VirtualOccupancySpec(
                Array.Empty<Vector2I>(),
                new[] { new Vector2I(5, 1) },
                "virtual_screen",
                useBlocker: true
            );
            int virtualScreening = service.ResolveScreeningPathCost(
                actor.unit_id,
                new[] { new Vector2I(5, 1), new Vector2I(5, 2) },
                20,
                in blockedDestination
            );
            _test.True(virtualScreening < int.MaxValue, "Virtual occupancy leaves the alternate screening destination usable.");
            _test.True(virtualScreening >= normalScreening, "Virtual blocking cannot improve the screening path cost.");

            int markedIndex = 2 * state.map_size.X + 4;
            var marked = new HashSet<int> { markedIndex };
            var overrides = new Dictionary<int, int> { [markedIndex] = 5 };
            ActorNavigationGrid.LocalApproachResult local = service.ComputeLocalApproachCost(
                actor.unit_id,
                new[] { new Vector2I(6, 2) },
                overrides,
                marked,
                maxNodes: 200,
                restrictToLocalWindow: true,
                windowMinX: 0,
                windowMaxX: 7,
                windowMinY: 0,
                windowMaxY: 3
            );
            _test.True(local.Cost < int.MaxValue, "Bounded local approach reaches an in-window goal.");
            _test.True(local.VisitedCount > 0, "Bounded local approach reports visited nodes.");

            ActorNavigationGrid.LocalApproachResult excluded = service.ComputeLocalApproachCost(
                actor.unit_id,
                new[] { new Vector2I(6, 2) },
                maxNodes: 20,
                restrictToLocalWindow: true,
                windowMinX: 0,
                windowMaxX: 1,
                windowMinY: 0,
                windowMaxY: 3
            );
            _test.Eq(excluded.Cost, int.MaxValue, "A goal outside the local window is unreachable.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private void TestBoundedCrossTurnPathTargetContracts()
    {
        BattleState state = BuildState("movement_matrix_bounded_cross_turn", new Vector2I(50, 50));
        using var grid = new BattleGridService();
        using var service = new BattleMovementQueryService();
        try
        {
            BattleUnitState actor = BuildUnit("bounded_cross_turn_actor", "player", Vector2I.Zero, 2);
            BattleUnitState target = BuildUnit(
                "bounded_cross_turn_target",
                "enemy",
                new Vector2I(49, 49),
                1
            );
            InstallUnit(grid, state, actor);
            InstallUnit(grid, state, target);
            service.Setup(107, state, grid, null);

            MovementPathTargetResult boundedOneNode =
                service.CollectDistanceBandPathTargetsTyped(
                    actor.unit_id,
                    target.unit_id,
                    1,
                    1,
                    2,
                    1,
                    0,
                    0,
                    false,
                    true,
                    useBoundedCrossTurn: true
                );
            _test.True(
                boundedOneNode.Ok,
                "bounded cross-turn search returns its partial result instead of falling back to the legacy budget failure."
            );
            _test.True(
                boundedOneNode.BudgetExhausted,
                "bounded cross-turn search exposes explicit node-budget exhaustion."
            );
            _test.Eq(
                boundedOneNode.SearchVisitedCount,
                1,
                "bounded cross-turn search honors a one-node limit exactly."
            );
            _test.Eq(
                boundedOneNode.UnreachableDestinationCount,
                0,
                "goals omitted by a truncated bounded search must not be reported as unreachable."
            );

            MovementPathTargetResult legacy = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                target.unit_id,
                1,
                1,
                2,
                0,
                0,
                0,
                false,
                true
            );
            _test.True(legacy.Ok, "legacy exhaustive query remains valid when the opt-in is omitted.");
            _test.True(
                legacy.ReachedDestinationCount > 0,
                "legacy exhaustive query still reaches the long diagonal distance band."
            );

            MovementPathTargetResult bounded = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                target.unit_id,
                1,
                1,
                2,
                0,
                0,
                0,
                false,
                true,
                useBoundedCrossTurn: true
            );
            _test.True(bounded.Ok, "default bounded cross-turn query succeeds.");
            _test.True(
                bounded.ReachedDestinationCount > 0 && bounded.Candidates.Count > 0,
                "default bounded cross-turn search reaches the long diagonal distance band."
            );
            _test.True(
                bounded.SearchVisitedCount <= ActorNavigationGrid.DefaultCrossTurnMaxNodes,
                "default bounded cross-turn search stays within its 384-node cap."
            );

            BattleMovementQueryService.CacheDiagnostics diagnostics = service.CaptureCacheDiagnostics();
            _test.True(
                diagnostics.PathTargetCacheMissCount >= 3,
                "bounded-cross-turn opt-in has an isolated cached result from the otherwise matching legacy query."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private void TestSpatialMovementPathTargetsAndBudgets()
    {
        BattleState state = BuildState("movement_matrix_spatial", new Vector2I(7, 1));
        using var grid = new BattleGridService();
        using var service = new BattleMovementQueryService();
        try
        {
            BattleUnitState actor = BuildUnit("spatial_actor", "player", Vector2I.Zero, 2);
            BattleUnitState blocker = BuildUnit("spatial_blocker", "enemy", new Vector2I(3, 0), 1);
            BattleUnitState target = BuildUnit("spatial_target", "enemy", new Vector2I(6, 0), 1);
            actor.EquipmentSpatialState.Permissions["phase"] = new BattleSpatialPermission(
                "phase",
                60,
                Form: false,
                StartedAtTu: 0,
                WallEdgesRemaining: 1,
                ChecksProcessed: 0
            );
            actor.EquipmentStealthState.Sources = new[]
            {
                new BattleEquipmentStealthSource(
                    "spatial_transit",
                    "spatial_actor",
                    "spatial_transit_binding",
                    new EquipmentStealthProfileDefinition
                    {
                        ProfileId = "spatial_transit",
                        IgnoreUnitObstacles = true,
                    }
                ),
            };
            InstallUnit(grid, state, actor);
            InstallUnit(grid, state, blocker);
            InstallUnit(grid, state, target);
            service.Setup(106, state, grid, UnitMoveCost);

            _test.True(BattleEquipmentSpatialRules.IsPhaseActive(actor, 0), "Spatial fixture activates phase movement.");
            ActorNavigationGrid navGrid = service.GetOrBakeActorNavigationGrid(actor.unit_id);
            _test.True(navGrid != null && navGrid.IsPhaseActive, "Actor navigation grid preserves phase capability.");

            MovementPathTargetResult phased = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                target.unit_id,
                1,
                1,
                2,
                0,
                0,
                0,
                false,
                true,
                useBoundedCrossTurn: true
            );
            _test.True(phased.Ok, "Spatial path-target query succeeds through occupied transit cells.");
            _test.Eq(phased.ReachedDestinationCount, 1, "Spatial query reaches the only one-cell-band destination.");
            _test.Eq(phased.Candidates.Count, 1, "Spatial query returns one canonical candidate.");
            _test.Eq(phased.Candidates[0].DestinationCoord, new Vector2I(5, 0), "Spatial destination is adjacent to the target.");
            _test.Eq(phased.Candidates[0].Coord, new Vector2I(2, 0), "Spatial current-turn prefix spends exactly two movement.");
            _test.Eq(phased.Candidates[0].PathCost, 5, "Spatial candidate preserves full route cost.");
            _test.Eq(phased.Candidates[0].SpentCost, 2, "Spatial candidate reports paid prefix cost.");
            _test.Eq(service.CaptureCacheDiagnostics().PathTargetCacheMissCount, 0L, "Spatial path targets bypass ordinary path-result caching.");

            MovementPathTargetResult includeOrigin = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                target.unit_id,
                1,
                1,
                0,
                0,
                0,
                0,
                true,
                false
            );
            _test.True(includeOrigin.Ok, "Spatial zero-budget query succeeds when origin is allowed.");
            _test.Eq(includeOrigin.Candidates.Count, 1, "Spatial include-origin query retains an origin candidate.");
            _test.Eq(includeOrigin.Candidates[0].Coord, actor.GetAnchorCoord(), "Spatial include-origin candidate lands at origin.");

            MovementPathTargetResult skipOrigin = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                target.unit_id,
                1,
                1,
                0,
                0,
                0,
                0,
                false,
                false
            );
            _test.True(skipOrigin.Ok, "Spatial zero-budget query remains a successful search.");
            _test.Eq(skipOrigin.Candidates.Count, 0, "Spatial origin is omitted when include-origin is false.");
            _test.Eq(skipOrigin.SkippedOriginCount, 1, "Spatial origin omission is observable in telemetry.");

            MovementPathTargetResult exhausted = service.CollectDistanceBandPathTargetsTyped(
                actor.unit_id,
                target.unit_id,
                1,
                1,
                2,
                1,
                0,
                0,
                false,
                true
            );
            _test.False(exhausted.Ok, "Spatial query honors a bounded node budget.");
            _test.Eq(exhausted.RejectReason, new StringName("budget_exhausted"), "Spatial node-budget reason is stable.");

            MovementDistanceBandResult spatialBand = service.resolve_distance_band_path_cost(
                actor.unit_id,
                target.unit_id,
                1,
                1
            );
            _test.True(spatialBand.Ok, "Spatial distance-band cost query succeeds.");
            _test.Eq(spatialBand.TargetCoord, new Vector2I(5, 0), "Spatial distance-band endpoint is adjacent to target.");
            _test.Eq(spatialBand.Cost, 5, "Spatial distance-band query reports full cost.");

            CaptureExpectedMovementDiagnostics(
                expectedCount: 0,
                "spatial invalid-cost query",
                () =>
                {
                    service.Setup(106, state, grid, InvalidMoveCost);
                    MovementPathTargetResult invalidSpatialCost =
                        service.CollectDistanceBandPathTargetsTyped(
                            actor.unit_id,
                            target.unit_id,
                            1,
                            1,
                            2,
                            0,
                            0,
                            0,
                            false,
                            true
                        );
                    _test.False(invalidSpatialCost.Ok, "Spatial path-target query rejects a nonpositive step cost.");
                    _test.Eq(
                        invalidSpatialCost.RejectReason,
                        new StringName("invalid_move_cost"),
                        "Spatial invalid-cost reason is stable."
                    );
                }
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private void AssertReachabilityProjection(MovementReachabilityResult result)
    {
        using GDictionary payload = result.ToDictionary();
        using GArray path = payload["path"].AsGodotArray();
        using GDictionary telemetry = payload["telemetry"].AsGodotDictionary();
        _test.True(payload["ok"].AsBool(), "Reachability projection preserves success.");
        _test.Eq(path.Count, result.Path.Count, "Reachability projection preserves the typed path.");
        _test.Eq(payload["target_coord"].AsVector2I(), result.TargetCoord, "Reachability projection preserves endpoint.");
        _test.Eq(telemetry["query_kind"].AsStringName(), result.QueryKind, "Reachability telemetry preserves query kind.");
        _test.Eq(telemetry["target_coord_valid"].AsBool(), result.TargetCoordValid, "Reachability telemetry preserves endpoint validity.");
        _test.Eq(telemetry["overlay_override_count"].AsInt32(), result.OverlayOverrideCount, "Reachability telemetry preserves overlay count.");
        _test.Eq(telemetry["rejected_count"].AsInt32(), 0, "Successful reachability projection rejects nothing.");
    }

    private void AssertDistanceProjection(MovementDistanceBandResult result)
    {
        using GDictionary payload = result.ToDictionary();
        using GArray path = payload["path"].AsGodotArray();
        using GDictionary telemetry = payload["telemetry"].AsGodotDictionary();
        _test.True(payload["ok"].AsBool(), "Distance projection preserves success.");
        _test.Eq(path.Count, result.Path.Count, "Distance projection preserves the typed path.");
        _test.Eq(payload["cost"].AsInt32(), result.Cost, "Distance projection preserves route cost.");
        _test.Eq(telemetry["query_kind"].AsStringName(), result.QueryKind, "Distance telemetry preserves query kind.");
        _test.Eq(telemetry["target_coord_valid"].AsBool(), result.TargetCoordValid, "Distance telemetry preserves endpoint validity.");
        _test.Eq(telemetry["rejected_count"].AsInt32(), 0, "Successful distance projection rejects nothing.");
    }

    private void AssertFailure(
        MovementReachabilityResult result,
        StringName queryKind,
        StringName reason,
        string context
    )
    {
        _test.False(result.Ok, $"{context}: result fails closed.");
        _test.Eq(result.QueryKind, queryKind, $"{context}: query kind is stable.");
        _test.Eq(result.RejectReason, reason, $"{context}: rejection reason is stable.");
        _test.False(result.TargetCoordValid, $"{context}: failed endpoint is invalid.");
        using GDictionary payload = result.ToDictionary();
        using GDictionary telemetry = payload["telemetry"].AsGodotDictionary();
        _test.False(payload["ok"].AsBool(), $"{context}: projection preserves failure.");
        _test.Eq(telemetry["rejected_count"].AsInt32(), 1, $"{context}: telemetry counts the rejection.");
        _test.Eq(telemetry["reject_reason"].AsStringName(), reason, $"{context}: telemetry preserves the reason.");
    }

    private void AssertFailure(
        MovementDistanceBandResult result,
        StringName queryKind,
        StringName reason,
        string context
    )
    {
        _test.False(result.Ok, $"{context}: result fails closed.");
        _test.Eq(result.QueryKind, queryKind, $"{context}: query kind is stable.");
        _test.Eq(result.RejectReason, reason, $"{context}: rejection reason is stable.");
        _test.False(result.TargetCoordValid, $"{context}: failed endpoint is invalid.");
        using GDictionary payload = result.ToDictionary();
        using GDictionary telemetry = payload["telemetry"].AsGodotDictionary();
        _test.False(payload["ok"].AsBool(), $"{context}: projection preserves failure.");
        _test.Eq(telemetry["rejected_count"].AsInt32(), 1, $"{context}: telemetry counts the rejection.");
        _test.Eq(telemetry["reject_reason"].AsStringName(), reason, $"{context}: telemetry preserves the reason.");
    }

    private static BattleState BuildState(StringName battleId, Vector2I size) =>
        BattleTestFixture.BuildFlatState(battleId, size);

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        int movePoints
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, factionId, coord, currentHp: 100);
        unit.SetCurrentMovePoints(movePoints);
        return unit;
    }

    private static void InstallUnit(
        BattleGridService grid,
        BattleState state,
        BattleUnitState unit
    )
    {
        state.SetUnit(unit);
        grid.PlaceUnit(state, unit, unit.GetAnchorCoord(), ignore_height: true);
    }

    private void CaptureExpectedMovementDiagnostics(
        int expectedCount,
        string context,
        Action action
    )
    {
        var sink = new RecordingLogSink();
        bool consoleOutputEnabled = GameLog.IsConsoleOutputEnabled;
        try
        {
            GameLog.AddSink(sink);
            GameLog.IsConsoleOutputEnabled = false;
            action();
        }
        finally
        {
            GameLog.IsConsoleOutputEnabled = consoleOutputEnabled;
            GameLog.RemoveSink(sink);
        }
        _test.Eq(
            sink.Count("battle.movement.query_failed"),
            expectedCount,
            $"{context}: every intentional invalid-cost diagnostic is captured."
        );
        _test.False(
            sink.HasUnexpectedErrors("battle.movement.query_failed"),
            $"{context}: no unrelated error diagnostic is hidden."
        );
    }

    private static void SetTerrainEnterable(
        BattleState state,
        Vector2I coord,
        bool enterable
    )
    {
        BattleCellState cell = state.GetCell(coord);
        cell.base_terrain = BattleTerrainRules.ToStringName(
            enterable ? BattleTerrainKind.Land : BattleTerrainKind.DeepWater
        );
        state.SetCell(coord, cell);
    }

    private sealed class RecordingLogSink : IGameLogSink
    {
        private readonly List<GameLogRecord> _records = new();

        public void Write(GameLogRecord record) => _records.Add(record);

        internal int Count(string eventId) =>
            _records.Count(record => record.EventId == eventId);

        internal bool HasUnexpectedErrors(string expectedEventId) =>
            _records.Exists(
                record => record.Level >= GameLogLevel.Error && record.EventId != expectedEventId
            );
    }

    private static int Manhattan(Vector2I left, Vector2I right) =>
        Math.Abs(left.X - right.X) + Math.Abs(left.Y - right.Y);

    private static int UnitMoveCost(StringName unitId, Vector2I from, Vector2I to) => 1;

    private static int InvalidMoveCost(StringName unitId, Vector2I from, Vector2I to) => 0;

    private static int TerracedMoveCost(StringName unitId, Vector2I from, Vector2I to) =>
        to.Y == 1 && to.X is >= 1 and <= 4 ? 2 : 1;
}
