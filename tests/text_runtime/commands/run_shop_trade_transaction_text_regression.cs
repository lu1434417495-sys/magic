using System;
using System.Linq;
using Godot;

public partial class run_shop_trade_transaction_text_regression : LifecycleTestSceneTree
{
    private const string HerbId = "healing_herb";
    private const string SwordId = "bronze_sword";
    private const string ShopId = "village_basic_supply";

    private readonly record struct TradeState(int Gold, int Stock, int Herbs, int Swords);

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var runner = new GameTextCommandRunner();
        try
        {
            runner.initialize();
            TestTradeRejectsWithoutMutatingAndPersistsAnInstanceSale(runner);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected shop transaction failure: {exception}");
        }
        finally
        {
            runner.Dispose(true);
            RequestTestExit(_test.Finish("Shop trade text transaction regression"));
        }
    }

    private void TestTradeRejectsWithoutMutatingAndPersistsAnInstanceSale(GameTextCommandRunner runner)
    {
        RunOk(runner, "game new test");
        GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
        int startingGold = runtime.GetPartyState().GetGold();
        Reject(runner, $"shop buy {HerbId}");
        _test.Eq(runtime.GetPartyState().GetGold(), startingGold, "Closing the shop prevents a purchase charge.");

        RunOk(runner, "warehouse capacity 2");
        RunOk(runner, $"warehouse add {SwordId} 2");
        OpenShop(runner);
        string settlementId = runtime.GetShopWindowDataTyped().SettlementId.ToString();
        TradeState initial = ReadTradeState(runtime, settlementId);
        _test.Eq(initial.Swords, 2, "The two equipment instances should fill the warehouse.");
        _test.True(initial.Stock > 0, "The active supply shop should offer healing herbs.");

        Reject(runner, $"shop buy {HerbId}");
        _test.Eq(ReadTradeState(runtime, settlementId), initial, "A full warehouse leaves gold, stock and inventory intact.");
        RunOk(runner, "warehouse capacity 3");
        Reject(runner, $"shop sell {SwordId}");
        Reject(runner, $"shop sell {SwordId} instance_id=stale_instance");
        _test.Eq(ReadTradeState(runtime, settlementId), initial, "An ambiguous or stale equipment sale leaves the shop transaction unchanged.");

        int unitPrice = FindHerbStock(runtime, settlementId).UnitPrice;
        GameSession session = runner.GetSession().GetGameSessionTyped();
        try
        {
            session.fail_payload_write = true;
            using GameTextCommandResult failed = runner.ExecuteLine($"shop buy {HerbId} 1");
            _test.False(failed.ok, "A failed trade save should be reported as a failure.");
            _test.Eq(failed.code, RuntimeCommandCode.PersistenceFailure, "A rolled-back trade should preserve its typed failure code.");
            _test.Eq(ReadTradeState(runtime, settlementId), initial, "Failed persistence should restore both party assets and merchant stock.");
        }
        finally
        {
            session.fail_payload_write = false;
        }

        RunOk(runner, $"shop buy {HerbId} 1");
        TradeState bought = initial with { Gold = initial.Gold - unitPrice, Stock = initial.Stock - 1, Herbs = initial.Herbs + 1 };
        _test.Eq(ReadTradeState(runtime, settlementId), bought, "Retry purchases exactly one herb and decrements gold and stock once.");

        string[] swordIds = ReadSwordIds(runtime);
        _test.Eq(swordIds.Length, 2, "The buy should preserve both sword instances.");
        RunOk(runner, $"shop sell {SwordId} 1 instance_id={swordIds[0]}");
        int sellPrice = session.GetItemDefsTyped()[new StringName(SwordId)].SellPrice;
        TradeState sold = bought with { Gold = bought.Gold + sellPrice, Swords = 1 };
        _test.Eq(ReadTradeState(runtime, settlementId), sold, "Selling the selected instance pays its configured price.");
        _test.Eq(ReadSwordIds(runtime).Single(), swordIds[1], "The instance that was not selected should remain.");

        RunOk(runner, $"game load {session.GetActiveSaveId()}");
        runtime = runner.GetSession().GetRuntimeFacadeTyped();
        OpenShop(runner);
        _test.Eq(ReadTradeState(runtime, settlementId), sold, "The reload should retain the paid gold, merchandise and merchant stock.");
        _test.Eq(ReadSwordIds(runtime).Single(), swordIds[1], "The remaining instance must keep its identity across reload.");
    }

    private void OpenShop(GameTextCommandRunner runner)
    {
        RunOk(runner, "world open");
        RunOk(runner, "settlement action service:basic_supply");
        RunOk(runner, "expect window == shop");
    }

    private static TradeState ReadTradeState(GameRuntimeFacade runtime, string settlementId)
    {
        PartyWarehouseService warehouse = runtime.GetPartyWarehouseService();
        return new TradeState(
            runtime.GetPartyState().GetGold(),
            FindHerbStock(runtime, settlementId)?.Quantity ?? 0,
            warehouse.CountItem(HerbId),
            warehouse.CountItem(SwordId)
        );
    }

    private static SettlementShopStockEntryData FindHerbStock(GameRuntimeFacade runtime, string settlementId) =>
        runtime.GetSettlementStateData(settlementId)?.GetShopState(ShopId)?.CurrentInventory
            .SingleOrDefault(entry => entry.ItemId == HerbId);

    private static string[] ReadSwordIds(GameRuntimeFacade runtime) =>
        runtime.GetWarehouseWindowDataTyped().Snapshot.Entries
            .Where(entry => entry.ItemId == SwordId && entry.HasEquipmentInstance)
            .Select(entry => entry.InstanceId.ToString())
            .ToArray();

    private void RunOk(GameTextCommandRunner runner, string command)
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.True(result.ok, $"{command}: {result.message}");
    }

    private void Reject(GameTextCommandRunner runner, string command)
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.False(result.ok, $"{command} should be rejected.");
    }
}
