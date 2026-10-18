using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_high_tier_set_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempName = "high-tier-set-acquisition";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            var options = GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(TempName, out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(_ => "archer_aimed_shot");
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "Fresh low-level world should initialize the expanded random pool.");
            PartyState party = session.GetPartyState();
            party.gold = 1000000;
            foreach (PartyMemberState member in party.GetMemberStates())
                member.progression.unit_base_attributes.custom_stats[PartyWarehouseService.StorageSpaceAttributeId] = 100;
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            WorldUniqueEquipmentPoolState pool = runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool;
            StringName[] uniqueItems = content.GearSets["dragon_scale_set"].MemberItemIds
                .Concat(new StringName[] { "armor_death_reaper_body" }).ToArray();
            StringName[] ordinaryItems = content.GearSets["blood_knight_set"].MemberItemIds
                .Concat(content.GearSets["death_reaper_set"].MemberItemIds.Where(id => id != "armor_death_reaper_body")).ToArray();
            _test.Eq(uniqueItems.Length, 5, "Four Dragon pieces and the Death robe retain world uniqueness.");
            _test.Eq(ordinaryItems.Length, 13, "Six Blood pieces and seven Death pieces remain ordinary equipment.");
            foreach (StringName itemId in uniqueItems)
                _test.Eq(pool.SnapshotInstances().Count(instance => instance.item_id == itemId), 1, $"{itemId}: seeded once without a level gate.");
            foreach (StringName itemId in ordinaryItems)
                _test.False(pool.SnapshotInstances().Any(instance => instance.item_id == itemId), $"{itemId}: must not enter the unique pool.");

            var acquiredIds = new Dictionary<StringName, StringName>();
            foreach (StringName itemId in uniqueItems)
            {
                EquipmentInstanceState[] reserve = pool.SnapshotInstances().ToArray();
                int ordinal = Array.FindIndex(reserve, instance => instance.item_id == itemId);
                StringName instanceId = reserve[ordinal].instance_id;
                runtime.SetUniqueEquipmentDropRollRangeForTesting((min, max) => min == 1 && max == 100 ? 1 : ordinal);
                // Start from an ordinary equipment drop. Only the existing random unique
                // selection replaces it; no explicit Dragon/Death drop request is used.
                var commit = BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime,
                    EquipmentDrop("bronze_sword"), out RuntimeCommandResult settlement);
                _test.True(commit.Ok && settlement?.Ok == true, $"{itemId}: random loot settlement succeeds.");
                _test.True(party.warehouse_state.GetNonEmptyEquipmentInstancesTyped()
                    .Any(instance => instance.instance_id == instanceId && instance.item_id == itemId),
                    $"{itemId}: random acquisition transfers the original instance.");
                acquiredIds.Add(itemId, instanceId);
                var duplicate = BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime, EquipmentDrop(itemId), out _);
                _test.True(duplicate.Ok, "Unavailable unique request fails closed without breaking settlement.");
                _test.Eq(duplicate.CommittedItemCount, 0, $"{itemId}: an acquired unique cannot be minted again.");
            }

            // A partially unique set must not turn its ordinary members into unavailable
            // unique drops merely because the set is registered for the robe.
            runtime.SetUniqueEquipmentDropRollRangeForTesting((min, max) => max);
            var ordinaryDrop = BattleLootSettlementTestSteps.StageAndConfirmDefault(runtime,
                EquipmentDrop("armor_death_reaper_head"), out _);
            _test.True(ordinaryDrop.Ok && ordinaryDrop.CommittedItemCount == 1, "The Death hood still uses ordinary equipment minting.");
            TestOrdinaryShopEntries(content, runtime, party, ordinaryItems);

            string saveId = session.GetActiveSaveId();
            _test.Eq((Error)session.CommitRuntimeState("high_tier_random_set_acquisition"), Error.Ok, "Acquisitions commit to the isolated save.");
            runtime.Dispose();
            runtime = null;
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "Acquisition save reload succeeds.");
            using GodotProjectionLease<Godot.Collections.Dictionary> worldLease = session.GetWorldDataLease();
            WorldUniqueEquipmentPoolState loadedPool = WorldRuntimeData.FromDictionary(worldLease.Value).UniqueEquipmentPool;
            foreach (var acquired in acquiredIds)
            {
                _test.True(session.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped()
                    .Any(instance => instance.item_id == acquired.Key && instance.instance_id == acquired.Value),
                    $"{acquired.Key}: identity persists after reload.");
                _test.False(loadedPool.SnapshotInstances().Any(instance => instance.item_id == acquired.Key),
                    $"{acquired.Key}: reload does not refill an acquired unique.");
            }
            foreach (StringName itemId in ordinaryItems)
                _test.True(session.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped().Any(instance => instance.item_id == itemId),
                    $"{itemId}: shop acquisition survives save/load.");
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() => { if (session?.HasActiveWorld() == true) session.UnloadActiveWorld(); });
            Cleanup(() => session?.Dispose());
            Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(TempName, ownedDirectory));
            RequestTestExit(_test.Finish("High-tier set acquisition regression"));
        }

        void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception exception) { _test.Fail($"Acquisition fixture cleanup failed: {exception}"); }
        }
    }

    private void TestOrdinaryShopEntries(ContentSnapshot content, GameRuntimeFacade runtime, PartyState party,
        IReadOnlyList<StringName> itemIds)
    {
        foreach (string interactionId in new[] { "service_city_market", "service_grand_auction" })
        {
            SettlementShopDefinition production = content.GameplayConfiguration.SettlementShopsByInteractionId[interactionId];
            foreach (StringName itemId in itemIds)
            {
                SettlementShopItemDefinition entry = production.RandomPool.SingleOrDefault(candidate => candidate.ItemId == itemId);
                _test.True(entry != null && entry.Weight > 0, $"{interactionId}: {itemId} has a positive random selection weight.");
                if (entry == null) continue;
                _test.False(production.GuaranteedItems.Any(candidate => candidate.ItemId == itemId), "Set items remain random stock.");
                // Isolate one authored random candidate to make selection deterministic;
                // production quantity/price, stock generation and purchase are retained.
                var focused = new SettlementShopDefinition(production.InteractionScriptId, production.ShopId, production.Title,
                    production.RefreshIntervalSteps, Array.Empty<SettlementShopItemDefinition>(), new[] { entry }, 1, 0,
                    production.DefaultPriceBasisPoints);
                using var shop = new SettlementShopService(new Dictionary<StringName, SettlementShopDefinition> { [interactionId] = focused });
                var state = WorldMapSettlementStateData.Create(true, 0, Array.Empty<string>(), new Dictionary<string, int>(),
                    new Dictionary<string, SettlementShopStateData>());
                using var record = new Godot.Collections.Dictionary { ["settlement_id"] = "acquisition_shop", ["display_name"] = "装备商店" };
                var stock = shop.BuildWindowDataTyped(interactionId, record, state, 0, "", content.Items,
                    runtime.GetPartyWarehouseService(), party.GetGold(), content.Traits);
                var purchase = shop.BuyTyped(interactionId, stock.UpdatedSettlementState, 0, content.Items,
                    runtime.GetPartyWarehouseService(), party, itemId, 1);
                _test.True(purchase.Success, $"{interactionId}: {itemId} can be purchased from generated stock: {purchase.Message}");
                _test.True(party.warehouse_state.GetNonEmptyEquipmentInstancesTyped().Any(instance => instance.item_id == itemId),
                    $"{itemId}: a real instance reaches the shared warehouse.");
            }
        }
    }

    private static BattleResolutionResult EquipmentDrop(StringName itemId)
    {
        BattleResolutionResult result = BattleObjectiveTestFactory.CreateEliminationResolution("player");
        result.SetLootEntries(new[] { BattleLootEntry.CreateRandomEquipment(BattleLootSourceKind.EnemyUnit,
            "set_acquisition_enemy", "套装获取测试", "set_acquisition_drop", itemId, 1, 0) });
        return result;
    }
}
