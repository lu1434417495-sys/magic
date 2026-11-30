using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_world_context_discovery_and_harvest_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDiscoveryAndHarvestUpdateTheActiveWorld();
            TestGeneratedSubmapWithoutSavedPlayerPosition();
        }
        catch (Exception exception)
        {
            _test.Fail($"World context regression threw: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("World context discovery and harvest regression"));
        }
    }

    private void TestDiscoveryAndHarvestUpdateTheActiveWorld()
    {
        var context = new WorldMapDataContext();
        var grid = new WorldMapGridSystem();
        Vector2I eventCoord = new(1, 1);
        Vector2I hiddenCoord = new(2, 1);
        Vector2I resourceCoord = new(3, 1);
        Vector2I exhaustedCoord = new(4, 1);
        Vector2I npcCoord = new(5, 1);
        Vector2I settlementCoord = new(6, 1);
        var farm = WorldMapResourceNodeData.Create("farm", WorldMapResourceNodeData.KindFarm, resourceCoord);
        var mine = WorldMapResourceNodeData.Create("mine", WorldMapResourceNodeData.KindMine, exhaustedCoord)
            .WithRemainingCharges(0);
        var world = new Dictionary<string, object>
        {
            ["player_start_coord"] = new Vector2I(2, 2),
            ["resource_nodes"] = new object[] { farm.BuildSaveSnapshotPlain(), mine.BuildSaveSnapshotPlain() },
            ["world_events"] = new object[]
            {
                new Dictionary<string, object>
                {
                    ["event_id"] = "open_path", ["world_coord"] = eventCoord,
                    ["event_type"] = "enter_submap", ["target_submap_id"] = "cave",
                    ["is_discovered"] = false,
                },
                new Dictionary<string, object>
                {
                    ["event_id"] = "gated_path", ["world_coord"] = hiddenCoord,
                    ["discovery_condition_id"] = "never_true",
                    ["is_discovered"] = false,
                },
            },
            ["world_npcs"] = new object[]
            {
                new Dictionary<string, object> { ["coord"] = npcCoord, ["display_name"] = "Scout", ["faction_id"] = "village" },
            },
            ["settlements"] = new object[]
            {
                new Dictionary<string, object>
                {
                    ["entity_id"] = "village", ["settlement_id"] = "village", ["display_name"] = "Village",
                    ["origin"] = settlementCoord, ["footprint_size"] = Vector2I.One,
                    ["settlement_state"] = WorldMapSettlementStateData.CreateDefault(visited: false).BuildSnapshotPlain(),
                },
            },
        };
        using var worldLease = Project(world);
        try
        {
            context.BindRootWorldData(worldLease.Value);
            var invalid = new Vector2I(-1, -1);
            var sync = context.SyncActiveWorldContext(
                TestWorldGenerationDefinitionFactory.Create(), grid, invalid, invalid
            );
            _test.Eq(sync.PlayerCoord, new Vector2I(2, 2), "An off-map player coordinate falls back to the saved root start.");
            _test.Eq(sync.SelectedCoord, sync.PlayerCoord, "An off-map selection follows the synchronized player.");
            _test.True(context.GetWorldEventAt(eventCoord)?.IsTriggerableSubmapEntry == true,
                "An event with no discovery condition becomes available during synchronization.");
            _test.True(context.GetWorldEventAt(hiddenCoord) == null, "The gated event stays hidden.");
            _test.Eq(context.GetDiscoveredWorldEvents().Count, 1, "Only the discovered event enters the display index.");

            foreach (Vector2I occupied in new[] { eventCoord, hiddenCoord, resourceCoord, npcCoord, settlementCoord })
                _test.False(context.IsEncounterPlacementCoordAvailable(occupied), $"Encounter placement must preserve the object at {occupied}.");
            _test.True(context.IsEncounterPlacementCoordAvailable(Vector2I.Zero), "An empty coordinate can host an encounter.");
            _test.False(context.TryHarvestResourceNodeAt(Vector2I.Zero), "An empty coordinate has no yield.");
            _test.False(context.TryHarvestResourceNodeAt(exhaustedCoord), "An exhausted node cannot be harvested.");
            for (int remaining = farm.MaxCharges - 1; remaining >= 0; remaining--)
            {
                _test.True(context.TryHarvestResourceNodeAt(resourceCoord), "Each remaining farm charge can be consumed once.");
                if (remaining > 0)
                    _test.Eq(context.GetResourceNodeAt(resourceCoord)?.RemainingCharges, (int?)remaining, "The coordinate index reflects the new charge count.");
            }
            _test.True(context.GetResourceNodeAt(resourceCoord) == null, "Depletion removes the farm from the coordinate index.");
            _test.True(context.IsEncounterPlacementCoordAvailable(resourceCoord), "A removed node frees its coordinate.");
            _test.False(context.TryHarvestResourceNodeAt(resourceCoord), "A depleted node cannot pay out twice.");

            using var saved = Project(context.GetRootWorldDataSnapshotPlain());
            WorldRuntimeData restored = WorldRuntimeData.FromDictionary(saved.Value);
            _test.Eq(restored?.ResourceNodes.Count, (int?)1, "Root save only retains the unrelated exhausted node.");
            _test.True(restored?.WorldEvents[0].IsDiscovered == true, "Automatic discovery is saved in the root data.");
        }
        finally
        {
            context.Dispose();
        }
    }

    private void TestGeneratedSubmapWithoutSavedPlayerPosition()
    {
        var grid = new WorldMapGridSystem();
        var context = new WorldMapDataContext();
        var caveStart = new Vector2I(3, 2);
        var child = TestWorldGenerationDefinitionFactory.Create("cave_generation");
        var definition = TestWorldGenerationDefinitionFactory.Create(
            "root_generation",
            mountedSubmaps: new[] { new MountedSubmapDefinition("cave", "Cave", child.GenerationId, "", child) }
        );
        using var save = Project(new Dictionary<string, object>
        {
            ["mounted_submaps"] = new Dictionary<string, object>
            {
                ["cave"] = new Dictionary<string, object>
                {
                    ["is_generated"] = true,
                    ["world_generation_id"] = "cave_generation",
                    ["world_data"] = new Dictionary<string, object> { ["player_start_coord"] = caveStart },
                },
            },
        });
        try
        {
            context.BindRootWorldData(save.Value);
            context.SyncActiveWorldContext(definition, grid, Vector2I.Zero, Vector2I.Zero);
            Vector2I rootCoord = new(2, 1);
            WorldMapSubmapEnterResult enter = context.EnterSubmap("cave", "", rootCoord);
            _test.True(enter.Ok, "A generated submap can be entered without an explicit saved position.");
            _test.Eq(enter.PlayerCoord, caveStart, "First entry uses the submap's start coordinate.");
            var invalid = new Vector2I(-1, -1);
            _test.Eq(context.SyncActiveWorldContext(definition, grid, invalid, invalid).PlayerCoord,
                caveStart, "Synchronization also falls back to the submap's start coordinate.");
            _test.True(context.GetSubmapReturnHintText().Length > 0, "An omitted return hint has a display fallback.");

            Vector2I exploredCoord = new(4, 3);
            WorldMapSubmapReturnResult exit = context.ReturnFromActiveSubmap(exploredCoord);
            _test.True(exit.Ok, "A successful entry provides a return destination.");
            _test.Eq(exit.TargetMapId, "", "The return destination is the root map.");
            _test.Eq(exit.PlayerCoord, rootCoord, "Rejected entries leave the valid return position intact.");
            context.SyncActiveWorldContext(definition, grid, exit.PlayerCoord, exit.PlayerCoord);
            _test.Eq(context.EnterSubmap("cave", "", rootCoord).PlayerCoord,
                exploredCoord, "Re-entry prefers the last position in the submap.");
        }
        finally
        {
            context.Dispose();
        }
    }

    private static GodotProjectionLease<GDictionary> Project(IReadOnlyDictionary<string, object> data) =>
        RuntimePlainPayload.ProjectDictionaryLease(data, "world_context_test", LifetimeDomain.Request, "world_context_test");
}
