using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Exhaustive 100% rule-equivalence diff regression for T1.5 ActorNavigationGrid & MacroNavigationField.
/// Compares baked step costs & step legality against canonical BattleMovementService.GetMoveCostForUnitStep
/// and BattleGridService.CanUnitStepBetweenAnchors across:
/// - Body sizes 1x1, 2x2, 3x3, 4x4, 5x5
/// - Mixed mud + timed web (verifying max(base) + max(timed) != max(base + timed))
/// - Climb tag on height-diff > 1 climbable edges
/// - Equipment terrain surcharge exemptions (ice / snow / mud / shallow_water)
/// - Movement cost auras evaluated at fromCoord with DoesNotStackWithStatusIds non-additive merge
/// - Internal footprint blocking edges & internal height delta > 1
/// - IgnoreUnitObstacles pass vs stand separation & cross-turn bounded A* ally crowd penalty
/// - MacroNavigationField >90% cache hit rate across OccupancyRevision moves & invalidation on terrain/height mutation
/// - 50x50 (2500-cell) large map verification (zero fixed 64/320 cap)
/// </summary>
public partial class run_actor_navigation_grid_equivalence_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestAllFiveBodySizesRuleEquivalence();
            TestMixedMudAndTimedWebSeparateSlidingWindowMax();
            TestClimbTagOnHighClimbableEdge();
            TestEquipmentTerrainSurchargeExemptionsParity();
            TestMovementCostAuraFromCoordAndNonAdditiveMerge();
            TestInternalFootprintBlockingEdgeAndHeightDelta();
            TestIgnoreUnitObstaclesAndCrossTurnBoundedAStar();
            TestPhaseWalkComputeBoundedApproachCostEquivalence();
            TestMacroNavigationFieldHitRateAndInvalidation();
            TestMacroDistanceFieldRefreshesWhenDynamicGoalSeedChanges();
            TestActorNavigationGridSurvivesThirtyThreeTraitTopologies();
            TestProbeCountsOnlyFirstQueryCacheReuseAcrossDecisions();
            TestLarge50x50GridNoFixedCap();
        }
        catch (Exception ex)
        {
            _test.Fail($"ActorNavigationGrid equivalence regression crashed: {ex}");
        }
        RequestTestExit(_test.Finish("ActorNavigationGrid equivalence regression"));
    }

    private void TestAllFiveBodySizesRuleEquivalence()
    {
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleGridService grid = runtime._grid_service;

        for (int size = 1; size <= 5; size++)
        {
            BattleState state = BuildFlatState(new Vector2I(10, 10));
            // Add diverse terrains, height steps, timed terrain, and an obstacle unit.
            grid.SetBaseTerrain(state, new Vector2I(2, 2), "mud");
            grid.SetBaseTerrain(state, new Vector2I(3, 2), "snow");
            grid.SetBaseTerrain(state, new Vector2I(4, 3), "shallow_water");
            grid.SetBaseTerrain(state, new Vector2I(5, 3), "flowing_water");
            grid.SetBaseTerrain(state, new Vector2I(7, 7), "deep_water");
            grid.SetHeightOffset(state, new Vector2I(6, 2), 1);
            grid.SetHeightOffset(state, new Vector2I(6, 3), 3); // dh=2 cliff

            state.GetCell(new Vector2I(3, 4)).timed_terrain_effects.Add(
                BuildTimedMovementField("web_field", "web", delta: 2)
            );
            state.GetCell(new Vector2I(4, 4)).timed_terrain_effects.Add(
                BuildTimedMovementField("ice_field", "ice", delta: 1)
            );

            BattleUnitState actor = BuildUnit(
                $"mover_{size}x{size}",
                "player",
                new Vector2I(0, 0),
                new Vector2I(size, size),
                movePoints: 12
            );
            BattleUnitState blocker = BuildUnit(
                $"blocker_{size}x{size}",
                "enemy",
                new Vector2I(8, 1),
                Vector2I.One,
                movePoints: 4
            );
            state.SetUnit(actor);
            state.SetUnit(blocker);
            state.active_unit_id = actor.unit_id;
            grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
            grid.PlaceUnit(state, blocker, blocker.GetAnchorCoord(), true);
            runtime.SetupStateForTests(state);

            using var macroField = new MacroNavigationField();
            using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(
                state,
                grid,
                actor,
                macroField
            );

            AssertExhaustiveStepEquivalence(
                state,
                grid,
                runtime._movement_service,
                actor,
                navGrid,
                $"body_size_{size}x{size}"
            );
        }
    }

    private void TestMixedMudAndTimedWebSeparateSlidingWindowMax()
    {
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleGridService grid = runtime._grid_service;

        BattleState state = BuildFlatState(new Vector2I(8, 8));
        // 2x2 destination (2,1) covers:
        //   (2,1)=mud (base=2, timed=0)
        //   (3,1)=land + web (base=1, timed=2)
        //   (2,2)=land (base=1, timed=0)
        //   (3,2)=land (base=1, timed=0)
        // Canonical: max(base)=2 + max(timed)=2 = 4. (Wrong sum-before-window gives max(2,3)=3!)
        grid.SetBaseTerrain(state, new Vector2I(2, 1), "mud");
        state.GetCell(new Vector2I(3, 1)).timed_terrain_effects.Add(
            BuildTimedMovementField("web_2x2", "web", delta: 2)
        );

        BattleUnitState actor = BuildUnit(
            "large_2x2",
            "player",
            new Vector2I(1, 1),
            new Vector2I(2, 2),
            movePoints: 10
        );
        state.SetUnit(actor);
        state.active_unit_id = actor.unit_id;
        grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
        runtime.SetupStateForTests(state);

        using var macroField = new MacroNavigationField();
        using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(state, grid, actor, macroField);

        int canonical = runtime._movement_service.GetMoveCostForUnitStep(
            actor,
            new Vector2I(1, 1),
            new Vector2I(2, 1)
        );
        int baked = navGrid.GetStepCost(new Vector2I(1, 1), new Vector2I(2, 1));
        _test.Eq(canonical, 4, "canonical 2x2 mud + timed web cost must be max(2,1) + max(0,2) = 4.");
        _test.Eq(baked, 4, "ActorNavigationGrid must window base and timed separately to produce 4 (not 3).");
        AssertExhaustiveStepEquivalence(
            state,
            grid,
            runtime._movement_service,
            actor,
            navGrid,
            "mixed_mud_web_2x2"
        );
    }

    private void TestClimbTagOnHighClimbableEdge()
    {
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleGridService grid = runtime._grid_service;

        BattleState state = BuildFlatState(new Vector2I(6, 3));
        // Create a height-2 cliff between x=2 and x=3, with a climbable ladder on (2,1)->(3,1).
        for (int y = 0; y < 3; y++)
            for (int x = 3; x < 6; x++)
                grid.SetHeightOffset(state, new Vector2I(x, y), 2);

        state.PutTemporaryEdgeFeature(
            new BattleTemporaryEdgeFeatureState
            {
                OriginCoord = new Vector2I(2, 1),
                Direction = Vector2I.Right,
                BindingId = "test.climb_ladder",
                ActionId = "place_ladder",
                CreatedAtTu = 0,
                ExpiresAtTu = 1000,
                Sequence = 1,
                Feature = new BattleEdgeFeatureState
                {
                    feature_kind = BattleEdgeFeatureState.ToStringName(BattleEdgeFeatureKind.Wall),
                    render_kind = BattleEdgeFeatureState.ToStringName(BattleEdgeRenderKind.Wall),
                    render_layers = 2,
                    blocks_move = false,
                    blocks_occupancy = true,
                    climbable = true,
                },
            },
            refreshExisting: true,
            maxActiveEdges: 16
        );

        BattleUnitState nonClimber = BuildUnit("non_climber", "player", new Vector2I(2, 1), Vector2I.One, movePoints: 6);
        BattleUnitState climber = BuildUnit("climber", "player", new Vector2I(1, 1), Vector2I.One, movePoints: 6);
        climber.ReplaceMovementTagsTyped(new[] { new StringName("climb") });

        state.SetUnit(nonClimber);
        state.SetUnit(climber);
        grid.PlaceUnit(state, nonClimber, nonClimber.GetAnchorCoord(), true);
        grid.PlaceUnit(state, climber, climber.GetAnchorCoord(), true);
        runtime.SetupStateForTests(state);

        using var macroField = new MacroNavigationField();
        using ActorNavigationGrid nonClimberGrid = ActorNavigationGrid.Bake(state, grid, nonClimber, macroField);
        using ActorNavigationGrid climberGrid = ActorNavigationGrid.Bake(state, grid, climber, macroField);

        _test.False(
            nonClimberGrid.CanStepBetweenAnchors(new Vector2I(2, 1), new Vector2I(3, 1)),
            "unit without climb tag must NOT cross height-diff 2 climbable edge."
        );
        AssertExhaustiveStepEquivalence(state, grid, runtime._movement_service, nonClimber, nonClimberGrid, "non_climber");

        // Move nonClimber out of (2,1) so climber can reach (3,1).
        grid.MoveUnit(state, nonClimber, new Vector2I(0, 0));
        climberGrid.Rebuild(state, grid, climber, macroField);

        _test.True(
            climberGrid.CanStepBetweenAnchors(new Vector2I(2, 1), new Vector2I(3, 1)),
            "unit WITH climb tag MUST cross height-diff 2 climbable edge."
        );
        _test.False(
            climberGrid.CanStepBetweenAnchors(new Vector2I(2, 0), new Vector2I(3, 0)),
            "unit WITH climb tag must NOT cross non-climbable height-diff 2 cliff."
        );
        AssertExhaustiveStepEquivalence(state, grid, runtime._movement_service, climber, climberGrid, "climber");

        using var queryService = new BattleMovementQueryService();
        queryService.Setup(10L, state, grid, move_cost_provider: null);
        MovementReachabilityResult reach = queryService.CollectReachableAnchors(
            climber.unit_id,
            climber.GetAnchorCoord(),
            6
        );
        _test.True(
            reach.Ok && reach.Coords.Contains(new Vector2I(3, 1)),
            "BattleMovementQueryService must reach across climbable height-2 edge for unit with climb tag."
        );
    }

    private void TestEquipmentTerrainSurchargeExemptionsParity()
    {
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleGridService grid = runtime._grid_service;

        BattleState state = BuildFlatState(new Vector2I(7, 2));
        grid.SetBaseTerrain(state, new Vector2I(1, 0), "snow");
        grid.SetBaseTerrain(state, new Vector2I(2, 0), "mud");
        grid.SetBaseTerrain(state, new Vector2I(3, 0), "shallow_water");
        grid.SetBaseTerrain(state, new Vector2I(4, 0), "flowing_water");
        grid.SetBaseTerrain(state, new Vector2I(5, 0), "spike");
        state.GetCell(new Vector2I(1, 0)).timed_terrain_effects.Add(
            BuildTimedMovementField("snow_field", "snow", delta: 2)
        );
        state.GetCell(new Vector2I(2, 0)).timed_terrain_effects.Add(
            BuildTimedMovementField("web_on_mud", "web", delta: 1)
        );

        var exemptionBinding = new EquipmentAbilityBindingDefinition
        {
            BindingId = "binding.test.all_terrain_boots",
            IgnoredTerrainMoveCostSurcharges = new HashSet<StringName>
            {
                new StringName("ice"),
                new StringName("snow"),
                new StringName("mud"),
                new StringName("shallow_water"),
            },
        };
        var bindingDict = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            [exemptionBinding.BindingId] = exemptionBinding,
        };
        BattleTestFixture.PublishEquipmentAbilityBinding(runtime, exemptionBinding);

        BattleUnitState actor = BuildUnit("exempt_mover", "player", new Vector2I(0, 0), Vector2I.One, movePoints: 10);
        actor.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "inst.boots",
                    EquipmentDefId = "eq.boots",
                    SourceEquipmentInstanceId = "eq_inst.boots",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new List<StringName> { exemptionBinding.BindingId },
                },
            },
            null
        );
        state.SetUnit(actor);
        state.active_unit_id = actor.unit_id;
        grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
        runtime.SetupStateForTests(state);

        using var macroField = new MacroNavigationField();
        using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(
            state,
            grid,
            actor,
            macroField,
            new ActorNavigationGrid.ActiveEquipmentBindingIndex(bindingDict)
        );

        _test.Eq(navGrid.GetStepCost(new Vector2I(0, 0), new Vector2I(1, 0)), 1, "snow base + snow timed surcharge both exempted -> 1.");
        _test.Eq(navGrid.GetStepCost(new Vector2I(1, 0), new Vector2I(2, 0)), 2, "mud base exempted -> 1, non-exempt web timed +1 -> 2.");
        _test.Eq(navGrid.GetStepCost(new Vector2I(2, 0), new Vector2I(3, 0)), 1, "shallow_water base surcharge exempted -> 1.");
        _test.Eq(navGrid.GetStepCost(new Vector2I(3, 0), new Vector2I(4, 0)), 3, "flowing_water is not exemptible -> 3.");
        _test.Eq(navGrid.GetStepCost(new Vector2I(4, 0), new Vector2I(5, 0)), 2, "spike is not exemptible -> 2.");
        AssertExhaustiveStepEquivalence(state, grid, runtime._movement_service, actor, navGrid, "surcharge_exemptions");
    }

    private void TestMovementCostAuraFromCoordAndNonAdditiveMerge()
    {
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleGridService grid = runtime._grid_service;

        BattleState state = BuildFlatState(new Vector2I(7, 3));
        grid.SetBaseTerrain(state, new Vector2I(3, 1), "mud"); // base=2

        var auraBinding = new EquipmentAbilityBindingDefinition
        {
            BindingId = "binding.test.frost_aura",
            Profiles = EquipmentAbilityBindingProfileSet.Of(
                new EquipmentMovementCostAuraDefinition
                {
                    AuraId = "aura.frost_slow",
                    Radius = 2,
                    TargetTeamFilter = "enemy",
                    MoveCostDelta = 2,
                    DoesNotStackWithStatusIds = new[] { new StringName("slow") },
                    Label = "Frost Aura",
                },
                new EquipmentMovementCostAuraDefinition
                {
                    AuraId = "aura.independent_drag",
                    Radius = 1,
                    TargetTeamFilter = "enemy",
                    MoveCostDelta = 1,
                    DoesNotStackWithStatusIds = Array.Empty<StringName>(),
                    Label = "Independent Drag",
                }
            ),
        };
        var bindingDict = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            [auraBinding.BindingId] = auraBinding,
        };
        BattleTestFixture.PublishEquipmentAbilityBinding(runtime, auraBinding);

        BattleUnitState source = BuildUnit("aura_source", "player", new Vector2I(1, 1), Vector2I.One, movePoints: 4);
        source.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "inst.aura",
                    EquipmentDefId = "eq.aura",
                    SourceEquipmentInstanceId = "eq_inst.aura",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new List<StringName> { auraBinding.BindingId },
                },
            },
            null
        );
        BattleUnitState mover = BuildUnit("aura_mover", "enemy", new Vector2I(2, 1), Vector2I.One, movePoints: 10);
        mover.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = "slow",
                duration = 60,
                power = 1,
                stacks = 1,
            }
        );

        state.SetUnit(source);
        state.SetUnit(mover);
        state.active_unit_id = mover.unit_id;
        grid.PlaceUnit(state, source, source.GetAnchorCoord(), true);
        grid.PlaceUnit(state, mover, mover.GetAnchorCoord(), true);
        runtime.SetupStateForTests(state);

        using var macroField = new MacroNavigationField();
        using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(
            state,
            grid,
            mover,
            macroField,
            new ActorNavigationGrid.ActiveEquipmentBindingIndex(bindingDict)
        );

        // From (2,1) [dist 1 from (1,1)]: slow(1) non-stacking with frost_slow(2) => max=2, plus independent(1) => originDelta=3.
        // To (3,1) [mud=2]: total = 2 + 3 = 5.
        _test.Eq(navGrid.GetOriginStatusAuraDelta(new Vector2I(2, 1)), 3, "dist=1 origin merges slow(1) with frost(2)->2 + independent(1) = 3.");
        _test.Eq(navGrid.GetStepCost(new Vector2I(2, 1), new Vector2I(3, 1)), 5, "step (2,1)->(3,1) must be Dest(2) + Origin(3) = 5.");
        // From (3,1) [dist 2 from (1,1)]: slow(1) non-stacking with frost_slow(2) => max=2, independent(radius 1) inactive => originDelta=2.
        // To (4,1) [land=1]: total = 1 + 2 = 3.
        _test.Eq(navGrid.GetOriginStatusAuraDelta(new Vector2I(3, 1)), 2, "dist=2 origin merges slow(1) with frost(2)->2.");
        _test.Eq(navGrid.GetStepCost(new Vector2I(3, 1), new Vector2I(4, 1)), 3, "step (3,1)->(4,1) leaves radius 2 and still pays fromCoord aura: 1 + 2 = 3.");
        // From (4,1) [dist 3]: outside both auras, only own slow(1) remains => originDelta=1.
        _test.Eq(navGrid.GetOriginStatusAuraDelta(new Vector2I(4, 1)), 1, "dist=3 origin pays only own slow(1).");
        _test.Eq(navGrid.GetStepCost(new Vector2I(4, 1), new Vector2I(5, 1)), 2, "step (4,1)->(5,1) pays 1 + 1 = 2.");

        AssertExhaustiveStepEquivalence(state, grid, runtime._movement_service, mover, navGrid, "movement_aura_from_coord");
    }

    private void TestInternalFootprintBlockingEdgeAndHeightDelta()
    {
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleGridService grid = runtime._grid_service;

        BattleState state = BuildFlatState(new Vector2I(8, 6));
        // Internal height jump of 2 at (3,2).
        grid.SetHeightOffset(state, new Vector2I(3, 2), 2);
        // Internal blocking temporary wall between (5,2) and (6,2).
        state.PutTemporaryEdgeFeature(
            new BattleTemporaryEdgeFeatureState
            {
                OriginCoord = new Vector2I(5, 2),
                Direction = Vector2I.Right,
                BindingId = "test.internal_wall",
                ActionId = "place_wall",
                CreatedAtTu = 0,
                ExpiresAtTu = 1000,
                Sequence = 1,
                Feature = new BattleEdgeFeatureState
                {
                    feature_kind = BattleEdgeFeatureState.ToStringName(BattleEdgeFeatureKind.Wall),
                    render_kind = BattleEdgeFeatureState.ToStringName(BattleEdgeRenderKind.Wall),
                    render_layers = 1,
                    blocks_move = true,
                    blocks_occupancy = true,
                },
            },
            refreshExisting: true,
            maxActiveEdges: 16
        );

        BattleUnitState large = BuildUnit("large_3x3", "player", new Vector2I(0, 0), new Vector2I(3, 3), movePoints: 10);
        state.SetUnit(large);
        state.active_unit_id = large.unit_id;
        grid.PlaceUnit(state, large, large.GetAnchorCoord(), true);
        runtime.SetupStateForTests(state);

        using var macroField = new MacroNavigationField();
        using ActorNavigationGrid navGrid = ActorNavigationGrid.Bake(state, grid, large, macroField);

        // Anchor (1,1) covers (1..3, 1..3), which straddles height jump into (3,2) -> invalid!
        _test.False(navGrid.CanStandAt(new Vector2I(1, 1)), "3x3 anchor straddling internal height delta > 1 must be blocked.");
        // Anchor (4,1) covers (4..6, 1..3), which straddles internal wall between (5,2) and (6,2) -> invalid!
        _test.False(navGrid.CanStandAt(new Vector2I(4, 1)), "3x3 anchor straddling internal blocking edge must be blocked.");

        AssertExhaustiveStepEquivalence(state, grid, runtime._movement_service, large, navGrid, "internal_edges_3x3");
    }

    private void TestIgnoreUnitObstaclesAndCrossTurnBoundedAStar()
    {
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        BattleGridService grid = runtime._grid_service;

        // 1-tile corridor: (0,0)-(1,0)-(2,0)-(3,0)-(4,0)-(5,0)-(6,0)
        // Mover at (0,0) with movePoints=2; Ally at (3,0) (beyond current-turn budget); Enemy at (6,0).
        BattleState state = BuildFlatState(new Vector2I(7, 1));
        BattleUnitState mover = BuildUnit("corridor_mover", "player", new Vector2I(0, 0), Vector2I.One, movePoints: 2);
        BattleUnitState ally = BuildUnit("corridor_ally", "player", new Vector2I(3, 0), Vector2I.One, movePoints: 2);
        BattleUnitState enemy = BuildUnit("corridor_enemy", "enemy", new Vector2I(6, 0), Vector2I.One, movePoints: 2);

        state.SetUnit(mover);
        state.SetUnit(ally);
        state.SetUnit(enemy);
        state.active_unit_id = mover.unit_id;
        grid.PlaceUnit(state, mover, mover.GetAnchorCoord(), true);
        grid.PlaceUnit(state, ally, ally.GetAnchorCoord(), true);
        grid.PlaceUnit(state, enemy, enemy.GetAnchorCoord(), true);
        runtime.SetupStateForTests(state);

        using var queryService = new BattleMovementQueryService();
        queryService.Setup(20L, state, grid, move_cost_provider: null);

        // Current-turn Dijkstra: zero Delta_crowd, cannot reach beyond ally, can stand at (1,0) and (2,0).
        var currentTurnCosts = new Dictionary<Vector2I, int>();
        _test.True(
            queryService.CollectReachableAnchorCosts(mover.unit_id, mover.GetAnchorCoord(), 2, currentTurnCosts),
            "current-turn reachability query should succeed."
        );
        _test.Eq(currentTurnCosts.Count, 2, "corridor mover with MP=2 should reach (1,0) and (2,0).");
        _test.False(currentTurnCosts.ContainsKey(new Vector2I(3, 0)), "current-turn reachability must never land on ally.");

        // Cross-turn bounded A*: distant ally at (3,0) receives finite Delta_crowd so mover plans
        // to approach (5,0) and truncates current-turn landing to standable (2,0)!
        List<ActorNavigationGrid.CrossTurnApproachCandidate> approach =
            queryService.FindCrossTurnApproachTargets(
                mover.unit_id,
                enemy.unit_id,
                minDistance: 1,
                maxDistance: 1,
                currentTurnMoveBudget: 2,
                maxNodes: 384,
                allyCrowdPenalty: 2
            );
        _test.True(approach.Count > 0, "cross-turn bounded A* should route through distant ally with finite crowd penalty.");
        _test.Eq(
            approach[0].CurrentTurnLandingCoord,
            new Vector2I(2, 0),
            "cross-turn A* current-turn landing must truncate to standable (2,0)."
        );
        _test.Eq(
            approach[0].TotalPathCost,
            5 + 2,
            "cross-turn A* path cost should be 5 base steps + 2 ally crowd penalty = 7."
        );
    }

    private void TestPhaseWalkComputeBoundedApproachCostEquivalence()
    {
        using var grid = new BattleGridService();
        BattleState state = BuildFlatState(new Vector2I(7, 1));
        BattleUnitState mover = BuildUnit("phase_mover", "enemy", new Vector2I(6, 0), Vector2I.One, movePoints: 6);
        BattleUnitState blocker = BuildUnit("phase_mid_blocker", "enemy", new Vector2I(4, 0), Vector2I.One, movePoints: 2);
        BattleUnitState target = BuildUnit("phase_target", "player", new Vector2I(0, 0), Vector2I.One, movePoints: 2);
        state.SetUnit(mover);
        state.SetUnit(blocker);
        state.SetUnit(target);
        grid.PlaceUnit(state, mover, mover.GetAnchorCoord(), true);
        grid.PlaceUnit(state, blocker, blocker.GetAnchorCoord(), true);
        grid.PlaceUnit(state, target, target.GetAnchorCoord(), true);

        // Place a phase-passable temporary wall between (4,0) and (5,0) so normal pathing is blocked.
        state.PutTemporaryEdgeFeature(
            new BattleTemporaryEdgeFeatureState
            {
                OriginCoord = new Vector2I(4, 0),
                Direction = Vector2I.Right,
                BindingId = "phase_approach_wall_4",
                ActionId = "phase_approach_wall_4",
                ExpiresAtTu = 600,
                Feature = new BattleEdgeFeatureState
                {
                    feature_kind = "wall",
                    render_kind = "wall",
                    render_layers = 1,
                    blocks_move = true,
                    blocks_occupancy = true,
                    phase_passable = true,
                },
            },
            true,
            16
        );

        var goals = new HashSet<Vector2I> { new(1, 0) };

        // Without phase permission -> unreachable.
        using (ActorNavigationGrid noPhaseNav = ActorNavigationGrid.Bake(state, grid, mover, macroField: null))
        {
            ActorNavigationGrid.LocalApproachResult blockedRes = noPhaseNav.ComputeBoundedApproachCost(
                mover.GetAnchorCoord(),
                goals
            );
            _test.Eq(blockedRes.Cost, int.MaxValue, "without phase permission, temporary wall must block ComputeBoundedApproachCost.");
        }

        // With phase permission (WallBudget=1) -> crosses wall AND transits blocker at (4,0), matches canonical ResolvePhaseMovePath!
        mover.EquipmentSpatialState.Permissions["phase"] = new("phase", 60, false, 0, 1, 0);
        BattleMovePathResult canonicalBefore = grid.ResolveUnitMovePathTyped(
            state,
            mover,
            mover.GetAnchorCoord(),
            new Vector2I(1, 0),
            int.MaxValue / 4,
            (_, _, coord) => grid.GetUnitMoveCost(state, mover, coord)
        );
        _test.True(canonicalBefore.Allowed, "canonical phase path across temporary wall and blocker must succeed.");

        using (ActorNavigationGrid phaseNav = ActorNavigationGrid.Bake(state, grid, mover, macroField: null))
        {
            var pathIndices = new List<int>();
            ActorNavigationGrid.LocalApproachResult beforeRes = phaseNav.ComputeBoundedApproachCost(
                mover.GetAnchorCoord(),
                goals,
                outPathAnchorIndices: pathIndices
            );
            _test.Eq(
                beforeRes.Cost,
                canonicalBefore.Cost,
                "phase ComputeBoundedApproachCost baseline must match canonical phase path cost."
            );
            _test.True(
                pathIndices.Contains(phaseNav.ToIndex(new Vector2I(3, 0))),
                "phase ComputeBoundedApproachCost must record traversed anchor (3,0) in outPathAnchorIndices."
            );

            // Apply counterfactual frost override (+2 move cost) on (3,0) -> cost must increase by exactly 2.
            int frostIdx = phaseNav.ToIndex(new Vector2I(3, 0));
            var frostOverrides = new Dictionary<int, int>
            {
                [frostIdx] = phaseNav.GetDestTerrainCost(new Vector2I(3, 0)) + 2,
            };
            ActorNavigationGrid.LocalApproachResult afterRes = phaseNav.ComputeBoundedApproachCost(
                mover.GetAnchorCoord(),
                goals,
                destTerrainCostOverrides: frostOverrides
            );
            _test.Eq(
                afterRes.Cost,
                beforeRes.Cost + 2,
                "counterfactual frost override on phase-walk route must increase approach cost by exactly +2."
            );

            // Occupied goal cell (4,0) must not be accepted as a valid endpoint.
            ActorNavigationGrid.LocalApproachResult occupiedGoalRes = phaseNav.ComputeBoundedApproachCost(
                mover.GetAnchorCoord(),
                new HashSet<Vector2I> { new(4, 0) }
            );
            _test.Eq(
                occupiedGoalRes.Cost,
                int.MaxValue,
                "occupied cell (4,0) must not be accepted as a valid phase-walk approach endpoint."
            );
        }
    }

    private void TestMacroNavigationFieldHitRateAndInvalidation()
    {
        BattleGridService grid = new();
        BattleState state = BuildFlatState(new Vector2I(12, 12));
        BattleUnitState actor = BuildUnit("macro_actor", "player", new Vector2I(0, 0), Vector2I.One, movePoints: 6);
        BattleUnitState target = BuildUnit("macro_target", "enemy", new Vector2I(11, 11), Vector2I.One, movePoints: 6);
        state.SetUnit(actor);
        state.SetUnit(target);
        grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
        grid.PlaceUnit(state, target, target.GetAnchorCoord(), true);

        using var service = new BattleMovementQueryService();
        service.Setup(30L, state, grid, move_cost_provider: null);

        long initialTerrainRev = state.TerrainTopologyRevision;
        // Move actor across 20 consecutive steps: OccupancyRevision increments 20 times,
        // TerrainTopologyRevision stays unchanged -> MacroNavigationField hit rate must be > 90%!
        for (int step = 0; step < 20; step++)
        {
            Vector2I nextCoord = new(step % 10, (step / 10) % 10);
            if (nextCoord != actor.GetAnchorCoord())
                grid.MoveUnit(state, actor, nextCoord);

            _test.Eq(
                state.TerrainTopologyRevision,
                initialTerrainRev,
                "ordinary MoveUnit must NOT bump TerrainTopologyRevision."
            );
            MovementReachabilityResult path = service.resolve_current_turn_path_target(
                actor.unit_id,
                actor.GetAnchorCoord(),
                new Vector2I(10, 10),
                6
            );
            _test.True(path.Ok, $"step {step} path query should succeed.");
        }

        MacroNavigationDiagnostics diagBeforeTerrainChange = service.CaptureMacroNavigationDiagnostics();
        long totalLookups = diagBeforeTerrainChange.TopologyCacheHits + diagBeforeTerrainChange.TopologyCacheMisses;
        double hitRate = totalLookups > 0
            ? (double)diagBeforeTerrainChange.TopologyCacheHits / totalLookups
            : 0.0;
        _test.Eq(diagBeforeTerrainChange.TopologyCacheMisses, 1L, "static topology should bake exactly once across 20 moves.");
        _test.True(
            hitRate > 0.90,
            $"MacroNavigationField topology hit rate across 20 moves must exceed 90% (got {hitRate:P1}, hits={diagBeforeTerrainChange.TopologyCacheHits}, misses={diagBeforeTerrainChange.TopologyCacheMisses})."
        );

        // Mutate terrain -> TerrainTopologyRevision increments -> MacroNavigationField must invalidate & rebuild.
        grid.SetBaseTerrain(state, new Vector2I(5, 5), "mud");
        _test.True(
            state.TerrainTopologyRevision > initialTerrainRev,
            "SetBaseTerrain must increment TerrainTopologyRevision."
        );
        ActorNavigationGrid afterTerrainGrid = service.GetOrBakeActorNavigationGrid(actor.unit_id);
        _test.Eq(
            afterTerrainGrid.GetDestTerrainCost(new Vector2I(5, 5)),
            2,
            "MacroNavigationField must invalidate on TerrainTopologyRevision change and reflect new mud cost 2."
        );
        MacroNavigationDiagnostics diagAfterTerrainChange = service.CaptureMacroNavigationDiagnostics();
        _test.Eq(
            diagAfterTerrainChange.TopologyCacheMisses,
            2L,
            "terrain mutation must trigger exactly one fresh topology bake."
        );

        // Mutate height -> TerrainTopologyRevision increments again.
        long terrainRevBeforeHeight = state.TerrainTopologyRevision;
        grid.SetHeightOffset(state, new Vector2I(5, 6), 3);
        _test.True(
            state.TerrainTopologyRevision > terrainRevBeforeHeight,
            "SetHeightOffset must increment TerrainTopologyRevision."
        );
        ActorNavigationGrid afterHeightGrid = service.GetOrBakeActorNavigationGrid(actor.unit_id);
        _test.False(
            afterHeightGrid.CanStepBetweenAnchors(new Vector2I(5, 5), new Vector2I(5, 6)),
            "height delta 3 after SetHeightOffset must immediately block step in re-baked grid."
        );
    }

    /// <summary>
    /// Actor grids borrow the shared macro topology. Cache capacity clears must dispose the
    /// dependent actor grids before topology storage, so this deliberately exceeds 32 trait
    /// combinations before reacquiring the first actor grid.
    /// </summary>
    private void TestActorNavigationGridSurvivesThirtyThreeTraitTopologies()
    {
        BattleGridService grid = new();
        BattleState state = BuildFlatState(new Vector2I(70, 2));
        StringName[] availableTags =
        {
            "fly",
            "wade",
            "amphibious",
            "swim",
            "water_walk",
            "climb",
        };
        var actors = new List<BattleUnitState>();
        for (int actorIndex = 0; actorIndex < 33; actorIndex++)
        {
            BattleUnitState actor = BuildUnit(
                $"trait_topology_actor_{actorIndex}",
                "player",
                new Vector2I(actorIndex * 2, 0),
                Vector2I.One,
                movePoints: 8
            );
            var tags = new List<StringName>();
            for (int tagIndex = 0; tagIndex < availableTags.Length; tagIndex++)
            {
                if ((actorIndex & (1 << tagIndex)) != 0)
                    tags.Add(availableTags[tagIndex]);
            }
            actor.ReplaceMovementTagsTyped(tags);
            actors.Add(actor);
            state.SetUnit(actor);
            grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
        }
        state.active_unit_id = actors[0].unit_id;

        using var service = new BattleMovementQueryService();
        service.Setup(50L, state, grid, move_cost_provider: null);

        ActorNavigationGrid firstGrid = service.GetOrBakeActorNavigationGrid(actors[0].unit_id);
        _test.True(firstGrid.CanStepEdge(0, Vector2I.Right), "first actor's initial baked east edge must be valid.");

        // Populate 33 distinct trait signatures, crossing the bounded macro-topology capacity.
        foreach (BattleUnitState actor in actors)
            _test.True(service.GetOrBakeActorNavigationGrid(actor.unit_id) != null, $"bake actor grid for {actor.unit_id}.");

        // Reacquire after the bounded cache clears: callers must never receive a grid backed by
        // topology storage that was disposed during cache eviction.
        ActorNavigationGrid reacquiredGrid = service.GetOrBakeActorNavigationGrid(actors[0].unit_id);
        _test.True(reacquiredGrid.CanStepEdge(0, Vector2I.Right), "reacquired first grid must have a valid east edge after 33 trait bakes.");
        int cachedCost = reacquiredGrid.GetStepCost(Vector2I.Zero, Vector2I.Right);
        MovementReachabilityResult cachedPath = service.resolve_current_turn_path_target(
            actors[0].unit_id,
            Vector2I.Zero,
            new Vector2I(1, 0),
            8
        );
        _test.True(cachedPath.Ok, "reacquired first actor grid must still resolve its adjacent path.");

        // A fresh owner is the canonical comparison: cache eviction must not alter edge or cost.
        using var freshService = new BattleMovementQueryService();
        freshService.Setup(51L, state, grid, move_cost_provider: null);
        ActorNavigationGrid freshGrid = freshService.GetOrBakeActorNavigationGrid(actors[0].unit_id);
        _test.True(freshGrid.CanStepEdge(0, Vector2I.Right), "fresh first grid's east edge must be valid.");
        _test.Eq(cachedCost, freshGrid.GetStepCost(Vector2I.Zero, Vector2I.Right), "reacquired first-grid edge cost must equal a fresh bake after topology-capacity clearing.");
    }

    /// <summary>
    /// Goal-field keys intentionally describe the target distance band, but the legal seed
    /// anchors additionally depend on live occupancy.  Reusing a field for the same key must
    /// rebuild it when a blocker vacates a newly legal approach cell.
    /// </summary>
    private void TestMacroDistanceFieldRefreshesWhenDynamicGoalSeedChanges()
    {
        BattleGridService grid = new();
        BattleState state = BuildFlatState(new Vector2I(7, 3));
        BattleUnitState actor = BuildUnit("dynamic_seed_actor", "player", new Vector2I(0, 1), Vector2I.One, movePoints: 6);
        BattleUnitState target = BuildUnit("dynamic_seed_target", "enemy", new Vector2I(5, 1), Vector2I.One, movePoints: 6);
        BattleUnitState blocker = BuildUnit("dynamic_seed_blocker", "enemy", new Vector2I(4, 1), Vector2I.One, movePoints: 6);
        state.SetUnit(actor);
        state.SetUnit(target);
        state.SetUnit(blocker);
        grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
        grid.PlaceUnit(state, target, target.GetAnchorCoord(), true);
        grid.PlaceUnit(state, blocker, blocker.GetAnchorCoord(), true);

        const int minDistance = 1;
        const int maxDistance = 1;
        var goalKey = new MacroGoalFieldKey(target.GetAnchorCoord(), Vector2I.One, minDistance, maxDistance);
        using var goalQueryService = new BattleMovementQueryService();
        goalQueryService.Setup(49L, state, grid, move_cost_provider: null);
        MovementDistanceBandResult blockedBand = goalQueryService.CollectDistanceBandDestinations(
            actor.unit_id,
            target.unit_id,
            minDistance,
            maxDistance
        );
        _test.True(blockedBand.Ok, "blocked dynamic-goal fixture must resolve its legal distance-band anchors.");
        _test.False(blockedBand.Coords.Contains(new Vector2I(4, 1)), "occupied west approach must not be a legal macro goal seed.");
        List<ActorNavigationGrid.CrossTurnApproachCandidate> blockedApproaches =
            goalQueryService.FindCrossTurnApproachTargets(
                actor.unit_id,
                target.unit_id,
                minDistance,
                maxDistance,
                currentTurnMoveBudget: 6,
                maxNodes: 128
            );
        _test.False(
            blockedApproaches.Any(candidate => candidate.DestinationCoord == new Vector2I(4, 1)),
            "production cross-turn query must not return the occupied west approach."
        );
        List<Vector2I> blockedSeeds = blockedBand.Coords.ToList();

        using var warmFieldOwner = new MacroNavigationField();
        MacroNavigationField.MacroTopologyEntry warmTopology = warmFieldOwner.GetOrBuildTopology(
            state,
            grid,
            MacroNavigationField.ComputeMovementTraitSignature(actor.GetMovementTagsReadViewTyped().Tags, null),
            actor.GetFootprintSize()
        );
        MacroNavigationField.MacroDistanceField initiallyBlocked = warmFieldOwner.GetOrBuildDistanceField(
            warmTopology,
            goalKey,
            blockedSeeds
        );
        _test.Eq(initiallyBlocked.GetDistance(new Vector2I(4, 1)), 2, "blocked fixture's old seed field reaches (4,1) from the only legal opposite-side approach.");

        // This is the live-state transition represented by FindCrossTurnApproachTargets: the
        // west approach was occupied while warming, then becomes a legal distance-band seed.
        grid.MoveUnit(state, blocker, new Vector2I(6, 0));
        MovementDistanceBandResult freedBand = goalQueryService.CollectDistanceBandDestinations(
            actor.unit_id,
            target.unit_id,
            minDistance,
            maxDistance
        );
        _test.True(freedBand.Ok, "freed dynamic-goal fixture must resolve its legal distance-band anchors.");
        _test.True(freedBand.Coords.Contains(new Vector2I(4, 1)), "vacated west approach must become a legal macro goal seed.");
        List<ActorNavigationGrid.CrossTurnApproachCandidate> freedApproaches =
            goalQueryService.FindCrossTurnApproachTargets(
                actor.unit_id,
                target.unit_id,
                minDistance,
                maxDistance,
                currentTurnMoveBudget: 6,
                maxNodes: 128
            );
        _test.True(
            freedApproaches.Any(candidate => candidate.DestinationCoord == new Vector2I(4, 1)),
            "production cross-turn query must requery its cached distance field and return the newly freed west approach."
        );
        List<Vector2I> freedSeeds = freedBand.Coords.ToList();
        MacroNavigationField.MacroDistanceField warmAfterFree = warmFieldOwner.GetOrBuildDistanceField(
            warmTopology,
            goalKey,
            freedSeeds
        );

        using var coldFieldOwner = new MacroNavigationField();
        MacroNavigationField.MacroTopologyEntry coldTopology = coldFieldOwner.GetOrBuildTopology(
            state,
            grid,
            MacroNavigationField.ComputeMovementTraitSignature(actor.GetMovementTagsReadViewTyped().Tags, null),
            actor.GetFootprintSize()
        );
        MacroNavigationField.MacroDistanceField coldAfterFree = coldFieldOwner.GetOrBuildDistanceField(
            coldTopology,
            goalKey,
            freedSeeds
        );

        _test.Eq(coldAfterFree.GetDistance(new Vector2I(4, 1)), 0, "fresh field must seed the newly freed approach at distance zero.");
        _test.Eq(
            warmAfterFree.GetDistance(new Vector2I(4, 1)),
            coldAfterFree.GetDistance(new Vector2I(4, 1)),
            "same-key cached field must refresh when occupancy changes the legal goal seeds."
        );

        long hitsBeforeReorder = warmFieldOwner.CaptureDiagnostics().DistanceFieldCacheHits;
        freedSeeds.Reverse();
        MacroNavigationField.MacroDistanceField reordered = warmFieldOwner.GetOrBuildDistanceField(
            warmTopology,
            goalKey,
            freedSeeds
        );
        _test.Eq(reordered.GetDistance(new Vector2I(4, 1)), 0, "goal ordering must not change the field.");
        _test.Eq(
            warmFieldOwner.CaptureDiagnostics().DistanceFieldCacheHits,
            hitsBeforeReorder + 1,
            "reordering the same goals must preserve distance field reuse."
        );
    }

    private void TestProbeCountsOnlyFirstQueryCacheReuseAcrossDecisions()
    {
        var grid = new BattleGridService();
        BattleState state = BuildFlatState(new Vector2I(7, 3));
        BattleUnitState actor = BuildUnit("probe_actor", "player", new Vector2I(0, 1), Vector2I.One, 6);
        BattleUnitState target = BuildUnit("probe_target", "enemy", new Vector2I(5, 1), Vector2I.One, 6);
        BattleUnitState ally = BuildUnit("probe_ally", "player", Vector2I.Zero, Vector2I.One, 6);
        foreach (BattleUnitState unit in new[] { actor, target, ally })
        {
            state.SetUnit(unit);
            grid.PlaceUnit(state, unit, unit.GetAnchorCoord(), true);
        }

        using var service = new BattleMovementQueryService();
        service.Setup(50L, state, grid, move_cost_provider: null);
        var probe = new BattleAiDecisionProbe();
        using var attachment = BattleAiDecisionProbe.Attach(probe);

        QueryTwiceInNewDecision();
        QueryTwiceInNewDecision();
        grid.MoveUnit(state, ally, Vector2I.Right);
        QueryTwiceInNewDecision();

        _test.Eq(probe.DecisionsWithDistanceBandQuery, 3L, "Repeated queries must not increase the decision sample count.");
        var path = probe.GetCacheCounts(BattleAiDecisionProbe.Cache.PathResult);
        _test.Eq(path.Hits, 4L, "Path-result totals include all hits.");
        _test.Eq(path.FirstQueryCrossStepHits, 1L, "Only the second decision begins with a previous path result.");
        _test.Eq(path.FirstQueryMisses, 2L, "Occupancy changes invalidate path results.");
        foreach (var cache in new[] { BattleAiDecisionProbe.Cache.Topology, BattleAiDecisionProbe.Cache.DistanceField })
        {
            var counts = probe.GetCacheCounts(cache);
            _test.Eq(counts.FirstQueryCrossStepHits, 1L, $"{cache} must survive a move outside its goal band.");
            _test.Eq(counts.FirstQueryMisses, 1L, $"{cache} must record the cold first query.");
        }

        void QueryTwiceInNewDecision()
        {
            using var decision = BattleAiDecisionProbe.BeginDecision();
            for (int i = 0; i < 2; i++)
            {
                MovementPathTargetResult result = service.CollectDistanceBandPathTargetsTyped(
                    actor.unit_id, target.unit_id, 1, 1, 6, 128, 8, 0,
                    includeOrigin: false, preferProgress: false, useBoundedCrossTurn: true
                );
                _test.True(result.Ok && result.Candidates.Count > 0, "Probe fixture must resolve legal movement targets.");
            }
        }
    }

    private void TestLarge50x50GridNoFixedCap()
    {
        BattleGridService grid = new();
        BattleState state = BuildFlatState(new Vector2I(50, 50));
        BattleUnitState actor = BuildUnit("large_map_actor", "player", new Vector2I(0, 0), new Vector2I(2, 2), movePoints: 10);
        BattleUnitState target = BuildUnit("large_map_target", "enemy", new Vector2I(47, 47), new Vector2I(2, 2), movePoints: 10);
        state.SetUnit(actor);
        state.SetUnit(target);
        grid.PlaceUnit(state, actor, actor.GetAnchorCoord(), true);
        grid.PlaceUnit(state, target, target.GetAnchorCoord(), true);

        using var service = new BattleMovementQueryService();
        service.Setup(40L, state, grid, move_cost_provider: null);

        var reachable = new Dictionary<Vector2I, int>();
        _test.True(
            service.CollectReachableAnchorCosts(actor.unit_id, actor.GetAnchorCoord(), 10, reachable),
            "50x50 (2500-cell) reachability should succeed cleanly without fixed cap."
        );
        _test.True(reachable.Count > 40, "50x50 2x2 unit with MP=10 should reach many anchors.");

        MovementReachabilityResult farPath = service.resolve_current_turn_path_target(
            actor.unit_id,
            actor.GetAnchorCoord(),
            new Vector2I(45, 47),
            10
        );
        _test.True(farPath.Ok, "50x50 cross-map shortest path using MacroNavigationField should succeed.");
        _test.Eq(farPath.Cost, 92, "50x50 flat path (0,0)->(45,47) should have exact cost 92.");
    }

    private void AssertExhaustiveStepEquivalence(
        BattleState state,
        BattleGridService grid,
        BattleMovementService movementService,
        BattleUnitState actor,
        ActorNavigationGrid navGrid,
        string label
    )
    {
        Vector2I mapSize = state.map_size;
        Vector2I[] dirs = { Vector2I.Right, Vector2I.Left, Vector2I.Down, Vector2I.Up };
        int mismatches = 0;

        for (int y = 0; y < mapSize.Y; y++)
        {
            for (int x = 0; x < mapSize.X; x++)
            {
                Vector2I from = new(x, y);
                bool canonicalStand = grid.CanPlaceFootprint(
                    state,
                    from,
                    actor.GetFootprintSize(),
                    actor.unit_id,
                    actor
                );
                bool bakedStand = navGrid.CanStandAt(from);
                if (canonicalStand != bakedStand)
                {
                    mismatches++;
                    if (mismatches <= 5)
                    {
                        _test.Fail(
                            $"[{label}] CanStand mismatch at {from}: canonical={canonicalStand}, baked={bakedStand}"
                        );
                    }
                }

                for (int d = 0; d < dirs.Length; d++)
                {
                    Vector2I to = from + dirs[d];
                    if (to.X < 0 || to.Y < 0 || to.X >= mapSize.X || to.Y >= mapSize.Y)
                        continue;

                    bool canonicalStep = grid.CanUnitStepBetweenAnchors(state, actor, from, to);
                    bool bakedStep = navGrid.CanStepBetweenAnchors(from, to);
                    if (canonicalStep != bakedStep)
                    {
                        mismatches++;
                        if (mismatches <= 5)
                        {
                            _test.Fail(
                                $"[{label}] CanStep mismatch {from}->{to}: canonical={canonicalStep}, baked={bakedStep}"
                            );
                        }
                    }

                    if (canonicalStep)
                    {
                        int canonicalCost = movementService.GetMoveCostForUnitStep(actor, from, to);
                        int bakedCost = navGrid.GetStepCost(from, to);
                        if (canonicalCost != bakedCost)
                        {
                            mismatches++;
                            if (mismatches <= 5)
                            {
                                _test.Fail(
                                    $"[{label}] StepCost mismatch {from}->{to}: canonical={canonicalCost}, baked={bakedCost}"
                                );
                            }
                        }
                    }
                }
            }
        }

        _test.Eq(mismatches, 0, $"[{label}] expected 0 rule-equivalence mismatches against canonical services.");
    }

    private static BattleState BuildFlatState(Vector2I mapSize)
    {
        var state = new BattleState
        {
            battle_id = "actor_nav_grid_equiv",
            map_size = mapSize,
            timeline = new BattleTimelineState(),
        };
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
                        base_terrain = "land",
                    }
                );
            }
        }
        return state;
    }

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        Vector2I footprintSize,
        int movePoints
    )
    {
        BattleUnitState unit = BattleUnitTestBuilder.Create(unitId)
            .InFaction(factionId)
            .At(coord)
            .WithVitals(100, 100)
            .WithResources(movePoints: movePoints, ap: 2)
            .Build();
        int bodySize = footprintSize.X switch
        {
            2 => BattleUnitState.BodySizeLarge,
            3 => BattleUnitState.BodySizeHuge,
            4 => BattleUnitState.BodySizeGargantuan,
            5 => BattleUnitState.BodySizeBoss,
            _ => BattleUnitState.BodySizeMedium,
        };
        unit.SetBodySizeProjection(bodySize);
        return unit;
    }

    private static BattleTerrainEffectState BuildTimedMovementField(
        StringName fieldInstanceId,
        StringName effectId,
        int delta
    ) =>
        new()
        {
            field_instance_id = fieldInstanceId,
            effect_id = effectId,
            effect_type = "movement_cost",
            lifetime_policy = "battle",
            move_cost_delta = delta,
            target_team_filter = "any",
        };
}
