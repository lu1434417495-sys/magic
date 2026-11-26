using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_world_definition_reference_edges_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private readonly WorldMapContentValidator _validator = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestFacilityAndSettlementReferences();
            TestWildSpawnBoundsAndCatalog();
            TestMountedSubmapReferences();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected world definition exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("World definition reference edges regression"));
        }
    }

    private void TestFacilityAndSettlementReferences()
    {
        var facility = new FacilityDefinition(
            "guild", "Guild", "service", 0, new[] { "trade" },
            new[]
            {
                new FacilityNpcDefinition("", "Unnamed clerk", "trade", "guild_shop", "counter"),
                new FacilityNpcDefinition("clerk", "Clerk", "trade", "guild_shop", "counter"),
                new FacilityNpcDefinition("clerk", "Duplicate clerk", "", "", "counter"),
            },
            "trade"
        );
        var emptyFacility = new FacilityDefinition(
            "empty_guild", "", "service", 0, Array.Empty<string>(), Array.Empty<FacilityNpcDefinition>(), "");
        var unkeyedFacility = new FacilityDefinition(
            "", "Unkeyed", "service", 0, Array.Empty<string>(), Array.Empty<FacilityNpcDefinition>(), "trade");
        var slot = new FacilitySlotDefinition("counter", Vector2I.Zero, "trade", true);
        var settlement = new SettlementDefinition(
            "port", "", (int)SettlementTierKind.Village,
            new[] { slot, new FacilitySlotDefinition("counter", Vector2I.One, "", false),
                new FacilitySlotDefinition("", Vector2I.One, "trade", false) },
            new[] { "guild", "", "missing_guaranteed" },
            new[] { new WeightedFacilityDefinition("guild", 3), new WeightedFacilityDefinition("", 1),
                new WeightedFacilityDefinition("missing_optional", 0) },
            2
        );
        var unkeyedSettlement = new SettlementDefinition(
            "", "Unkeyed port", (int)SettlementTierKind.Village, Array.Empty<FacilitySlotDefinition>(),
            Array.Empty<string>(), Array.Empty<WeightedFacilityDefinition>(), 0);
        var definition = TestWorldGenerationDefinitionFactory.Create(
            "misconfigured_port",
            settlementLibrary: new[] { settlement, settlement, unkeyedSettlement },
            facilityLibrary: new[] { facility, facility, emptyFacility, unkeyedFacility },
            settlementDistribution: new[]
            {
                new SettlementDistributionDefinition("port", Vector2I.Zero, "friendly", ""),
                new SettlementDistributionDefinition("unknown_port", Vector2I.One, "", ""),
                new SettlementDistributionDefinition("", Vector2I.One, "friendly", ""),
            }
        );

        AssertDiagnostics(
            Validate(definition),
            "facility missing facility_id", "duplicate facility_id guild",
            "World facility empty_guild in misconfigured_port is missing display_name",
            "empty_guild in misconfigured_port must declare interaction_type or bound service NPCs",
            "NPC missing npc_id", "duplicate npc_id clerk",
            "NPC clerk in misconfigured_port is missing service_type",
            "NPC clerk in misconfigured_port is missing interaction_script_id",
            "settlement missing settlement_id", "duplicate settlement_id port",
            "World settlement port in misconfigured_port is missing display_name",
            "slot missing slot_id", "duplicate slot_id counter", "slot counter in misconfigured_port is missing slot_tag",
            "empty guaranteed facility id", "missing guaranteed facility missing_guaranteed",
            "optional facility missing facility_id", "missing optional facility missing_optional",
            "optional facility missing_optional with non-positive weight",
            "distribution rule missing settlement_id", "distribution references missing settlement unknown_port",
            "distribution for unknown_port is missing faction_id"
        );
    }

    private void TestWildSpawnBoundsAndCatalog()
    {
        var definition = TestWorldGenerationDefinitionFactory.Create(
            "invalid_hunting_ground",
            chunkSize: new Vector2I(8, 0),
            startingWildSpawnMinDistance: 7,
            startingWildSpawnMaxDistance: 6,
            startingArea: new WorldStartingAreaDefinition(new Vector2I(2, 0), 1),
            guaranteeStartingWildEncounter: true,
            startingWildSpawnRegionTag: "missing_start",
            wildMonsterDistribution: new[]
            {
                new WildSpawnRuleDefinition(
                    "", WorldVerticalBandKind.Unknown, "Wolves", "", "",
                    "", 0, -1, -1, Array.Empty<Vector2I>()),
                new WildSpawnRuleDefinition(
                    "north", WorldVerticalBandKind.North, "Wolves", "missing_woods", "missing_town",
                    "", 1, 0, 0,
                    new[] { new Vector2I(0, -1), new Vector2I(-1, 0), new Vector2I(2, 0), new Vector2I(0, 2) }),
            }
        );

        var errors = Validate(definition);
        AssertDiagnostics(
            errors,
            "invalid starting_area", "invalid chunk_size", "starting_wild_spawn_min_distance greater than max distance",
            "starting_wild_spawn_region_tag must reference exactly one wild spawn rule",
            "missing region_tag", "invalid vertical_band", "must declare encounter_profile_id",
            "missing battle encounter missing_woods", "missing settlement battle encounter missing_town",
            "without settlement_encounter_display_name", "non-positive density_per_chunk",
            "negative vision_range", "negative min_distance_to_settlement", "empty chunk_coords"
        );
        _test.Eq(errors.Count(error => error.Contains("outside world chunk range", StringComparison.Ordinal)),
            4, "Every out-of-bounds chunk is rejected on both axes");

        var valid = TestWorldGenerationDefinitionFactory.Create(
            "valid_hunting_ground",
            guaranteeStartingWildEncounter: true,
            startingWildSpawnRegionTag: "north",
            wildMonsterDistribution: new[]
            {
                new WildSpawnRuleDefinition(
                    "north", WorldVerticalBandKind.North, "Wolves", "woods", "town",
                    "Town wolves", 1, 0, 0, new[] { new Vector2I(1, 1) }),
            }
        );
        IEnumerable<StringName> encounters = new[] { "unused", "woods", "town" }.Select(id => new StringName(id));
        _test.Eq(_validator.ValidateGenerationConfigTyped(valid, "valid_hunting_ground", encounters).Count,
            0, "Boundary chunks and authored encounter references are accepted");
    }

    private void TestMountedSubmapReferences()
    {
        var child = TestWorldGenerationDefinitionFactory.Create(
            "cave", startingArea: new WorldStartingAreaDefinition(Vector2I.One, double.PositiveInfinity));
        var cave = new MountedSubmapDefinition("cave_entry", "Cave", "cave", "", child);
        var definition = TestWorldGenerationDefinitionFactory.Create(
            "overworld",
            mountedSubmaps: new[]
            {
                cave,
                cave,
                new MountedSubmapDefinition("mismatch", "Mismatched cave", "another_cave", "", child),
                new MountedSubmapDefinition("", "Unkeyed cave", "cave", "", child),
            },
            worldEvents: new[]
            {
                EnterEvent("", Vector2I.Zero, "cave_entry"),
                EnterEvent("gate", new Vector2I(0, -1), "cave_entry"),
                EnterEvent("gate", new Vector2I(16, 0), ""),
                EnterEvent("ghost_entry", new Vector2I(0, 16), "missing_cave"),
                EnterEvent("west_entry", new Vector2I(-1, 0), "cave_entry"),
            }
        );

        var errors = Validate(definition);
        AssertDiagnostics(
            errors,
            "duplicate mounted submap_id cave_entry", "mounted submap missing submap_id",
            "resolved generation_id cave instead of another_cave", "config cave has invalid starting_area",
            "world event missing event_id", "duplicate world event_id gate",
            "enter_submap is missing target_submap_id", "missing target_submap_id missing_cave"
        );
        _test.Eq(errors.Count(error => error.Contains("outside world cell range", StringComparison.Ordinal)),
            4, "World event coordinates must be inside both cell axes");
        _test.Eq(errors.Count(error => error.Contains("config cave has invalid starting_area", StringComparison.Ordinal)),
            1, "The same mounted generation's diagnostics are emitted once");
    }

    private List<string> Validate(WorldGenerationDefinition definition) =>
        _validator.ValidateGenerationConfigTyped(definition, definition.GenerationId.ToString(), Array.Empty<StringName>());

    private void AssertDiagnostics(IReadOnlyList<string> errors, params string[] fragments)
    {
        foreach (string fragment in fragments)
            _test.True(errors.Any(error => error.Contains(fragment, StringComparison.Ordinal)),
                $"Expected world diagnostic containing '{fragment}': {string.Join(" | ", errors)}");
    }

    private static WorldEventDefinition EnterEvent(string id, Vector2I coordinate, string submap) =>
        new(id, id, coordinate, "enter_submap", submap, "", "", "");
}
