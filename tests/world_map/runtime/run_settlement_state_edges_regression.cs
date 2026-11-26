using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Covers the typed settlement-state persistence boundary itself.  It deliberately
/// stays below world-event, harvesting, visit, and submap orchestration so a corrupt
/// shop/cooldown snapshot cannot become valid through a larger runtime fixture.
/// </summary>
public partial class run_settlement_state_edges_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestTypedCreationAndImmutableUpdates();
            TestPlainSettlementBoundary();
            TestNestedShopAndStockBoundary();
            TestGodotDictionaryBoundary();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected settlement state edge failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Settlement state edges regression"));
        }
    }

    private void TestTypedCreationAndImmutableUpdates()
    {
        SettlementShopStockEntryData stock = SettlementShopStockEntryData.Create(" potion ", 2, 7);
        _test.Eq(stock?.ItemId, "potion", "Stock creation must trim a valid item id.");
        _test.True(SettlementShopStockEntryData.Create(null, 1, 1) == null, "Null item ids must be rejected.");
        _test.True(SettlementShopStockEntryData.Create(" ", 1, 1) == null, "Blank item ids must be rejected.");
        _test.True(SettlementShopStockEntryData.Create("potion", 0, 1) == null, "Zero quantity must be rejected.");
        _test.True(SettlementShopStockEntryData.Create("potion", 1, 0) == null, "Zero unit price must be rejected.");
        _test.True(stock.WithQuantity(0) == null, "A sold-out entry must leave current inventory rather than persist at zero.");

        SettlementShopStateData shop = SettlementShopStateData.Create(" shop ", new[] { stock }, 9, 2);
        _test.Eq(shop?.ShopId, "shop", "Shop creation must trim its id.");
        _test.True(SettlementShopStateData.Create("", Array.Empty<SettlementShopStockEntryData>(), 0, 0) == null,
            "Blank shop ids must be rejected.");
        _test.True(SettlementShopStateData.Create("shop", Array.Empty<SettlementShopStockEntryData>(), 0, -1) == null,
            "Negative refresh steps must be rejected.");
        _test.True(SettlementShopStateData.Create("shop", new[] { stock, stock }, 0, 0) == null,
            "Duplicate inventory item ids must be rejected.");
        _test.True(SettlementShopStateData.Create("shop", new SettlementShopStockEntryData[] { null }, 0, 0) == null,
            "Null inventory entries must be rejected.");

        WorldMapSettlementStateData state = WorldMapSettlementStateData.Create(
            false, -3, new[] { "storm" },
            new Dictionary<string, int> { ["rest"] = 4 },
            new Dictionary<string, SettlementShopStateData> { ["shop"] = shop }
        );
        _test.True(state != null, "Reputation may be negative while the typed state remains valid.");
        WorldMapSettlementStateData visited = state.WithVisited(true);
        _test.False(state.Visited, "WithVisited must not mutate its source state.");
        _test.True(visited.Visited, "WithVisited must update the returned state.");
        _test.True(ReferenceEquals(state.WithShopState(null), state), "A null shop update should preserve the existing state instance.");
        _test.True(visited.GetShopState("") == null && visited.GetShopState("missing") == null,
            "Missing or blank shop lookups must not manufacture state.");

        _test.True(WorldMapSettlementStateData.Create(false, 0, new[] { " " }, null, null) == null,
            "Blank active conditions must be rejected.");
        _test.True(WorldMapSettlementStateData.Create(false, 0, null,
            new Dictionary<string, int> { [""] = 1 }, null) == null, "Blank cooldown keys must be rejected.");
        _test.True(WorldMapSettlementStateData.Create(false, 0, null,
            new Dictionary<string, int> { ["rest"] = -1 }, null) == null, "Negative cooldowns must be rejected.");
        _test.True(WorldMapSettlementStateData.Create(false, 0, null, null,
            new Dictionary<string, SettlementShopStateData> { ["different"] = shop }) == null,
            "A shop state must be stored under its own id.");
    }

    private void TestPlainSettlementBoundary()
    {
        Dictionary<string, object> canonical = BuildCanonical();
        _test.True(WorldMapSettlementStateData.TryFromPlain(canonical, out WorldMapSettlementStateData restored, out string error),
            $"Canonical settlement state must restore. {error}");
        _test.True(restored.Visited && restored.Reputation == 5, "Restored top-level fields must retain their values.");
        _test.Eq(restored.ActiveConditions.Count, 1, "Restored conditions must retain their count.");
        _test.Eq(restored.Cooldowns["rest"], 2, "Restored cooldowns must retain their values.");

        AssertRejected(data => data.Remove("visited"), "Missing top-level fields must be rejected.");
        AssertRejected(data => data["unknown"] = true, "Unknown top-level fields must be rejected.");
        AssertRejected(data => data["visited"] = 1, "Visited must be a bool.");
        AssertRejected(data => data["reputation"] = "5", "Reputation must be an int.");
        AssertRejected(data => data["active_conditions"] = "storm", "Conditions must be a list.");
        AssertRejected(data => data["active_conditions"] = new List<object> { "" }, "Blank condition entries must be rejected.");
        AssertRejected(data => data["active_conditions"] = new List<object> { 1 }, "Non-string condition entries must be rejected.");
        AssertRejected(data => data["cooldowns"] = new List<object>(), "Cooldowns must be a dictionary.");
        AssertRejected(data => data["cooldowns"] = new Dictionary<string, object> { ["rest"] = -1 },
            "Negative cooldowns must be rejected at the plain boundary.");
        AssertRejected(data => data["cooldowns"] = new Dictionary<string, object> { ["rest"] = 1.0 },
            "Floating cooldowns must not coerce to ints.");
        AssertRejected(data => data["shop_states"] = new List<object>(), "Shop states must be a dictionary.");
        AssertRejected(data => data["shop_states"] = new Dictionary<string, object> { ["shop"] = "bad" },
            "A shop state entry must be a dictionary.");
    }

    private void TestNestedShopAndStockBoundary()
    {
        AssertRejected(data => Shop(data).Remove("shop_id"), "Missing shop fields must be rejected.");
        AssertRejected(data => Shop(data)["shop_id"] = "other", "Shop ids must match their map keys.");
        AssertRejected(data => Shop(data)["shop_id"] = " ", "Blank shop ids must be rejected.");
        AssertRejected(data => Shop(data)["current_inventory"] = new Dictionary<string, object>(),
            "Shop inventory must be an array.");
        AssertRejected(data => Shop(data)["current_inventory"] = new List<object> { "bad" },
            "Shop inventory entries must be dictionaries.");
        AssertRejected(data => Shop(data)["seed"] = "9", "Shop seeds must be ints.");
        AssertRejected(data => Shop(data)["last_refresh_step"] = -1, "Negative shop refresh steps must be rejected.");
        AssertRejected(data => Stock(data).Remove("item_id"), "Missing stock fields must be rejected.");
        AssertRejected(data => Stock(data)["item_id"] = " ", "Blank stock item ids must be rejected.");
        AssertRejected(data => Stock(data)["quantity"] = 0, "Zero stock quantity must be rejected.");
        AssertRejected(data => Stock(data)["quantity"] = 1L << 40, "Out-of-range stock quantity must be rejected.");
        AssertRejected(data => Stock(data)["unit_price"] = 0, "Zero stock price must be rejected.");
        AssertRejected(data => Stock(data)["sold_out"] = true,
            "Sold-out stock must be removed instead of retained in current inventory.");
        AssertRejected(data => Stock(data)["sold_out"] = 0, "Stock sold_out must be a bool.");
        AssertRejected(data => ((List<object>)Shop(data)["current_inventory"]).Add(StockSnapshot("potion", 1, 3)),
            "Duplicate stock item ids must be rejected.");
    }

    private void TestGodotDictionaryBoundary()
    {
        using GodotProjectionLease<Godot.Collections.Dictionary> validLease =
            RuntimePlainPayload.ProjectDictionaryLease(
                BuildCanonical(), "settlement-state", LifetimeDomain.Request, "settlement-state");
        Godot.Collections.Dictionary valid = validLease.Value;
        _test.True(WorldMapSettlementStateData.TryFromDictionary(valid, out WorldMapSettlementStateData parsed, out string error),
            $"Projected canonical state must restore. {error}");
        _test.Eq(parsed.GetShopState("shop")?.CurrentInventory[0].Quantity, 2,
            "Godot boundary must retain nested stock quantity.");

        using Godot.Collections.Dictionary malformed = new();
        malformed["visited"] = true;
        _test.False(WorldMapSettlementStateData.TryFromDictionary(malformed, out _, out _),
            "Incomplete Godot payloads must not become typed settlement state.");
    }

    private void AssertRejected(Action<Dictionary<string, object>> mutate, string message)
    {
        Dictionary<string, object> candidate = BuildCanonical();
        mutate(candidate);
        _test.False(WorldMapSettlementStateData.TryFromPlain(candidate, out _, out _), message);
    }

    private static Dictionary<string, object> BuildCanonical() => new(StringComparer.Ordinal)
    {
        ["visited"] = true,
        ["reputation"] = 5,
        ["active_conditions"] = new List<object> { "storm" },
        ["cooldowns"] = new Dictionary<string, object>(StringComparer.Ordinal) { ["rest"] = 2 },
        ["shop_states"] = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["shop"] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["shop_id"] = "shop",
                ["current_inventory"] = new List<object> { StockSnapshot("potion", 2, 3) },
                ["seed"] = 9L,
                ["last_refresh_step"] = 2,
            },
        },
    };

    private static Dictionary<string, object> Shop(Dictionary<string, object> state) =>
        (Dictionary<string, object>)((Dictionary<string, object>)state["shop_states"])["shop"];

    private static Dictionary<string, object> Stock(Dictionary<string, object> state) =>
        (Dictionary<string, object>)((List<object>)Shop(state)["current_inventory"])[0];

    private static Dictionary<string, object> StockSnapshot(string itemId, int quantity, int price) =>
        new(StringComparer.Ordinal)
        {
            ["item_id"] = itemId,
            ["quantity"] = quantity,
            ["unit_price"] = price,
            ["sold_out"] = false,
        };
}
