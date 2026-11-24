using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_world_unique_pool_p0_fixes_regression : LifecycleTestSceneTree
{
    private const string TempNamePrefix = "world-unique-p0-fixes";
    private static readonly StringName HuntSetId = "wind_whisperer_set";
    private static readonly StringName PhoenixSetId = "phoenix_rebirth_set";
    private static readonly StringName DragonScaleSetId = "dragon_scale_set";
    private static readonly StringName DeathReaperSetId = "death_reaper_set";
    private static readonly StringName DeathReaperBodyId = "armor_death_reaper_body";
    private static readonly StringName BloodKnightSetId = "blood_knight_set";

    private static readonly StringName[] EarlyTenPieceSetIds =
    {
        "phoenix_rebirth_set",
        "dawn_paladin_set",
        "silvermoon_ranger_set",
        "iron_bulwark_set",
        "storm_walker_set",
        "frost_warden_set",
        "vipers_kiss_set",
        "shadow_assassin_set",
        "flame_mage_set",
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        RunCase("P0-1 hunt-set buyback and refresh retention", TestP0_1_HuntSetBuybackAndRefreshRetention);
        RunCase("P0-2 shop rates, rank gates, and affinity weighting", TestP0_2_ShopRatesRankGatesAndAffinityWeighting);
        RunCase("P0-3 content-derived registration and validation", TestP0_3_ContentDerivedRegistrationAndValidation);
        RequestTestExit(_test.Finish("World unique equipment pool P0 fixes regression"));
    }

    private void RunCase(string name, Action test)
    {
        try
        {
            test?.Invoke();
        }
        catch (Exception exception)
        {
            _test.Fail($"{name} threw {exception.GetType().Name}: {exception.Message}\n{exception.StackTrace}");
        }
    }

    private void TestP0_1_HuntSetBuybackAndRefreshRetention()
    {
        const string tempName = TempNamePrefix + "-p0-1";
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            GameSessionPersistenceOptions options =
                GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(tempName, out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "P0-1: CreateNewSave succeeds.");
            if (!session.HasActiveWorld())
                return;

            PartyState party = session.GetPartyState();
            party.gold = 2_000_000;
            SetPersistableMainCharacterProfessionRank(party, 12);
            EnsureWarehouseCapacity(party, 40);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            // Force random shop unique rolls to miss so shop location only reflects explicit sell/retain steps.
            runtime._settlement_command_handler._shop_service
                .SetUniqueOfferRollRangeForTesting((_, max) => max);

            WorldRuntimeData activeWorld = runtime.GetActiveWorldRuntimeData();
            WorldUniqueEquipmentPoolState pool = activeWorld?.UniqueEquipmentPool;
            _test.True(pool != null, "P0-1: active world owns a unique equipment pool.");
            if (pool == null)
                return;

            bool foundTownShop = TryFindShopSettlementService(
                activeWorld,
                "service_local_trade",
                out WorldMapSettlementRecordData townSettlement,
                out string shopActionId
            );
            _test.True(foundTownShop, "P0-1: test world contains a town settlement with service_local_trade.");
            if (!foundTownShop)
                return;

            SettlementShopDefinition shopDef =
                content.GameplayConfiguration.SettlementShopsByInteractionId["service_local_trade"];
            string settlementId = townSettlement.SettlementId;
            Vector2I settlementOrigin = townSettlement.Origin;
            string shopId = shopDef.ShopId;

            StringName huntItemId = content.GearSets[HuntSetId].MemberItemIds[0];
            _test.False(
                WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(huntItemId, content.GearSets),
                "P0-1: hunt-set item disallows random acquisition."
            );
            _test.True(
                pool.TryTakeReserveByItem(huntItemId, out EquipmentInstanceState huntOriginal),
                "P0-1: acquire real hunt-set original from reserve."
            );
            if (huntOriginal == null)
                return;
            EquipmentInstanceState huntExpected = huntOriginal.DuplicateState();
            PartyWarehouseService.WarehouseAddItemResult addHunt =
                runtime.GetPartyWarehouseService().AddEquipmentInstanceTyped(huntOriginal);
            _test.Eq(addHunt.AddedQuantity, 1, "P0-1: hunt-set original enters player warehouse.");

            RuntimeCommandResult openBeforeSell = OpenShopService(runtime, settlementOrigin, settlementId, shopActionId);
            _test.True(openBeforeSell.Ok, $"P0-1: open real town shop succeeds: {openBeforeSell.Message}");

            RuntimeCommandResult sellHunt = runtime.CommandShopSellTyped(
                huntExpected.item_id,
                1,
                huntExpected.instance_id
            );
            _test.True(sellHunt.Ok, $"P0-1: selling hunt-set item succeeds: {sellHunt.Message}");
            _test.True(
                FindWarehouseInstance(session.GetPartyState().warehouse_state, huntExpected.instance_id) == null,
                "P0-1: sold hunt-set item leaves player warehouse."
            );
            _test.True(
                pool.TryGetShopOffer(settlementId, shopId, huntExpected.item_id, out StringName shopOfferId)
                    && shopOfferId == huntExpected.instance_id,
                "P0-1: sold hunt-set item enters shop custody with original instance_id."
            );

            SettlementServiceWindowEntryData buybackEntry = FindShopBuyEntry(
                runtime.GetShopWindowDataTyped(),
                huntExpected.item_id,
                huntExpected.instance_id
            );
            _test.True(buybackEntry != null, "P0-1: shop window exposes sold hunt-set item for buyback.");
            _test.True(
                buybackEntry?.IsEnabled == true,
                $"P0-1: sold hunt-set item shows canBuy=true (disabled_reason={buybackEntry?.DisabledReason})."
            );

            RuntimeCommandResult buyback = runtime.CommandShopBuyTyped(huntExpected.item_id, 1);
            _test.True(buyback.Ok, $"P0-1: buying back hunt-set item succeeds: {buyback.Message}");
            EquipmentInstanceState boughtBack = FindWarehouseInstance(
                session.GetPartyState().warehouse_state,
                huntExpected.instance_id
            );
            AssertSameEquipmentInstance(
                huntExpected,
                boughtBack,
                "P0-1 immediate buyback"
            );

            // Sell the hunt item AGAIN, plus a normal random-acquisition unique item, then trigger a shop refresh.
            RuntimeCommandResult resellHunt = runtime.CommandShopSellTyped(
                huntExpected.item_id,
                1,
                huntExpected.instance_id
            );
            _test.True(resellHunt.Ok, $"P0-1: reselling hunt-set item succeeds: {resellHunt.Message}");

            StringName normalItemId = content.GearSets[PhoenixSetId].MemberItemIds[0];
            _test.True(
                WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(normalItemId, content.GearSets),
                "P0-1: phoenix item allows random acquisition."
            );
            _test.True(
                pool.TryTakeReserveByItem(normalItemId, out EquipmentInstanceState normalOriginal),
                "P0-1: acquire normal unique original from reserve."
            );
            if (normalOriginal == null)
                return;
            EquipmentInstanceState normalExpected = normalOriginal.DuplicateState();
            _test.Eq(
                runtime.GetPartyWarehouseService().AddEquipmentInstanceTyped(normalOriginal).AddedQuantity,
                1,
                "P0-1: normal unique item enters player warehouse."
            );
            RuntimeCommandResult sellNormal = runtime.CommandShopSellTyped(
                normalExpected.item_id,
                1,
                normalExpected.instance_id
            );
            _test.True(sellNormal.Ok, $"P0-1: selling normal unique item succeeds: {sellNormal.Message}");
            _test.Eq(
                pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop),
                2,
                "P0-1: both sold unique items are held at LocationKind.Shop prior to refresh."
            );

            int refreshedStep = runtime.GetWorldStep() + shopDef.RefreshIntervalSteps + 1;
            runtime._world_map_data_context.SetWorldStep(refreshedStep);
            RuntimeCommandResult openAfterRefresh = OpenShopService(runtime, settlementOrigin, settlementId, shopActionId);
            _test.True(openAfterRefresh.Ok, $"P0-1: reopening shop after refresh interval succeeds: {openAfterRefresh.Message}");

            SettlementShopStateData refreshedShopState =
                runtime.GetActiveWorldRuntimeData().GetSettlementStateData(settlementId)?.GetShopState(shopId);
            _test.Eq(
                refreshedShopState?.LastRefreshStep ?? -1,
                refreshedStep,
                "P0-1: shop ordinary stock actually refreshed at the advanced world step."
            );
            _test.False(
                pool.TryGetShopOffer(settlementId, shopId, normalExpected.item_id, out _),
                "P0-1: normal random-acquisition unique item leaves shop custody on refresh."
            );
            _test.True(
                pool.TryPeekReserveByItem(normalExpected.item_id, out EquipmentInstanceState returnedNormal)
                    && returnedNormal?.instance_id == normalExpected.instance_id,
                "P0-1: normal random-acquisition unique item returns to Reserve on shop refresh."
            );
            _test.True(
                pool.TryGetShopOffer(settlementId, shopId, huntExpected.item_id, out StringName retainedShopId)
                    && retainedShopId == huntExpected.instance_id,
                "P0-1: sold hunt-set item REMAINS at LocationKind.Shop after shop refresh."
            );
            _test.False(
                pool.TryPeekReserveByItem(huntExpected.item_id, out _),
                "P0-1: sold hunt-set item does NOT return to Reserve on shop refresh."
            );
            SettlementServiceWindowEntryData retainedEntry = FindShopBuyEntry(
                runtime.GetShopWindowDataTyped(),
                huntExpected.item_id,
                huntExpected.instance_id
            );
            _test.True(
                retainedEntry != null && retainedEntry.IsEnabled,
                "P0-1: refreshed shop window still exposes retained hunt-set item as buyable."
            );

            // Save & reload from isolated temp directory, then reopen shop and buy back.
            string saveId = session.GetActiveSaveId();
            _test.Eq((Error)session.SetWorldData(runtime.GetActiveWorldRuntimeData()), Error.Ok, "P0-1: write world state.");
            _test.Eq((Error)session.SetPartyState(runtime.GetPartyState()), Error.Ok, "P0-1: write party state.");
            _test.Eq((Error)session.CommitRuntimeState("p0_1_hunt_shop_retention"), Error.Ok, "P0-1: commit save.");
            runtime.Dispose();
            runtime = null;
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok, "P0-1: reload save from isolated temp dir.");

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            runtime._settlement_command_handler._shop_service
                .SetUniqueOfferRollRangeForTesting((_, max) => max);
            WorldUniqueEquipmentPoolState reloadedPool = runtime.GetActiveWorldRuntimeData()?.UniqueEquipmentPool;
            _test.True(
                reloadedPool != null
                    && reloadedPool.TryGetShopOffer(settlementId, shopId, huntExpected.item_id, out StringName reloadedOfferId)
                    && reloadedOfferId == huntExpected.instance_id,
                "P0-1: save/reload preserves retained hunt-set item in shop custody."
            );
            RuntimeCommandResult reopenReloaded = OpenShopService(runtime, settlementOrigin, settlementId, shopActionId);
            _test.True(reopenReloaded.Ok, $"P0-1: reopen shop after reload succeeds: {reopenReloaded.Message}");
            SettlementServiceWindowEntryData reloadedBuyEntry = FindShopBuyEntry(
                runtime.GetShopWindowDataTyped(),
                huntExpected.item_id,
                huntExpected.instance_id
            );
            _test.True(
                reloadedBuyEntry != null && reloadedBuyEntry.IsEnabled,
                "P0-1: reloaded shop window still exposes hunt-set item as buyable."
            );
            RuntimeCommandResult buybackAfterReload = runtime.CommandShopBuyTyped(huntExpected.item_id, 1);
            _test.True(buybackAfterReload.Ok, $"P0-1: buyback after refresh+reload succeeds: {buybackAfterReload.Message}");
            AssertSameEquipmentInstance(
                huntExpected,
                FindWarehouseInstance(session.GetPartyState().warehouse_state, huntExpected.instance_id),
                "P0-1 post-reload buyback"
            );

            // Verify random shop & battle rolls still never pull allow_random_acquisition:false items from Reserve.
            var huntOnlyInstances = new List<EquipmentInstanceState>();
            foreach (StringName memberId in content.GearSets[HuntSetId].MemberItemIds)
            {
                if (reloadedPool.TryPeekReserveByItem(memberId, out EquipmentInstanceState reservedHunt))
                    huntOnlyInstances.Add(reservedHunt);
            }
            WorldUniqueEquipmentPoolState huntOnlyPool = WorldUniqueEquipmentPoolState.CreateNew(
                "p0_1_hunt_only_probe",
                huntOnlyInstances
            );
            _test.True(huntOnlyPool != null && huntOnlyPool.RemainingInstanceCount == 9,
                "P0-1: isolated hunt-only reserve constructed.");
            if (huntOnlyPool != null)
            {
                using var probeShop = new SettlementShopService(
                    content.GameplayConfiguration.SettlementShopsByInteractionId
                );
                probeShop.SetUniqueOfferRollRangeForTesting((min, _) => min);
                using var probeRecord = new GDictionary
                {
                    ["settlement_id"] = "p0_1_hunt_probe_settlement",
                    ["display_name"] = "Probe Settlement",
                };
                probeShop.BuildWindowDataTyped(
                    "service_grand_auction",
                    probeRecord,
                    EmptySettlementState(),
                    1,
                    "",
                    content.Items,
                    runtime.GetPartyWarehouseService(),
                    runtime.GetPartyState().GetGold(),
                    content.Traits,
                    huntOnlyPool,
                    runtime.GetPartyState(),
                    content.GearSets
                );
                _test.Eq(
                    huntOnlyPool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop),
                    0,
                    "P0-1: forced random shop roll never pulls allow_random_acquisition=false items."
                );

                WorldUniqueEquipmentPoolState savedPool = runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.DuplicateState();
                try
                {
                    runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(huntOnlyPool.DuplicateState());
                    runtime.SetUniqueEquipmentDropRollRangeForTesting((min, _) => min);
                    IGameRuntimeBattleLootCommitPort lootPort = runtime;
                    bool rolled = lootPort.TryRollBattleLootEquipment(
                        "bronze_sword",
                        1,
                        0,
                        out IReadOnlyList<EquipmentInstanceState> rolledOrdinary
                    );
                    _test.True(
                        rolled && rolledOrdinary.Count == 1 && rolledOrdinary[0].item_id == new StringName("bronze_sword"),
                        "P0-1: forced random battle drop never pulls allow_random_acquisition=false items."
                    );
                    _test.Eq(
                        runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve),
                        9,
                        "P0-1: battle random drop leaves all hunt-only reserve items untouched."
                    );
                }
                finally
                {
                    runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(savedPool);
                    runtime.SetUniqueEquipmentDropRollRangeForTesting(null);
                }
            }
        }
        finally
        {
            CleanupFixture(tempName, ownedDirectory, session, runtime);
        }
    }

    private void TestP0_2_ShopRatesRankGatesAndAffinityWeighting()
    {
        const string tempName = TempNamePrefix + "-p0-2";
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();

            // 1. Assert tiered shop rates in core.json.
            IReadOnlyDictionary<StringName, SettlementShopDefinition> shops =
                content.GameplayConfiguration.SettlementShopsByInteractionId;
            _test.Eq(shops["service_basic_supply"].UniqueEquipmentOfferChancePercent, 0, "P0-2: village_basic_supply unique rate == 0%.");
            _test.Eq(shops["service_local_trade"].UniqueEquipmentOfferChancePercent, 5, "P0-2: town_local_trade unique rate == 5%.");
            _test.Eq(shops["service_city_market"].UniqueEquipmentOfferChancePercent, 12, "P0-2: city_market unique rate == 12%.");
            _test.Eq(shops["service_military_supply"].UniqueEquipmentOfferChancePercent, 18, "P0-2: capital_military_supply unique rate == 18%.");
            _test.Eq(shops["service_grand_auction"].UniqueEquipmentOfferChancePercent, 25, "P0-2: metropolis_grand_auction unique rate == 25%.");

            GameSessionPersistenceOptions options =
                GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(tempName, out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "P0-2: CreateNewSave succeeds.");
            if (!session.HasActiveWorld())
                return;

            PartyState party = session.GetPartyState();
            party.gold = 2_000_000;
            EnsureWarehouseCapacity(party, 60);
            PartyMemberState main = party.GetMemberState(party.GetResolvedMainCharacterMemberId());
            var rankProbeProfession = new UnitProfessionProgress { profession_id = "warrior", rank = 1 };
            main.progression.SetProfessionProgress(rankProbeProfession);

            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            WorldUniqueEquipmentPoolState fullPool = runtime.GetActiveWorldRuntimeData().UniqueEquipmentPool;
            IReadOnlyList<EquipmentInstanceState> allSeeded = fullPool.SnapshotInstances();

            // 2. Assert battle drop chance scaling by main-character highest profession rank.
            var expectedBattleRates = new[]
            {
                (Rank: 1, Chance: 5),
                (Rank: 9, Chance: 5),
                (Rank: 10, Chance: 8),
                (Rank: 11, Chance: 8),
                (Rank: 12, Chance: 10),
                (Rank: 14, Chance: 10),
                (Rank: 15, Chance: 12),
                (Rank: 20, Chance: 12),
            };
            foreach ((int rank, int expectedChance) in expectedBattleRates)
            {
                rankProbeProfession.rank = rank;
                _test.Eq(
                    WorldUniqueEquipmentAcquisitionRules.ResolveBattleRandomDropChancePercent(party),
                    expectedChance,
                    $"P0-2: battle random drop chance at rank {rank} == {expectedChance}%."
                );
            }

            // 3. Assert village_basic_supply NEVER assigns a unique offer even at Rank 20 with forced (min, _) => min.
            rankProbeProfession.rank = 20;
            using (var villageShop = new SettlementShopService(shops))
            {
                villageShop.SetUniqueOfferRollRangeForTesting((min, _) => min);
                WorldUniqueEquipmentPoolState villageProbePool = fullPool.DuplicateState();
                using var villageRecord = new GDictionary
                {
                    ["settlement_id"] = "p0_2_village_settlement",
                    ["display_name"] = "Starter Village",
                };
                villageShop.BuildWindowDataTyped(
                    "service_basic_supply",
                    villageRecord,
                    EmptySettlementState(),
                    1,
                    "",
                    content.Items,
                    runtime.GetPartyWarehouseService(),
                    party.GetGold(),
                    content.Traits,
                    villageProbePool,
                    party,
                    content.GearSets
                );
                _test.Eq(
                    villageProbePool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop),
                    0,
                    "P0-2: village_basic_supply (0%) never assigns a unique offer even with forced min roll at Rank 20."
                );
            }

            // 4. Assert early 11 sets remain rank-0 (accessible at low rank outside village supply)
            //    and original Rank 12/15 sets unlock early when completing 4★ / 5★ high-difficulty quests.
            foreach (StringName earlySetId in EarlyTenPieceSetIds)
            {
                _test.Eq(
                    content.GearSets[earlySetId].MinimumMainCharacterHighestProfessionRank,
                    0,
                    $"P0-2: {earlySetId} remains rank 0 for low-level acquisition."
                );
            }
            _test.Eq(content.GearSets[DragonScaleSetId].MinimumMainCharacterHighestProfessionRank, 0, "P0-2: dragon_scale_set remains rank 0.");
            _test.Eq(content.GearSets[DeathReaperSetId].MinimumMainCharacterHighestProfessionRank, 0, "P0-2: death_reaper_set remains rank 0.");

            rankProbeProfession.rank = 1;
            int eligibleAtRank1NoQuest = CountRandomEligibleItems(allSeeded, party, content.GearSets);
            _test.Eq(eligibleAtRank1NoQuest, 95, "P0-2: rank 1 without high-difficulty quests unlocks the 95 rank-0 random unique items.");

            // Verify Rank 1 CAN draw a rank-0 unique in non-village shops (e.g. metropolis_grand_auction), while village_basic_supply stays 0%.
            using (var rank1Shop = new SettlementShopService(shops))
            {
                rank1Shop.SetUniqueOfferRollRangeForTesting((min, _) => min);
                WorldUniqueEquipmentPoolState rank1Pool = fullPool.DuplicateState();
                using var record = new GDictionary
                {
                    ["settlement_id"] = "p0_2_rank1_settlement",
                    ["display_name"] = "Metropolis",
                };
                rank1Shop.BuildWindowDataTyped(
                    "service_grand_auction",
                    record,
                    EmptySettlementState(),
                    1,
                    "",
                    content.Items,
                    runtime.GetPartyWarehouseService(),
                    party.GetGold(),
                    content.Traits,
                    rank1Pool,
                    party,
                    content.GearSets,
                    content.Quests,
                    content.EnemyTemplates
                );
                _test.Eq(rank1Pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop), 1,
                    "P0-2: at Rank 1 metropolis_grand_auction can offer a rank-0 unique item.");
            }

            // Locate real production 4★ and 5★ quests generically via QuestDangerRatingResolver (no hardcoded quest IDs).
            StringName fourStarQuestId = "";
            StringName fiveStarQuestId = "";
            foreach (QuestDefinition quest in content.Quests.Values)
            {
                QuestDangerRatingResult rating = QuestDangerRatingResolver.Resolve(quest, content.EnemyTemplates);
                if (rating == null || !rating.IsRated)
                    continue;
                if (fourStarQuestId == "" && rating.Stars == 4)
                    fourStarQuestId = quest.QuestId;
                if (fiveStarQuestId == "" && rating.Stars == 5)
                    fiveStarQuestId = quest.QuestId;
            }
            _test.True(fourStarQuestId != "" && fiveStarQuestId != "", "P0-2: production content includes rated 4★ and 5★ quests.");

            StringName rank12ProbeItemId = content.GearSets["earth_warden_set"].MemberItemIds[0];
            StringName rank15ProbeItemId = content.GearSets["ancient_emperor_set"].MemberItemIds[0];
            WorldUniqueEquipmentAcquisitionGateResult rank1Locked12 =
                WorldUniqueEquipmentAcquisitionRules.Evaluate(rank12ProbeItemId, party, content.GearSets, content.Quests, content.EnemyTemplates);
            _test.False(rank1Locked12.Satisfied, "P0-2: rank-12 set stays locked at Rank 1 before completing a 4★ quest.");
            _test.Eq(rank1Locked12.RequiredQuestDangerStars, 4, "P0-2: rank-12 set declares 4★ high-difficulty quest bypass.");

            // Completing a 4★ quest at Rank 1 unlocks Rank 12 sets (361 eligible) & elevates battle drop rate to 10%,
            // while Rank 14/15 items stay locked until a 5★ quest is completed.
            PartyState questProbeParty = party.DuplicateState();
            questProbeParty.AddCompletedQuestId(fourStarQuestId);
            _test.Eq(
                WorldUniqueEquipmentAcquisitionRules.GetHighestCompletedQuestDangerStars(questProbeParty, content.Quests, content.EnemyTemplates),
                4,
                "P0-2: completed 4★ quest reports 4★ highest danger."
            );
            _test.Eq(
                WorldUniqueEquipmentAcquisitionRules.ResolveBattleRandomDropChancePercent(questProbeParty, content.Quests, content.EnemyTemplates),
                10,
                "P0-2: completed 4★ quest elevates battle random drop chance to 10% even at Rank 1."
            );
            WorldUniqueEquipmentAcquisitionGateResult rank1Unlocked12 =
                WorldUniqueEquipmentAcquisitionRules.Evaluate(rank12ProbeItemId, questProbeParty, content.GearSets, content.Quests, content.EnemyTemplates);
            _test.True(rank1Unlocked12.Satisfied && rank1Unlocked12.UnlockedByHighDifficultyQuest,
                "P0-2: completing a 4★ quest unlocks rank-12 sets at Rank 1.");
            WorldUniqueEquipmentAcquisitionGateResult rank1StillLocked15 =
                WorldUniqueEquipmentAcquisitionRules.Evaluate(rank15ProbeItemId, questProbeParty, content.GearSets, content.Quests, content.EnemyTemplates);
            _test.False(rank1StillLocked15.Satisfied, "P0-2: 4★ quest alone does not unlock rank-15 sets.");
            _test.Eq(rank1StillLocked15.RequiredQuestDangerStars, 5, "P0-2: rank-15 set declares 5★ high-difficulty quest bypass.");

            int eligibleAtRank1With4Star = allSeeded.Count(instance =>
                WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(instance.item_id, content.GearSets)
                && WorldUniqueEquipmentAcquisitionRules.Evaluate(instance.item_id, questProbeParty, content.GearSets, content.Quests, content.EnemyTemplates).Satisfied);
            // 95 (rank 0) + 266 (rank-12 members) = 361.
            _test.Eq(eligibleAtRank1With4Star, 361, "P0-2: Rank 1 + 4★ quest unlocks all 361 rank<=12 random unique members.");

            // Completing a 5★ quest at Rank 1 unlocks ALL 375 random unique items (including Rank 14/15) & 12% battle drop rate.
            questProbeParty.AddCompletedQuestId(fiveStarQuestId);
            _test.Eq(
                WorldUniqueEquipmentAcquisitionRules.ResolveBattleRandomDropChancePercent(questProbeParty, content.Quests, content.EnemyTemplates),
                12,
                "P0-2: completed 5★ quest elevates battle random drop chance to 12% even at Rank 1."
            );
            WorldUniqueEquipmentAcquisitionGateResult rank1Unlocked15 =
                WorldUniqueEquipmentAcquisitionRules.Evaluate(rank15ProbeItemId, questProbeParty, content.GearSets, content.Quests, content.EnemyTemplates);
            _test.True(rank1Unlocked15.Satisfied && rank1Unlocked15.UnlockedByHighDifficultyQuest,
                "P0-2: completing a 5★ quest unlocks rank-15 sets at Rank 1.");
            int eligibleAtRank1With5Star = allSeeded.Count(instance =>
                WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(instance.item_id, content.GearSets)
                && WorldUniqueEquipmentAcquisitionRules.Evaluate(instance.item_id, questProbeParty, content.GearSets, content.Quests, content.EnemyTemplates).Satisfied);
            _test.Eq(eligibleAtRank1With5Star, 375, "P0-2: Rank 1 + 5★ quest unlocks all 375 random unique members.");

            // Verify real shop service assigns a Rank-15 item for a Rank 1 party with a completed 5★ quest.
            using (var questBypassShop = new SettlementShopService(shops))
            {
                questBypassShop.SetUniqueOfferRollRangeForTesting((min, _) => min);
                EquipmentInstanceState emperorOnly = allSeeded.First(i => i.item_id == rank15ProbeItemId).DuplicateState();
                WorldUniqueEquipmentPoolState emperorPool = WorldUniqueEquipmentPoolState.CreateNew("p0_2_5star_probe", new[] { emperorOnly });
                using var record = new GDictionary
                {
                    ["settlement_id"] = "p0_2_5star_settlement",
                    ["display_name"] = "Metropolis",
                };
                questBypassShop.BuildWindowDataTyped(
                    "service_grand_auction",
                    record,
                    EmptySettlementState(),
                    1,
                    "",
                    content.Items,
                    runtime.GetPartyWarehouseService(),
                    questProbeParty.GetGold(),
                    content.Traits,
                    emperorPool,
                    questProbeParty,
                    content.GearSets,
                    content.Quests,
                    content.EnemyTemplates
                );
                _test.True(
                    emperorPool.TryGetShopOffer("p0_2_5star_settlement", "metropolis_grand_auction", rank15ProbeItemId, out _),
                    "P0-2: Rank 1 party with completed 5★ quest receives Rank-15 unique offer in shop."
                );
            }

            // Also verify Rank 12 without quests still unlocks 361 items.
            rankProbeProfession.rank = 12;
            int eligibleAtRank12 = CountRandomEligibleItems(allSeeded, party, content.GearSets);
            _test.Eq(eligibleAtRank12, 361, "P0-2: rank 12 without quests unlocks all 361 rank<=12 random unique members.");

            // 5. Assert set-completion affinity weights (strictly increasing, warehouse + equipped, >45% share at 9/10).
            GearSetDefinition phoenixSet = content.GearSets[PhoenixSetId];
            StringName lastPhoenixItemId = phoenixSet.MemberItemIds[9];
            int previousWeight = 0;
            for (int ownedCount = 0; ownedCount <= 9; ownedCount++)
            {
                var syntheticCounts = ownedCount > 0
                    ? new Dictionary<StringName, int> { [PhoenixSetId] = ownedCount }
                    : new Dictionary<StringName, int>();
                int weight = WorldUniqueEquipmentAcquisitionRules.ComputeSelectionWeight(
                    lastPhoenixItemId,
                    content.GearSets,
                    syntheticCounts
                );
                if (ownedCount == 0)
                    _test.Eq(weight, 1, "P0-2: 0 owned pieces yields baseline weight 1.");
                else
                    _test.True(weight > previousWeight, $"P0-2: weight at {ownedCount}/10 ({weight}) strictly exceeds {ownedCount - 1}/10 ({previousWeight}).");
                previousWeight = weight;
            }
            _test.Eq(previousWeight, 325, "P0-2: 9/10 owned pieces yields weight 325.");

            // Acquire 9/10 Phoenix pieces: 5 in warehouse + 4 equipped on main character.
            rankProbeProfession.rank = 15;
            foreach (StringName existingSlot in main.equipment_state.GetEntrySlotIdsTyped().ToArray())
                main.equipment_state.ClearEntrySlot(existingSlot);
            for (int index = 0; index < 9; index++)
            {
                StringName memberId = phoenixSet.MemberItemIds[index];
                _test.True(
                    fullPool.TryTakeReserveByItem(memberId, out EquipmentInstanceState piece),
                    $"P0-2: take Phoenix piece {index} ({memberId}) from reserve."
                );
                if (piece == null)
                    return;
                if (index < 5)
                {
                    _test.Eq(
                        runtime.GetPartyWarehouseService().AddEquipmentInstanceTyped(piece).AddedQuantity,
                        1,
                        $"P0-2: store Phoenix piece {memberId} in warehouse."
                    );
                }
                else
                {
                    ItemDefinition itemDef = content.Items[memberId];
                    StringName slotId = itemDef.EquipmentSlotIds.First(candidate =>
                        itemDef.GetFinalOccupiedSlotIdsTyped(candidate)
                            .All(occupied => main.equipment_state.GetEquippedItemId(occupied) == ""));
                    _test.True(
                        main.equipment_state.SetEquippedEntry(
                            slotId,
                            memberId,
                            itemDef.GetFinalOccupiedSlotIdsTyped(slotId),
                            piece
                        ),
                        $"P0-2: equip Phoenix piece {memberId} on main character."
                    );
                }
            }

            IReadOnlyDictionary<StringName, int> ownedCounts =
                WorldUniqueEquipmentAcquisitionRules.ComputeOwnedSetPieceCounts(party, content.GearSets);
            _test.Eq(
                ownedCounts.TryGetValue(PhoenixSetId, out int phoenixOwned) ? phoenixOwned : 0,
                9,
                "P0-2: ComputeOwnedSetPieceCounts aggregates 5 warehouse + 4 equipped pieces == 9."
            );

            // Compute exact weight band in the full 375-item random pool (366 remaining after taking 9 Phoenix pieces).
            EquipmentInstanceState[] eligibleRemaining = fullPool.SnapshotInstances()
                .Where(instance =>
                    WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(instance.item_id, content.GearSets)
                    && WorldUniqueEquipmentAcquisitionRules.Evaluate(instance.item_id, party, content.GearSets).Satisfied)
                .ToArray();
            _test.Eq(eligibleRemaining.Length, 366, "P0-2: 375 random unique items minus 9 owned Phoenix pieces == 366 eligible.");

            long totalWeight = 0;
            long lastPieceBandStart = -1;
            int lastPieceWeight = 0;
            StringName lastPhoenixInstanceId = "";
            foreach (EquipmentInstanceState candidate in eligibleRemaining)
            {
                int weight = WorldUniqueEquipmentAcquisitionRules.ComputeSelectionWeight(
                    candidate.item_id,
                    content.GearSets,
                    ownedCounts
                );
                if (candidate.item_id == lastPhoenixItemId)
                {
                    lastPieceBandStart = totalWeight;
                    lastPieceWeight = weight;
                    lastPhoenixInstanceId = candidate.instance_id;
                }
                totalWeight += weight;
            }
            _test.Eq(lastPieceWeight, 325, "P0-2: 10th Phoenix piece carries weight 325.");
            _test.Eq(totalWeight, 325 + 365, "P0-2: total pool weight == 325 + 365 == 690.");
            double share = (double)lastPieceWeight / totalWeight;
            _test.True(share > 0.45, $"P0-2: 10th Phoenix piece weight share ({share:P2}) exceeds 45% (>40% requirement).");

            // 6. Verify weighted selection in SettlementShopService across start/mid/end of its 325-wide weight band.
            int[] bandProbeRolls =
            {
                (int)lastPieceBandStart,
                (int)(lastPieceBandStart + lastPieceWeight / 2),
                (int)(lastPieceBandStart + lastPieceWeight - 1),
            };
            using (var weightedShop = new SettlementShopService(shops))
            using (var shopRecord = new GDictionary
            {
                ["settlement_id"] = "p0_2_weighted_shop_settlement",
                ["display_name"] = "Weighted Auction",
            })
            {
                foreach (int probeRoll in bandProbeRolls)
                {
                    WorldUniqueEquipmentPoolState probePool = fullPool.DuplicateState();
                    weightedShop.SetUniqueOfferRollRangeForTesting((min, max) =>
                        min == 1 && max == 100 ? 1 : probeRoll
                    );
                    weightedShop.BuildWindowDataTyped(
                        "service_grand_auction",
                        shopRecord,
                        EmptySettlementState(),
                        1,
                        "",
                        content.Items,
                        runtime.GetPartyWarehouseService(),
                        party.GetGold(),
                        content.Traits,
                        probePool,
                        party,
                        content.GearSets
                    );
                    _test.True(
                        probePool.TryGetShopOffer(
                            "p0_2_weighted_shop_settlement",
                            "metropolis_grand_auction",
                            lastPhoenixItemId,
                            out StringName selectedShopInstanceId
                        ) && selectedShopInstanceId == lastPhoenixInstanceId,
                        $"P0-2: SettlementShopService roll={probeRoll} inside weight band picks the 10th Phoenix piece."
                    );
                }

                // Boundary outside the band selects a non-Phoenix item.
                int outsideBandRoll = lastPieceBandStart > 0
                    ? (int)(lastPieceBandStart - 1)
                    : (int)(lastPieceBandStart + lastPieceWeight);
                WorldUniqueEquipmentPoolState outsidePool = fullPool.DuplicateState();
                weightedShop.SetUniqueOfferRollRangeForTesting((min, max) =>
                    min == 1 && max == 100 ? 1 : outsideBandRoll
                );
                weightedShop.BuildWindowDataTyped(
                    "service_grand_auction",
                    shopRecord,
                    EmptySettlementState(),
                    1,
                    "",
                    content.Items,
                    runtime.GetPartyWarehouseService(),
                    party.GetGold(),
                    content.Traits,
                    outsidePool,
                    party,
                    content.GearSets
                );
                _test.Eq(outsidePool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop), 1,
                    "P0-2: shop roll outside Phoenix band still assigns another unique item.");
                _test.False(
                    outsidePool.TryGetShopOffer("p0_2_weighted_shop_settlement", "metropolis_grand_auction", lastPhoenixItemId, out _),
                    "P0-2: shop roll outside Phoenix band does not select the 10th Phoenix piece."
                );
            }

            // 7. Verify weighted selection in GameRuntimeFacade.BattleLootPort across start/mid/end of its band.
            IGameRuntimeBattleLootCommitPort lootPort = runtime;
            WorldUniqueEquipmentPoolState battleCheckpoint = fullPool.DuplicateState();
            try
            {
                foreach (int probeRoll in bandProbeRolls)
                {
                    runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(battleCheckpoint.DuplicateState());
                    runtime.SetUniqueEquipmentDropRollRangeForTesting((min, max) =>
                        min == 1 && max == 100 ? 1 : probeRoll
                    );
                    bool rolled = lootPort.TryRollBattleLootEquipment(
                        "bronze_sword",
                        1,
                        0,
                        out IReadOnlyList<EquipmentInstanceState> awarded
                    );
                    _test.True(
                        rolled
                            && awarded.Count == 1
                            && awarded[0].item_id == lastPhoenixItemId
                            && awarded[0].instance_id == lastPhoenixInstanceId,
                        $"P0-2: BattleLootPort roll={probeRoll} inside weight band picks the 10th Phoenix original."
                    );
                }
            }
            finally
            {
                runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(battleCheckpoint);
                runtime.SetUniqueEquipmentDropRollRangeForTesting(null);
            }
        }
        finally
        {
            CleanupFixture(tempName, ownedDirectory, session, runtime);
        }
    }

    private void TestP0_3_ContentDerivedRegistrationAndValidation()
    {
        const string tempName = TempNamePrefix + "-p0-3";
        GameSession session = null;
        string ownedDirectory = null;
        try
        {
            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            IReadOnlyList<StringName> derivedSetIds = content.WorldUniqueGearSetIds;
            _test.Eq(derivedSetIds.Count, 49, "P0-3: ContentSnapshot.WorldUniqueGearSetIds derives all 49 unique sets.");
            _test.False(derivedSetIds.Contains(BloodKnightSetId), "P0-3: blood_knight_set is excluded from world-unique sets.");

            // Verify deterministic ordinal sorting.
            for (int index = 1; index < derivedSetIds.Count; index++)
            {
                _test.True(
                    string.CompareOrdinal(derivedSetIds[index - 1].ToString(), derivedSetIds[index].ToString()) < 0,
                    "P0-3: WorldUniqueGearSetIds is strictly ordinal-sorted and deduplicated."
                );
            }

            IReadOnlyList<(StringName ItemId, ItemDefinition Definition)> collectedItems =
                WorldUniqueEquipmentContentRules.CollectWorldUniqueEquipmentItems(content.GearSets, content.Items);
            _test.Eq(collectedItems.Count, 475, "P0-3: CollectWorldUniqueEquipmentItems collects all 475 unique items.");

            GameSessionPersistenceOptions options =
                GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(tempName, out ownedDirectory);
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.True(
                session.GetContentCatalogTyped().GetWorldUniqueGearSetIdsTyped().SequenceEqual(derivedSetIds),
                "P0-3: GameContentCatalog.GetWorldUniqueGearSetIdsTyped matches ContentSnapshot.WorldUniqueGearSetIds."
            );
            _test.Eq((Error)session.CreateNewSave("test"), Error.Ok, "P0-3: CreateNewSave succeeds.");
            if (session.HasActiveWorld())
            {
                WorldUniqueEquipmentPoolState pool = ReadSessionWorldData(session)?.UniqueEquipmentPool;
                _test.Eq(pool?.RemainingInstanceCount ?? -1, 475, "P0-3: CreateNewSave mints all 475 world_unique_equipment items.");
            }

            // Production definitions validate cleanly with zero errors.
            IReadOnlyList<string> productionErrors = GearSetContentRegistry.ValidateDefinitionsTyped(
                content.GearSets,
                content.Items,
                content.Traits,
                content.EquipmentAbilityBindings
            );
            _test.Eq(productionErrors.Count, 0,
                $"P0-3: production gear sets validate cleanly (errors={string.Join("; ", productionErrors)}).");

            // Negative validation fixtures.
            StringName ordinaryA = "p0_3_ordinary_a";
            StringName ordinaryB = "p0_3_ordinary_b";
            StringName uniqueA = "p0_3_unique_a";
            StringName nonEquipUnique = "p0_3_misc_unique";
            StringName stackableEquipUnique = "p0_3_stackable_equip_unique";

            ItemDefinition ordinaryItemA = BuildSyntheticItem(ordinaryA, "equipment", isStackable: false);
            ItemDefinition ordinaryItemB = BuildSyntheticItem(ordinaryB, "equipment", isStackable: false);
            ItemDefinition uniqueItemA = BuildSyntheticItem(
                uniqueA,
                "equipment",
                isStackable: false,
                WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag
            );
            var baseItems = new Dictionary<StringName, ItemDefinition>
            {
                [ordinaryA] = ordinaryItemA,
                [ordinaryB] = ordinaryItemB,
                [uniqueA] = uniqueItemA,
            };
            var emptyTraits = new Dictionary<StringName, TraitDefinition>();
            var emptyBindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>();
            var minimalThreshold = new[]
            {
                new GearSetThresholdDefinition(
                    "two_pieces",
                    2,
                    "Two",
                    "Fixture threshold.",
                    Array.Empty<StringName>(),
                    Array.Empty<AttributeModifierDefinition>(),
                    Array.Empty<StringName>()
                ),
            };

            // (a) allow_random_acquisition: false with 0 unique members -> validation error.
            var badRandomPolicySet = new GearSetDefinition(
                "p0_3_bad_random_policy_set",
                "Bad Random Policy",
                "Fixture.",
                new[] { ordinaryA, ordinaryB },
                ordinaryA,
                0,
                minimalThreshold,
                memberAcquisitionGates: null,
                allowRandomAcquisition: false
            );
            IReadOnlyList<string> caseAErrors = GearSetContentRegistry.ValidateDefinitionsTyped(
                new Dictionary<StringName, GearSetDefinition> { [badRandomPolicySet.GearSetId] = badRandomPolicySet },
                baseItems,
                emptyTraits,
                emptyBindings
            );
            _test.True(
                caseAErrors.Any(error => error.Contains(WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag, StringComparison.Ordinal)),
                $"P0-3(a): allow_random_acquisition=false with 0 unique members triggers validation error ({string.Join("; ", caseAErrors)})."
            );

            // (b) minimum_main_character_highest_profession_rank > 0 with 0 unique members -> validation error.
            var badRankPolicySet = new GearSetDefinition(
                "p0_3_bad_rank_policy_set",
                "Bad Rank Policy",
                "Fixture.",
                new[] { ordinaryA, ordinaryB },
                ordinaryA,
                12,
                minimalThreshold,
                memberAcquisitionGates: null,
                allowRandomAcquisition: true
            );
            IReadOnlyList<string> caseBErrors = GearSetContentRegistry.ValidateDefinitionsTyped(
                new Dictionary<StringName, GearSetDefinition> { [badRankPolicySet.GearSetId] = badRankPolicySet },
                baseItems,
                emptyTraits,
                emptyBindings
            );
            _test.True(
                caseBErrors.Any(error => error.Contains(WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag, StringComparison.Ordinal)),
                $"P0-3(b): rank gate > 0 with 0 unique members triggers validation error ({string.Join("; ", caseBErrors)})."
            );

            // (c) member_acquisition_gates targeting a non-unique member -> validation error.
            var badMemberGateSet = new GearSetDefinition(
                "p0_3_bad_member_gate_set",
                "Bad Member Gate",
                "Fixture.",
                new[] { uniqueA, ordinaryB },
                uniqueA,
                10,
                minimalThreshold,
                memberAcquisitionGates: new[] { new GearSetMemberAcquisitionGateDefinition(ordinaryB, 14) },
                allowRandomAcquisition: true
            );
            IReadOnlyList<string> caseCErrors = GearSetContentRegistry.ValidateDefinitionsTyped(
                new Dictionary<StringName, GearSetDefinition> { [badMemberGateSet.GearSetId] = badMemberGateSet },
                baseItems,
                emptyTraits,
                emptyBindings
            );
            _test.True(
                caseCErrors.Any(error => error.Contains("member_acquisition_gates", StringComparison.Ordinal)
                    && error.Contains(ordinaryB.ToString(), StringComparison.Ordinal)),
                $"P0-3(c): member_acquisition_gates targeting non-unique member triggers validation error ({string.Join("; ", caseCErrors)})."
            );

            // (d) non-equipment OR stackable item tagged world_unique_equipment -> validation error.
            var nonEquipItems = new Dictionary<StringName, ItemDefinition>(baseItems)
            {
                [nonEquipUnique] = BuildSyntheticItem(
                    nonEquipUnique,
                    "misc",
                    isStackable: false,
                    WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag
                ),
            };
            IReadOnlyList<string> caseDNonEquipErrors = GearSetContentRegistry.ValidateDefinitionsTyped(
                new Dictionary<StringName, GearSetDefinition>(),
                nonEquipItems,
                emptyTraits,
                emptyBindings
            );
            _test.True(
                caseDNonEquipErrors.Any(error => error.Contains(nonEquipUnique.ToString(), StringComparison.Ordinal)),
                $"P0-3(d1): non-equipment item tagged world_unique_equipment triggers validation error ({string.Join("; ", caseDNonEquipErrors)})."
            );

            var stackableEquipItems = new Dictionary<StringName, ItemDefinition>(baseItems)
            {
                [stackableEquipUnique] = BuildSyntheticItem(
                    stackableEquipUnique,
                    "equipment",
                    isStackable: true,
                    WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag
                ),
            };
            IReadOnlyList<string> caseDStackableErrors = GearSetContentRegistry.ValidateDefinitionsTyped(
                new Dictionary<StringName, GearSetDefinition>(),
                stackableEquipItems,
                emptyTraits,
                emptyBindings
            );
            _test.True(
                caseDStackableErrors.Any(error => error.Contains(stackableEquipUnique.ToString(), StringComparison.Ordinal)),
                $"P0-3(d2): stackable equipment item tagged world_unique_equipment triggers validation error ({string.Join("; ", caseDStackableErrors)})."
            );
        }
        finally
        {
            CleanupFixture(tempName, ownedDirectory, session, null);
        }
    }

    private static int CountRandomEligibleItems(
        IReadOnlyList<EquipmentInstanceState> instances,
        PartyState party,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets
    )
    {
        int count = 0;
        foreach (EquipmentInstanceState instance in instances)
        {
            if (
                WorldUniqueEquipmentAcquisitionRules.AllowsRandomAcquisition(instance.item_id, gearSets)
                && WorldUniqueEquipmentAcquisitionRules.Evaluate(instance.item_id, party, gearSets).Satisfied
            )
            {
                count++;
            }
        }
        return count;
    }

    private static ItemDefinition BuildSyntheticItem(
        StringName itemId,
        StringName itemCategory,
        bool isStackable,
        params StringName[] tags
    ) => new(
        itemId: itemId,
        displayName: itemId.ToString(),
        description: "Synthetic P0-3 validation fixture item.",
        iconAssetId: "",
        isStackable: isStackable,
        basePrice: 100,
        buyPrice: 100,
        sellPrice: 50,
        sellable: true,
        maxStack: isStackable ? 10 : 1,
        itemCategory: itemCategory,
        tags: tags,
        craftingGroups: Array.Empty<StringName>(),
        questGroups: Array.Empty<StringName>(),
        traitIds: Array.Empty<StringName>(),
        traitRollGroups: Array.Empty<TraitRollGroupDefinition>(),
        equipmentSlotIds: itemCategory == new StringName("equipment") ? new[] { "head" } : Array.Empty<string>(),
        attributeModifiers: Array.Empty<AttributeModifierDefinition>(),
        grantedSkillId: "",
        occupiedSlotIds: Array.Empty<string>(),
        equipRequirement: null,
        equipmentTypeId: itemCategory == new StringName("equipment") ? "armor" : "",
        weaponProfile: null,
        maxDexBonus: 0
    );

    private static bool TryFindShopSettlementService(
        WorldRuntimeData world,
        string interactionScriptId,
        out WorldMapSettlementRecordData settlement,
        out string actionId
    )
    {
        settlement = null;
        actionId = "";
        if (world?.Settlements == null)
            return false;
        foreach (WorldMapSettlementRecordData candidateSettlement in world.Settlements)
        {
            if (candidateSettlement == null)
                continue;
            Dictionary<string, object> snapshot = candidateSettlement.BuildSaveSnapshotPlain();
            if (
                !snapshot.TryGetValue("available_services", out object rawServices)
                || rawServices is not IReadOnlyList<object> services
            )
                continue;
            foreach (object rawService in services)
            {
                if (rawService is not IReadOnlyDictionary<string, object> serviceDict)
                    continue;
                string candidateInteraction =
                    serviceDict.TryGetValue("interaction_script_id", out object rawInteraction)
                        ? rawInteraction?.ToString() ?? ""
                        : "";
                string candidateAction =
                    serviceDict.TryGetValue("action_id", out object rawAction)
                        ? rawAction?.ToString() ?? ""
                        : "";
                if (
                    string.Equals(
                        candidateInteraction,
                        interactionScriptId,
                        StringComparison.Ordinal
                    )
                    && candidateAction.Length > 0
                )
                {
                    settlement = candidateSettlement;
                    actionId = candidateAction;
                    return true;
                }
            }
        }
        return false;
    }

    private static RuntimeCommandResult OpenShopService(
        GameRuntimeFacade runtime,
        Vector2I settlementOrigin,
        string settlementId,
        string actionId
    )
    {
        runtime.SetPlayerCoord(settlementOrigin);
        runtime.RefreshWorldVisibility();
        runtime.SetActiveSettlementId(settlementId);
        runtime.SetRuntimeActiveModalKind(RuntimeModalKind.Settlement);
        return runtime.CommandExecuteSettlementActionTyped(
            new SettlementActionRequest(
                new StringName(settlementId),
                new StringName(actionId),
                new StringName(actionId),
                new StringName(""),
                0,
                SettlementSubmissionSource.Settlement
            )
        );
    }

    private static SettlementServiceWindowEntryData FindShopBuyEntry(
        SettlementServiceWindowData window,
        StringName itemId,
        StringName instanceId
    )
    {
        if (window?.Entries == null)
            return null;
        string expectedSuffix = instanceId.ToString();
        foreach (SettlementServiceWindowEntryData entry in window.Entries)
        {
            if (
                entry?.Selection is SettlementShopSelectionData selection
                && selection.ActionKind == SettlementShopActionKind.Buy
                && selection.ItemId == itemId
                && entry.EntryId.ToString().Contains(expectedSuffix, StringComparison.Ordinal)
            )
            {
                return entry;
            }
        }
        return null;
    }

    private static EquipmentInstanceState FindWarehouseInstance(
        WarehouseState warehouse,
        StringName instanceId
    )
    {
        foreach (EquipmentInstanceState instance in warehouse?.GetNonEmptyEquipmentInstancesTyped()
            ?? Array.Empty<EquipmentInstanceState>())
        {
            if (instance?.instance_id == instanceId)
                return instance;
        }
        return null;
    }

    private static void SetPersistableMainCharacterProfessionRank(PartyState party, int targetRank)
    {
        PartyMemberState main = party?.GetMemberState(party.GetResolvedMainCharacterMemberId());
        UnitProgress progress = main?.progression;
        if (progress == null)
            return;
        UnitProfessionProgress profession = progress.ProfessionsTyped.Values.FirstOrDefault();
        if (profession == null)
        {
            profession = new UnitProfessionProgress { profession_id = "warrior", rank = 0 };
            progress.SetProfessionProgress(profession);
        }
        while (profession.rank < targetRank)
        {
            int nextRank = profession.rank + 1;
            StringName triggerSkill = $"test_rank_trigger_{profession.profession_id}_{nextRank}";
            var record = new ProfessionPromotionRecord
            {
                new_rank = nextRank,
                growth_trigger_skill_id = triggerSkill,
                growth_trigger_level = 1,
            };
            record.qualifier_skill_ids.Add(triggerSkill);
            if (!progress.TryAppendPromotionRecord(profession.profession_id, record))
                throw new InvalidOperationException($"Failed to append promotion record to rank {nextRank}.");
            progress.character_level++;
        }
    }

    private static void EnsureWarehouseCapacity(PartyState party, int capacity)
    {
        if (party == null)
            return;
        bool assigned = false;
        foreach (PartyMemberState member in party.GetMemberStates())
        {
            UnitBaseAttributes attributes = member?.progression?.unit_base_attributes;
            if (attributes == null)
                continue;
            attributes.custom_stats[PartyWarehouseService.StorageSpaceAttributeId] = assigned
                ? 0
                : Mathf.Max(capacity, 0);
            assigned = true;
        }
    }

    private static WorldMapSettlementStateData EmptySettlementState() =>
        WorldMapSettlementStateData.Create(
            true,
            0,
            Array.Empty<string>(),
            new Dictionary<string, int>(),
            new Dictionary<string, SettlementShopStateData>()
        );

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<GDictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }

    private void AssertSameEquipmentInstance(
        EquipmentInstanceState expected,
        EquipmentInstanceState actual,
        string context
    )
    {
        _test.True(expected != null, $"{context}: expected instance must not be null.");
        _test.True(actual != null, $"{context}: actual instance must not be null.");
        if (expected == null || actual == null)
            return;
        _test.Eq(actual.instance_id, expected.instance_id, $"{context}: instance_id preserved.");
        _test.Eq(actual.item_id, expected.item_id, $"{context}: item_id preserved.");
        _test.Eq(actual.rarity, expected.rarity, $"{context}: rarity preserved.");
        _test.Eq(actual.current_durability, expected.current_durability, $"{context}: durability preserved.");
        _test.Eq(actual.trait_instances.Count, expected.trait_instances.Count, $"{context}: trait count preserved.");
        int count = Math.Min(actual.trait_instances.Count, expected.trait_instances.Count);
        for (int index = 0; index < count; index++)
        {
            TraitInstanceState expectedTrait = expected.trait_instances[index];
            TraitInstanceState actualTrait = actual.trait_instances[index];
            _test.True(expectedTrait != null && actualTrait != null, $"{context}: trait[{index}] non-null.");
            if (expectedTrait == null || actualTrait == null)
                continue;
            _test.Eq(actualTrait.trait_instance_id, expectedTrait.trait_instance_id, $"{context}: trait[{index}] instance id preserved.");
            _test.Eq(actualTrait.trait_id, expectedTrait.trait_id, $"{context}: trait[{index}] id preserved.");
            _test.Eq(actualTrait.rank, expectedTrait.rank, $"{context}: trait[{index}] rank preserved.");
            _test.Eq(actualTrait.stacks, expectedTrait.stacks, $"{context}: trait[{index}] stacks preserved.");
        }
    }

    private void CleanupFixture(
        string tempName,
        string ownedDirectory,
        GameSession session,
        GameRuntimeFacade runtime
    )
    {
        Cleanup(() => runtime?.Dispose());
        Cleanup(() =>
        {
            if (session?.HasActiveWorld() == true)
                session.UnloadActiveWorld();
        });
        Cleanup(() => session?.Dispose());
        Cleanup(() => GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(tempName, ownedDirectory));

        void Cleanup(Action action)
        {
            try { action(); }
            catch (Exception exception) { _test.Fail($"{tempName} cleanup failed: {exception}"); }
        }
    }
}
