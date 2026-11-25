using System;
using System.Collections.Generic;
using Godot;

public partial class run_world_save_record_validation_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private readonly SaveSerializer _serializer = new();
    private static readonly Vector2I MineCoord = new(3, 4);

    public override void _Initialize()
    {
        try
        {
            TestWorldHeader();
            TestResourceNode();
            TestReturnStack();
            TestMountedSubmaps();
            TestSettlementShopState();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected world save validation failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("World save record validation regression"));
        }
    }

    private void TestWorldHeader()
    {
        var invalidFields = new (string Field, object Value, string Diagnostic)[]
        {
            ("map_seed", 0, "map_seed must be >= 1"),
            ("map_seed", "1", "map_seed must be an int"),
            ("world_step", -1, "world_step must be >= 0"),
            ("world_step", 0.5, "world_step must be an int"),
            ("next_equipment_instance_serial", 0, "next_equipment_instance_serial must be >= 1"),
            ("next_equipment_instance_serial", "1", "next_equipment_instance_serial must be an int"),
            ("active_submap_id", 1, "active_submap_id must be a String"),
            ("world_npcs", "none", "world_npcs must be an Array"),
            ("player_start_settlement_name", 99, "player_start_settlement_name must be a String"),
            ("fog_states", true, "fog_states must be a Dictionary"),
            ("unique_equipment_pool", "empty", "unique_equipment_pool: expected Dictionary"),
        };
        foreach (var (field, value, diagnostic) in invalidFields)
        {
            Dictionary<string, object> world = WorldRuntimeData.Empty().BuildSaveSnapshotPlain();
            world[field] = value;
            AssertRejected(world, diagnostic);
        }

        Dictionary<string, object> minimal = WorldRuntimeData.Empty().BuildSaveSnapshotPlain();
        AssertAccepted(minimal);
        minimal["unexpected_record"] = 1;
        AssertRejected(minimal, "fields must match current schema");
    }

    private void TestResourceNode()
    {
        WorldMapResourceNodeData mine = WorldMapResourceNodeData.Create(
            "mine_at_pass",
            WorldMapResourceNodeData.KindMine,
            MineCoord
        );
        var world = WorldRuntimeData.Empty().BuildSaveSnapshotPlain();
        var nodes = new List<object>();
        world["resource_nodes"] = nodes;

        var exhausted = mine.BuildSaveSnapshotPlain();
        exhausted["remaining_charges"] = 0;
        nodes.Add(exhausted);
        Dictionary<string, object> decoded = AssertAccepted(world);
        if (decoded != null)
        {
            var record = (Dictionary<string, object>)((List<object>)decoded["resource_nodes"])[0];
            _test.Eq(record["world_coord"], MineCoord, "A depleted mine preserves its map coordinate.");
            _test.Eq(Convert.ToInt32(record["remaining_charges"]), 0, "Depleted nodes retain zero charges.");
        }

        var invalidFields = new (string Field, object Value, string Diagnostic)[]
        {
            ("node_id", 1, "node_id must be a String"),
            ("node_kind", "unknown_node", "node_kind is unknown"),
            ("world_coord", "3,4", "world_coord must be a native Vector2i"),
            ("yield_item_id", WorldMapResourceNodeData.YieldTravelRation, "yield_item_id does not match node_kind"),
            ("max_charges", "2", "max_charges must be a positive int"),
            ("max_charges", 0, "max_charges must be a positive int"),
            ("remaining_charges", 0.5, "remaining_charges must be between 0 and max_charges"),
            ("remaining_charges", -1, "remaining_charges must be between 0 and max_charges"),
            ("remaining_charges", mine.MaxCharges + 1, "remaining_charges must be between 0 and max_charges"),
        };
        foreach (var (field, value, diagnostic) in invalidFields)
        {
            var record = mine.BuildSaveSnapshotPlain();
            record[field] = value;
            nodes[0] = record;
            AssertRejected(world, $"resource_nodes[0]: {diagnostic}");
        }

        Dictionary<string, object> missingField = mine.BuildSaveSnapshotPlain();
        missingField.Remove("yield_item_id");
        nodes[0] = missingField;
        AssertRejected(world, "resource_nodes[0]: fields must exactly match current schema");
        nodes[0] = "mine_at_pass";
        AssertRejected(world, "resource_nodes[0]: expected Dictionary");
    }

    private void TestReturnStack()
    {
        var world = WorldRuntimeData.Empty().BuildSaveSnapshotPlain();
        var returnPoint = new WorldMapSubmapReturnStackEntry("overworld", new Vector2I(6, 2));
        Dictionary<string, object> point = returnPoint.BuildSaveSnapshotPlain();
        var stack = new List<object> { point };
        world["submap_return_stack"] = stack;
        Dictionary<string, object> decoded = AssertAccepted(world);
        if (decoded != null)
        {
            var saved = (Dictionary<string, object>)((List<object>)decoded["submap_return_stack"])[0];
            _test.Eq(saved["map_id"], returnPoint.MapId, "A return point preserves the originating map.");
            _test.Eq(saved["coord"], returnPoint.Coord, "A return point preserves the originating cell.");
        }

        point["coord"] = new Vector2(6, 2);
        AssertRejected(world, "submap_return_stack[0]: coord must be a native Vector2i");
        point["map_id"] = 7;
        AssertRejected(world, "submap_return_stack[0]: map_id must be a String");
        point.Remove("coord");
        AssertRejected(world, "submap_return_stack[0]: fields must exactly match current schema");
        stack[0] = "overworld";
        AssertRejected(world, "submap_return_stack[0]: expected Dictionary");
    }

    private void TestMountedSubmaps()
    {
        Dictionary<string, object> world = WorldRuntimeData.Empty().BuildSaveSnapshotPlain();
        var cave = new Dictionary<string, object>
        {
            ["submap_id"] = "cave",
            ["display_name"] = "Cave",
            ["world_generation_id"] = "test",
            ["return_hint_text"] = "Return",
            ["is_generated"] = false,
            ["player_coord"] = new Vector2I(-1, -1),
            ["world_data"] = new Dictionary<string, object>(),
        };
        var submaps = new Dictionary<string, object> { ["cave"] = cave };
        world["mounted_submaps"] = submaps;
        AssertAccepted(world);

        var caveWorld = WorldRuntimeData.Empty().BuildSaveSnapshotPlain();
        cave["world_data"] = caveWorld;
        AssertRejected(world, "ungenerated submap requires empty world_data");

        cave["is_generated"] = true;
        cave["player_coord"] = new Vector2I(7, 8);
        Dictionary<string, object> decoded = AssertAccepted(world);
        if (decoded != null)
        {
            var mounted = (Dictionary<string, object>)decoded["mounted_submaps"];
            var restoredCave = (Dictionary<string, object>)mounted["cave"];
            _test.Eq(restoredCave["player_coord"], new Vector2I(7, 8), "A generated submap retains its player position.");
        }

        caveWorld["world_step"] = -1;
        AssertRejected(world, "world_step must be >= 0");
        cave["world_data"] = new Dictionary<string, object>();
        AssertRejected(world, "generated submap requires complete world_data");
        cave["world_data"] = "cave data";
        AssertRejected(world, "expected Dictionary");
        cave["player_coord"] = Vector2.Zero;
        AssertRejected(world, "player_coord must be a native Vector2i");
        cave["is_generated"] = 1;
        AssertRejected(world, "is_generated must be a bool");
        cave["world_generation_id"] = 1;
        AssertRejected(world, "world_generation_id must be a String");
        cave["submap_id"] = "";
        AssertRejected(world, "submap_id is required");
        cave.Remove("return_hint_text");
        AssertRejected(world, "fields must exactly match current schema");
        submaps["cave"] = "cave";
        AssertRejected(world, "mounted_submaps[cave]: expected Dictionary");
    }

    private void TestSettlementShopState()
    {
        const string shopId = "pass_supplies";
        const long seed = 8_764_218_901L;
        var stock = SettlementShopStockEntryData.Create("travel_ration", 3, 7);
        var shop = SettlementShopStateData.Create(shopId, new[] { stock }, seed, 15);
        var settlement = WorldMapSettlementStateData.Create(
            true,
            -2,
            new[] { "supply_shortage" },
            new Dictionary<string, int> { ["rest"] = 19 },
            new Dictionary<string, SettlementShopStateData> { [shopId] = shop }
        );

        var state = settlement.BuildSnapshotPlain();
        var record = new Dictionary<string, object>
        {
            ["entity_id"] = "pass",
            ["template_id"] = "village",
            ["settlement_id"] = "pass",
            ["display_name"] = "Mountain Pass",
            ["tier"] = 0,
            ["tier_name"] = "Village",
            ["faction_id"] = "locals",
            ["country_id"] = "mountains",
            ["origin"] = new Vector2I(5, 2),
            ["footprint_size"] = Vector2I.One,
            ["facilities"] = new List<object>(),
            ["service_npcs"] = new List<object>(),
            ["available_services"] = new List<object>(),
            ["is_player_start"] = false,
            ["settlement_state"] = state,
        };
        Dictionary<string, object> world = WorldRuntimeData.Empty().BuildSaveSnapshotPlain();
        world["settlements"] = new List<object> { record };
        Dictionary<string, object> decoded = AssertAccepted(world);
        if (decoded != null)
        {
            var decodedRecord =
                (Dictionary<string, object>)((List<object>)decoded["settlements"])[0];
            var restoredState = WorldMapSettlementStateData.FromPlain(
                (Dictionary<string, object>)decodedRecord["settlement_state"]);
            _test.True(restoredState?.Visited == true, "A saved settlement remains visited.");
            if (restoredState != null)
            {
                _test.Eq(restoredState.Reputation, -2, "Negative reputation survives loading.");
                _test.Eq(restoredState.Cooldowns["rest"], 19, "A service cooldown survives loading.");
                _test.Eq(restoredState.ActiveConditions[0], "supply_shortage", "A condition survives loading.");
                SettlementShopStateData restoredShop = restoredState.GetShopState(shopId);
                _test.Eq(restoredShop.Seed, seed, "A shop seed preserves all 64 bits.");
                _test.Eq(restoredShop.LastRefreshStep, 15, "A shop retains its refresh step.");
                _test.Eq(restoredShop.CurrentInventory[0].Quantity, 3, "A shop retains remaining stock.");
                _test.Eq(restoredShop.CurrentInventory[0].UnitPrice, 7, "A shop retains its unit price.");
            }
        }

        var shopStates = (Dictionary<string, object>)state["shop_states"];
        var shopPayload = (Dictionary<string, object>)shopStates[shopId];
        var inventory = (List<object>)shopPayload["current_inventory"];
        var stockPayload = (Dictionary<string, object>)inventory[0];

        AssertMalformedFields(world, record,
            ("tier", -1, "tier must be a non-negative int"),
            ("tier", "0", "tier must be a non-negative int"),
            ("origin", Vector2.Zero, "origin must be a native Vector2i"),
            ("facilities", "none", "facilities must be an Array"),
            ("is_player_start", 0, "is_player_start must be a bool"),
            ("settlement_state", "empty", "settlement_state must be a Dictionary"));
        AssertMalformedFields(world, state,
            ("visited", 1, "visited must be a bool"),
            ("reputation", 1.5, "reputation must be an int"),
            ("active_conditions", new List<object> { "" }, "active_conditions entries must be non-empty Strings"),
            ("active_conditions", new List<object> { 3 }, "active_conditions entries must be non-empty Strings"),
            ("cooldowns", new Dictionary<string, object> { ["rest"] = -1 }, "non-negative ints"),
            ("cooldowns", new Dictionary<string, object> { ["rest"] = "2" }, "non-negative ints"),
            ("cooldowns", new Dictionary<string, object> { ["rest"] = 2, [" rest"] = 3 }, "duplicate canonical keys"),
            ("shop_states", "closed", "shop_states must be a Dictionary"));
        AssertMalformedFields(world, shopPayload,
            ("shop_id", "other_shop", "shop_id must match its shop_states key"),
            ("shop_id", "", "shop_id must be a non-empty String"),
            ("current_inventory", "empty", "current_inventory must be an Array"),
            ("current_inventory", new List<object> { stockPayload, stockPayload }, "duplicate item_id 'travel_ration'"),
            ("current_inventory", new List<object> { "travel_ration" }, "current_inventory[0] must be a Dictionary"),
            ("seed", 2.5, "seed must be an int"),
            ("last_refresh_step", -1, "last_refresh_step must be a non-negative int"),
            ("last_refresh_step", "15", "last_refresh_step must be a non-negative int"));
        AssertMalformedFields(world, stockPayload,
            ("item_id", "", "item_id must be a non-empty String"),
            ("quantity", 0, "quantity must be a positive int"),
            ("quantity", "3", "quantity must be a positive int"),
            ("unit_price", -1, "unit_price must be a positive int"),
            ("unit_price", 1.5, "unit_price must be a positive int"),
            ("sold_out", 1, "sold_out must be a bool"),
            ("sold_out", true, "sold_out must be false while the entry remains in current_inventory"));
    }

    private void AssertMalformedFields(
        Dictionary<string, object> world,
        Dictionary<string, object> record,
        params (string Field, object Value, string Diagnostic)[] cases
    )
    {
        foreach (var (field, value, diagnostic) in cases)
        {
            object original = record[field];
            record[field] = value;
            AssertRejected(world, diagnostic);
            record[field] = original;
        }
    }
    private Dictionary<string, object> AssertAccepted(Dictionary<string, object> world)
    {
        bool accepted = _serializer.TryNormalizeWorldDataPlain(world, out var decoded, out string reason);
        _test.True(accepted, $"Current-schema world data should decode: {reason}");
        return accepted ? decoded : null;
    }

    private void AssertRejected(Dictionary<string, object> world, string expectedDiagnostic)
    {
        bool accepted = _serializer.TryNormalizeWorldDataPlain(world, out var decoded, out string reason);
        _test.False(accepted, $"Malformed world data should be rejected: {expectedDiagnostic}");
        _test.True(reason.Contains(expectedDiagnostic, StringComparison.Ordinal), $"Expected '{expectedDiagnostic}', got '{reason}'.");
        _test.Eq(decoded.Count, 0, "Failed decoding must not return partial world data.");
    }
}
