using System;
using System.Linq;
using Godot;

public partial class run_observation_target_line_cache_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => Run();

    private void Run()
    {
        try
        {
            RunOnFlatBoard(TestGeometryReuseAndInvalidation);
            RunOnFlatBoard(TestTemporaryEdgeGeometryInvalidation);
            RunOnFlatBoard(TestObservationWritesKeepFactionSharingOrder);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Observation target-line cache regression"));
    }

    private void TestTemporaryEdgeGeometryInvalidation(BattleState state, BattleGridService grid)
    {
        BattleUnitState observer = Unit(state, "edge_observer", "red", new(0, 1));
        BattleUnitState target = Unit(state, "edge_target", "blue", new(5, 1));
        var cache = new BattleSkillLineOfSightRules.TargetLineCache();

        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            true, "Initial target line crosses no temporary edge");
        _test.True(
            state.PutTemporaryEdgeFeature(
                new BattleTemporaryEdgeFeatureState
                {
                    OriginCoord = new Vector2I(2, 1),
                    Direction = Vector2I.Right,
                    BindingId = "observation_cache_wall",
                    ActionId = "observation_cache_wall",
                    CreatedAtTu = 0,
                    ExpiresAtTu = 100,
                    Feature = BattleEdgeFeatureState.MakeWall(),
                },
                refreshExisting: false,
                maxActiveEdges: 0
            ),
            "Temporary wall fixture is accepted."
        );
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            false, "Temporary edge insertion invalidates cached sight");

        state.timeline.current_tu = 100;
        _test.Eq(state.RemoveExpiredTemporaryEdgeFeatures(), 1,
            "Temporary wall expires through the production owner.");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            true, "Temporary edge expiry invalidates cached sight");
    }

    private void TestGeometryReuseAndInvalidation(BattleState state, BattleGridService grid)
    {
        BattleUnitState observer = Unit(state, "observer", "red", new(0, 0));
        BattleUnitState target = Unit(state, "target", "blue", new(5, 0));
        var cache = new BattleSkillLineOfSightRules.TargetLineCache();

        grid.SetBaseTerrain(state, new Vector2I(4, 0), "deep_water");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            false, "Initial medium target line is blocked by deep water");

        grid.SetBaseTerrain(state, new Vector2I(4, 0), "land");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            true, "Terrain revision opens the cached target line");
        grid.SetBaseTerrain(state, new Vector2I(4, 0), "deep_water");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            false, "Second terrain revision closes the cached target line");

        long unchangedOccupancyRevision = state.OccupancyRevision;
        _test.True(target.SetBodySizeCategory("large"), "Fixture target becomes large.");
        _test.Eq(state.OccupancyRevision, unchangedOccupancyRevision,
            "Direct body-size projection does not change the global occupancy revision.");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            true, "Target footprint replacement invalidates its cached geometry");

        target.RestoreBodyShapeProjection(
            "medium",
            BattleUnitState.BodySizeMedium,
            Vector2I.One,
            new[] { new Vector2I(5, 0) }
        );
        _test.Eq(state.OccupancyRevision, unchangedOccupancyRevision,
            "Body-shape restore does not change the global occupancy revision.");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            false, "Restored target footprint invalidates its cached geometry");

        observer.SetAnchorCoord(new Vector2I(4, 0));
        _test.Eq(state.OccupancyRevision, unchangedOccupancyRevision,
            "Direct source anchor projection does not change the global occupancy revision.");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            true, "Source occupied-coordinate replacement invalidates its cached geometry");

        observer.SetAnchorCoord(new Vector2I(0, 0));
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            false, "Source anchor restoration invalidates its cached geometry");

        observer.AddMovementTagTyped("fly");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            true, "Source entry capability participates in the cache key");

        _test.True(grid.MoveUnit(state, target, new Vector2I(5, 2)), "Fixture target move commits.");
        AssertCachedMatchesCanonical(cache, state, grid, observer, target,
            true, "Committed target movement remains equal to canonical sight");
    }

    private void AssertCachedMatchesCanonical(
        BattleSkillLineOfSightRules.TargetLineCache cache,
        BattleState state,
        BattleGridService grid,
        BattleUnitState observer,
        BattleUnitState target,
        bool expected,
        string scenario
    )
    {
        bool cached = cache.HasClearTargetLine(state, grid, observer, target);
        bool canonical = BattleSkillLineOfSightRules.HasClearTargetLine(
            state,
            grid,
            observer,
            target
        );
        _test.Eq(canonical, expected, $"Canonical result: {scenario}.");
        _test.Eq(cached, canonical, $"Cached result matches canonical: {scenario}.");
        _test.Eq(cache.HasClearTargetLine(state, grid, observer, target), canonical,
            $"Repeated cached result remains canonical: {scenario}.");
    }

    private void TestObservationWritesKeepFactionSharingOrder(BattleState state, BattleGridService grid)
    {
        state.ReplaceEnvironmentSnapshot(
            BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "night" })
        );
        BattleUnitState target = Unit(state, "hidden_target", "blue", new(3, 1));
        Unit(state, "first_observer", "red", new(0, 1));
        Unit(state, "second_observer", "red", new(1, 1));
        target.AddCreatureTypeTagTyped("undead");
        target.ConcealmentState.Hidden = new BattleConcealmentSource
        {
            SourceKey = "fixture_hide",
            ExpiresAtTu = 100,
        };
        target.ConcealmentState.HideTotal = 15;

        var service = new BattleConcealmentService(
            state,
            grid,
            () => 20,
            (unit, _) => unit.unit_id == "second_observer" ? 10 : 0
        );
        service.RefreshObservations();

        BattleFactionObservationState memory = target.ConcealmentState.ForFaction("red");
        _test.True(memory.DiscoveredHidden, "Later observer still shares hidden detection with its faction.");
        _test.Eq(memory.LastKnownCoord, target.GetAnchorCoord(), "Faction memory retains the observed coordinate.");
        _test.True(
            memory.KnownCreatureTypeTags.Contains((StringName)"undead"),
            "Visible identity is shared after detection."
        );

        var firstKnownTags = memory.KnownCreatureTypeTags;
        service.RefreshObservations();
        _test.True(
            ReferenceEquals(firstKnownTags, memory.KnownCreatureTypeTags),
            "Unchanged visible tags are not recopied during a repeated refresh."
        );

        target.AddCreatureTypeTagTyped("shapechanger");
        service.RefreshObservations();
        _test.True(
            memory.KnownCreatureTypeTags.Contains((StringName)"shapechanger"),
            "Changed visible identity still invalidates the tag projection."
        );
    }

    private static void RunOnFlatBoard(Action<BattleState, BattleGridService> test)
    {
        using var grid = new BattleGridService();
        BattleState state = BattleTestFixture.BuildFlatState("observation_target_line_cache", new(7, 3));
        try
        {
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "day" }));
            test(state, grid);
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(state);
        }
    }

    private static BattleUnitState Unit(
        BattleState state,
        string id,
        string faction,
        Vector2I coord
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, currentAp: 3, currentHp: 100);
        state.SetUnit(unit);
        return unit;
    }
}
