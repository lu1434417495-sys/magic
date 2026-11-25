using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_shop_trade_control_flow_scenario_regression : LifecycleTestSceneTree
{
    private const string HerbId = "healing_herb";
    private const string SwordId = "bronze_sword";
    private const string SupplyShop = "village_basic_supply";
    private const string SupplyService = "service_basic_supply";
    private readonly TestHarness _test = new();
    private GameSession _session;
    private WorldMapSystem _world;
    private E2eWait _wait;

    private GameRuntimeFacade Runtime => _world._runtime;
    private ShopWindow Shop => _world.shop_service_modal;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            await Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .CloseSessionAsync(Root.GetNode<GameSession>("GameSession"));
            string directory = $"user://test_native_shop_trade/{Guid.NewGuid():N}";
            _session = GameSessionTestFactory.CreateForCoordinatorAttachment(
                new GameSessionPersistenceOptions(directory, $"{directory}/index.dat"));
            Root.AddChild(_session);
            _test.Eq((Error)_session.StartNewGame("test"), Error.Ok, "Create the isolated shop test save.");
            string saveId = _session.GetActiveSaveId();
            (StringName keepId, StringName sellId) = SeedTradeAssets();

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);

            var input = new E2eInputDriver(this, _wait);
            string settlementId = await OpenSupplyShop(input);
            int goldAfterPurchase = await TradeWithAffordabilityChangeAndRetry(input, settlementId, keepId, sellId);
            int stockAfterPurchase = HerbStock(settlementId).Quantity;
            await input.ClickAsync(Shop.close_button);
            _test.True(!Shop.Visible && _world.settlement_window.Visible,
                "Closing the shop restores the settlement services window.");

            await ReleaseWorld();
            _test.Eq((Error)_session.LoadSave(saveId), Error.Ok, "Reload the committed trade save.");
            PartyState reloaded = _session.GetPartyState();
            _test.Eq(reloaded.GetGold(), goldAfterPurchase, "The reload keeps the total from the sale and purchase.");
            _test.True(Holds(reloaded, keepId) && !Holds(reloaded, sellId), "The reload preserves the unsold instance identity.");
            _test.Eq(reloaded.warehouse_state.GetNonEmptyStacksTyped().Single(stack => stack.item_id == HerbId).quantity,
                1, "Exactly one purchased herb survives reload.");

            _world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/main/world_map.tscn")
                .Instantiate<WorldMapSystem>();
            Root.AddChild(_world);
            await _wait.FramesAsync(2);
            _test.Eq(await OpenSupplyShop(input), settlementId, "Reopen the same generated merchant after reload.");
            _test.Eq(HerbStock(settlementId).Quantity, stockAfterPurchase, "Merchant stock reloads after exactly one sale to the party.");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected native shop trade failure: {exception}");
        }
        finally
        {
            if (_session != null)
                _session.fail_payload_write = false;
            await ReleaseWorld();
            if (_session != null && !_session.IsClosed)
                _test.Eq((Error)_session.ClearPersistedGame(), Error.Ok, "Remove the isolated shop test save.");
            RequestTestExit(_test.Finish("Shop trade control flow scenario regression"));
        }
    }

    private (StringName KeepId, StringName SellId) SeedTradeAssets()
    {
        PartyState party = _session.GetPartyState();
        party.warehouse_state = new WarehouseState();
        party.SetGold(_session.GetItemDefsTyped()[HerbId].BuyPrice - 1);
        StringName keepId = _session.AllocateEquipmentInstanceId();
        StringName sellId = _session.AllocateEquipmentInstanceId();
        party.warehouse_state.AddEquipmentInstance(EquipmentInstanceState.CreateInstance(SwordId, keepId));
        party.warehouse_state.AddEquipmentInstance(EquipmentInstanceState.CreateInstance(SwordId, sellId));
        _test.Eq((Error)_session.SetPartyState(party), Error.Ok,
            "Store two same-item instances and one gold less than the authored herb price.");
        return (keepId, sellId);
    }

    private async Task<string> OpenSupplyShop(E2eInputDriver input)
    {
        var provider = Runtime.GetActiveWorldRuntimeData().Settlements
            .OrderBy(settlement => (settlement.Origin - Runtime.GetPlayerCoord()).LengthSquared())
            .Select(settlement => (Settlement: settlement, Overview: Runtime.GetSettlementOverviewWindowData(settlement.SettlementId)))
            .First(candidate => candidate.Overview?.Services.Any(service => service.InteractionScriptId == SupplyService && service.IsEnabled) == true);
        int serviceIndex = provider.Overview.Services.Select((service, index) => (service, index))
            .Single(row => row.service.InteractionScriptId == SupplyService && row.service.IsEnabled).index;

        Runtime.SetPlayerCoord(provider.Settlement.Origin);
        _test.Eq((Error)Runtime.PersistPlayerCoord(), Error.Ok, "Persist arrival at the generated merchant.");
        string faction = Runtime.GetPlayerFactionId();
        _world._runtime_proxy.GetFogSystem().RebuildVisibilityForFaction(faction,
            new[] { new VisionSourceData("native_shop_customer", provider.Settlement.Origin, 4, faction) });
        RuntimeCommandResult opened = _world._runtime_proxy.CommandOpenSettlement(provider.Settlement.Origin);
        if (!opened.Ok)
            throw new InvalidOperationException($"Open the generated settlement: {opened.Message}");
        await _wait.FramesAsync(2);

        VBoxContainer services = _world.settlement_window.services_container;
        var button = services.GetChild<Button>(serviceIndex);
        ((ScrollContainer)services.GetParent()).EnsureControlVisible(button);
        await _wait.NextFrameAsync();
        await input.ClickAsync(button);
        if (!Shop.Visible || !Shop.IsShopGridMode)
            throw new InvalidOperationException($"The supply service did not open the shop. "
                + $"Button={button.Text}, modal={Runtime.GetActiveModalKind()}, status={Runtime.GetStatusText()}");
        _test.Eq(Runtime.GetShopWindowDataTyped().SettlementId.ToString(), provider.Settlement.SettlementId,
            "The button opens the merchant for this settlement.");
        return provider.Settlement.SettlementId;
    }

    private async Task<int> TradeWithAffordabilityChangeAndRetry(E2eInputDriver input, string settlementId,
        StringName keepId, StringName sellId)
    {
        SettlementShopStockEntryData before = HerbStock(settlementId);
        int startingGold = Runtime.GetPartyState().GetGold();
        _test.Eq(startingGold, before.UnitPrice - 1, "The initial balance cannot purchase the herb.");
        await input.ClickAsync(Shop.shop_filter_other_button);
        await SelectTrade(input, SettlementShopActionKind.Buy, HerbId, "");
        _test.True(Shop.confirm_button.Disabled && Shop.shop_selected_status_label.Text.Contains("金币不足", StringComparison.Ordinal),
            "Selecting the unaffordable stock shows the reason and disables confirmation.");

        await input.ClickAsync(Shop.shop_filter_equipment_button);
        SettlementServiceWindowEntryData sword = await SelectTrade(input, SettlementShopActionKind.Sell, SwordId, sellId);
        _test.True(!Shop.confirm_button.Disabled && sword.ShopItemFacts.HasEquipmentInstance,
            "The matching instance is sellable in the filtered warehouse pane.");
        await input.ClickAsync(Shop.confirm_button);
        PartyState afterSale = Runtime.GetPartyState();
        int goldAfterSale = startingGold + sword.ShopItemFacts.UnitPrice;
        _test.Eq(afterSale.GetGold(), goldAfterSale, "The selected sword pays its quoted sale price.");
        _test.True(Holds(afterSale, keepId) && !Holds(afterSale, sellId),
            "Selling a filtered row removes only the selected instance.");

        await input.ClickAsync(Shop.shop_filter_other_button);
        await SelectTrade(input, SettlementShopActionKind.Buy, HerbId, "");
        _test.False(Shop.confirm_button.Disabled, "The same stock becomes purchasable after the sale.");
        _session.fail_payload_write = true;
        try
        {
            await input.ClickAsync(Shop.confirm_button);
            _test.True(Runtime.GetStatusText().Contains("已回滚", StringComparison.Ordinal),
                "Clicking the buy button reaches the failed-save transaction.");
            _test.True(Shop.Visible && Runtime.GetActiveModalKind() == RuntimeModalKind.Shop,
                "A failed save reopens the active merchant window for retry.");
            _test.Eq(Runtime.GetPartyState().GetGold(), goldAfterSale, "A rejected buy leaves gold intact.");
            _test.Eq(HerbStock(settlementId).Quantity, before.Quantity, "A rejected buy leaves stock intact.");
            _test.Eq(Runtime.GetPartyWarehouseService().CountItem(HerbId), 0, "A rejected buy awards no item.");
        }
        finally
        {
            _session.fail_payload_write = false;
        }

        await input.ClickAsync(Shop.shop_filter_other_button);
        await SelectTrade(input, SettlementShopActionKind.Buy, HerbId, "");
        await input.ClickAsync(Shop.confirm_button);
        int goldAfterPurchase = goldAfterSale - before.UnitPrice;
        _test.Eq(Runtime.GetPartyState().GetGold(), goldAfterPurchase, "The successful retry charges the exact quote.");
        _test.Eq(HerbStock(settlementId).Quantity, before.Quantity - 1, "Only the committed buy removes stock.");
        _test.Eq(Runtime.GetPartyWarehouseService().CountItem(HerbId), 1, "Only the committed buy adds one herb.");
        return goldAfterPurchase;
    }

    private async Task<SettlementServiceWindowEntryData> SelectTrade(E2eInputDriver input, SettlementShopActionKind kind,
        StringName itemId, StringName instanceId)
    {
        var row = Runtime.GetShopWindowDataTyped().Entries.Select((entry, index) => (entry, index))
            .Single(candidate => candidate.entry.Selection is SettlementShopSelectionData trade
                && trade.ActionKind == kind && trade.ItemId == itemId && trade.InstanceId == instanceId);
        ItemSlotTile tile = Shop.GetShopSlotTileForEntry(row.index)
            ?? throw new InvalidOperationException($"The filtered shop is missing {kind} tile {itemId}:{instanceId}.");
        ScrollContainer pane = kind == SettlementShopActionKind.Buy ? Shop.shop_buy_scroll : Shop.shop_sell_scroll;
        await _wait.NextFrameAsync();
        pane.EnsureControlVisible(tile);
        await _wait.NextFrameAsync();
        await input.ClickAsync(tile);
        _test.Eq(Shop.SelectedEntryIndex, row.index, "The native tile resolves the original typed trade row.");
        _test.True(Shop.shop_selected_name_label.Text.Contains(row.entry.DisplayName, StringComparison.Ordinal),
            "The selected-item panel displays the same trade item.");
        return row.entry;
    }

    private SettlementShopStockEntryData HerbStock(string settlementId) => Runtime.GetSettlementStateData(settlementId)
        .GetShopState(SupplyShop).CurrentInventory.Single(entry => entry.ItemId == HerbId);

    private static bool Holds(PartyState party, StringName instanceId) =>
        party.warehouse_state.GetNonEmptyEquipmentInstancesTyped().Any(instance => instance.instance_id == instanceId);

    private async Task ReleaseWorld()
    {
        if (_world == null)
            return;
        _world.QueueFree();
        _world = null;
        await _wait.FramesAsync(2);
    }
}
