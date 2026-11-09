using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_bounty_hunter_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempName = "bounty-hunter-acquisition-gate";
    private static readonly StringName BountySetId = "bounty_hunter_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        GameRuntimeFacade runtime = null;
        string ownedDirectory = null;
        try
        {
            GameSessionPersistenceOptions options =
                GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(
                    TempName,
                    out ownedDirectory
                );
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(this, options);
            session.SetRandomStartingSkillSelectorForTests(candidates => candidates[0]);
            _test.Eq(
                (Error)session.CreateNewSave("test"),
                Error.Ok,
                "new save should initialize the world-unique equipment pool"
            );
            if (!session.HasActiveWorld())
                return;

            IReadOnlyDictionary<StringName, GearSetDefinition> gearSets = session
                .GetContentCatalogTyped()
                .GetGearSetDefinitionsTyped();
            _test.True(
                gearSets.TryGetValue(BountySetId, out GearSetDefinition bountySet),
                "production content should publish the Bounty Hunter set"
            );
            if (bountySet == null)
                return;
            _test.Eq(
                bountySet.MinimumMainCharacterHighestProfessionRank,
                12,
                "Bounty Hunter acquisition should require main-character profession rank 12"
            );

            PartyState party = session.GetPartyState();
            PartyMemberState mainCharacter = party.GetMemberState(
                party.GetResolvedMainCharacterMemberId()
            );
            _test.True(mainCharacter?.progression != null, "fixture should expose the formal main character");
            if (mainCharacter?.progression == null)
                return;
            var primaryProfession = new UnitProfessionProgress
            {
                profession_id = "warrior",
                rank = 11,
            };
            mainCharacter.progression.SetProfessionProgress(primaryProfession);

            WorldUniqueEquipmentPoolState newSavePool = ReadSessionWorldData(session)
                ?.UniqueEquipmentPool;
            _test.True(newSavePool != null, "new save should own a typed unique pool");
            if (newSavePool == null)
                return;
            HashSet<StringName> bountyItemIds = bountySet.MemberItemIds.ToHashSet();
            EquipmentInstanceState[] bountyInstances = newSavePool.SnapshotInstances()
                .Where(instance => bountyItemIds.Contains(instance.item_id))
                .ToArray();
            _test.Eq(bountyInstances.Length, 10, "new save should mint all ten Bounty instances");
            _test.Eq(
                bountyInstances.Select(instance => instance.item_id).Distinct().Count(),
                10,
                "each Bounty member should be minted exactly once"
            );

            party.gold = 1_000_000;
            mainCharacter.progression.unit_base_attributes.custom_stats[
                PartyWarehouseService.StorageSpaceAttributeId
            ] = 100;
            runtime = new GameRuntimeFacade();
            runtime.Setup(session);
            TestRuleIdentityAndRankSource(party, mainCharacter, primaryProfession, bountySet);
            TestShopAssignmentAndPurchase(
                runtime,
                party,
                mainCharacter,
                primaryProfession,
                bountyInstances,
                bountySet,
                gearSets,
                session.GetItemDefsTyped(),
                session.GetTraitDefsTyped()
            );
            TestSpecifiedAndRandomLoot(
                runtime,
                mainCharacter,
                primaryProfession,
                bountyInstances
            );

            runtime.Dispose();
            runtime = null;
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            Cleanup(() => runtime?.Dispose());
            Cleanup(() =>
            {
                if (session?.HasActiveWorld() == true)
                    session.UnloadActiveWorld();
            });
            Cleanup(() => session?.Dispose());
            Cleanup(() =>
                GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(
                    TempName,
                    ownedDirectory
                )
            );
            RequestTestExit(_test.Finish("Bounty Hunter acquisition gate regression"));
        }

        void Cleanup(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                _test.Fail($"Acquisition fixture cleanup failed: {exception}");
            }
        }
    }

    private void TestRuleIdentityAndRankSource(
        PartyState party,
        PartyMemberState mainCharacter,
        UnitProfessionProgress primaryProfession,
        GearSetDefinition bountySet
    )
    {
        primaryProfession.rank = 11;
        mainCharacter.progression.character_level = 20;
        var secondaryProfession = new UnitProfessionProgress
        {
            profession_id = "acquisition_gate_secondary_fixture",
            rank = 1,
        };
        mainCharacter.progression.SetProfessionProgress(secondaryProfession);
        PartyMemberState teammate = party.GetMemberStates()
            .FirstOrDefault(member => member.member_id != mainCharacter.member_id);
        UnitProfessionProgress teammateProfession = teammate?.progression?.ProfessionsTyped.Values
            .FirstOrDefault();
        if (teammateProfession != null)
            teammateProfession.rank = 20;

        WorldUniqueEquipmentAcquisitionGateResult locked =
            WorldUniqueEquipmentAcquisitionRules.Evaluate(
                bountySet.MemberItemIds[0],
                party,
                new Dictionary<StringName, GearSetDefinition>
                {
                    [bountySet.GearSetId] = bountySet,
                },
                new[] { bountySet.GearSetId }
            );
        _test.False(
            locked.Satisfied,
            "character level, teammate rank, and summed profession ranks must not unlock the gate"
        );
        _test.False(
            WorldUniqueEquipmentAcquisitionRules.Evaluate(
                bountySet.MemberItemIds[0],
                party,
                null,
                new[] { bountySet.GearSetId }
            ).Satisfied,
            "missing authoritative gear-set catalog must fail closed"
        );
        _test.False(
            WorldUniqueEquipmentAcquisitionRules.Evaluate(
                bountySet.MemberItemIds[0],
                party,
                new Dictionary<StringName, GearSetDefinition>
                {
                    [bountySet.GearSetId] = bountySet,
                },
                null
            ).Satisfied,
            "missing authoritative registered-set list must fail closed"
        );
        _test.Eq(locked.ActualHighestProfessionRank, 11, "gate should read the main character only");
        mainCharacter.progression.RemoveProfessionProgress(
            secondaryProfession.profession_id
        );

        primaryProfession.rank = 12;
        WorldUniqueEquipmentAcquisitionGateResult unlocked =
            WorldUniqueEquipmentAcquisitionRules.Evaluate(
                bountySet.MemberItemIds[0],
                party,
                new Dictionary<StringName, GearSetDefinition>
                {
                    [bountySet.GearSetId] = bountySet,
                },
                new[] { bountySet.GearSetId }
            );
        _test.True(unlocked.Satisfied, "one main-character profession at rank 12 should unlock acquisition");
    }

    private void TestShopAssignmentAndPurchase(
        GameRuntimeFacade runtime,
        PartyState party,
        PartyMemberState mainCharacter,
        UnitProfessionProgress primaryProfession,
        IReadOnlyList<EquipmentInstanceState> bountyInstances,
        GearSetDefinition bountySet,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets,
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs,
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs
    )
    {
        WorldUniqueEquipmentPoolState pool = CreateBountyOnlyPool(bountyInstances);
        var shopDefinition = new SettlementShopDefinition(
            "service_bounty_gate_test",
            "bounty_gate_shop",
            "Gate Shop",
            1,
            Array.Empty<SettlementShopItemDefinition>(),
            Array.Empty<SettlementShopItemDefinition>(),
            0,
            100,
            10000
        );
        using var shop = new SettlementShopService(
            new Dictionary<StringName, SettlementShopDefinition>
            {
                [shopDefinition.InteractionScriptId] = shopDefinition,
            }
        );
        shop.SetUniqueOfferRollRangeForTesting((minimum, _) => minimum);
        using var settlementRecord = new GDictionary
        {
            ["settlement_id"] = "bounty_gate_settlement",
            ["display_name"] = "Gate Settlement",
        };

        primaryProfession.rank = 11;
        SettlementShopWindowBuildResult lockedWindow = shop.BuildWindowDataTyped(
            shopDefinition.InteractionScriptId,
            settlementRecord,
            EmptySettlementState(),
            1,
            "",
            itemDefs,
            runtime.GetPartyWarehouseService(),
            party.GetGold(),
            traitDefs,
            pool,
            party,
            gearSets,
            new[] { bountySet.GearSetId }
        );
        _test.Eq(
            pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop),
            0,
            "locked Bounty instances should remain sealed in reserve during shop assignment"
        );
        _test.True(lockedWindow.StateChanged, "shop refresh should still complete while gated items are sealed");

        primaryProfession.rank = 12;
        SettlementShopWindowBuildResult unlockedWindow = shop.BuildWindowDataTyped(
            shopDefinition.InteractionScriptId,
            settlementRecord,
            EmptySettlementState(),
            2,
            "",
            itemDefs,
            runtime.GetPartyWarehouseService(),
            party.GetGold(),
            traitDefs,
            pool,
            party,
            gearSets,
            new[] { bountySet.GearSetId }
        );
        _test.Eq(
            pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop),
            1,
            "rank 12 should allow one Bounty reserve instance into the shop"
        );
        StringName offeredItemId = "";
        StringName offeredInstanceId = "";
        foreach (StringName itemId in bountySet.MemberItemIds)
        {
            if (pool.TryGetShopOffer(
                "bounty_gate_settlement",
                shopDefinition.ShopId,
                itemId,
                out StringName instanceId
            ))
            {
                offeredItemId = itemId;
                offeredInstanceId = instanceId;
                break;
            }
        }
        _test.True(offeredItemId != "" && offeredInstanceId != "", "shop should hold the original Bounty instance");

        primaryProfession.rank = 11;
        SettlementShopTradeResult lockedPurchase = shop.BuyTyped(
            shopDefinition.InteractionScriptId,
            unlockedWindow.UpdatedSettlementState,
            2,
            itemDefs,
            runtime.GetPartyWarehouseService(),
            party,
            offeredItemId,
            1,
            pool,
            "bounty_gate_settlement",
            gearSets,
            new[] { bountySet.GearSetId }
        );
        _test.False(lockedPurchase.Success, "purchase submission should recheck the current rank gate");
        _test.Eq(
            pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop),
            1,
            "rejected purchase should leave the same instance in shop custody"
        );

        primaryProfession.rank = 12;
        SettlementShopTradeResult purchase = shop.BuyTyped(
            shopDefinition.InteractionScriptId,
            unlockedWindow.UpdatedSettlementState,
            2,
            itemDefs,
            runtime.GetPartyWarehouseService(),
            party,
            offeredItemId,
            1,
            pool,
            "bounty_gate_settlement",
            gearSets,
            new[] { bountySet.GearSetId }
        );
        _test.True(purchase.Success, $"rank-12 purchase should succeed: {purchase.Message}");
        _test.True(
            party.warehouse_state.GetNonEmptyEquipmentInstancesTyped().Any(instance =>
                instance.instance_id == offeredInstanceId && instance.item_id == offeredItemId),
            "purchase should transfer the original stable instance into the warehouse"
        );
    }

    private void TestSpecifiedAndRandomLoot(
        GameRuntimeFacade runtime,
        PartyMemberState mainCharacter,
        UnitProfessionProgress primaryProfession,
        IReadOnlyList<EquipmentInstanceState> bountyInstances
    )
    {
        IGameRuntimeBattleLootCommitPort lootPort = runtime;
        StringName requestedItemId = bountyInstances[0].item_id;

        primaryProfession.rank = 11;
        mainCharacter.progression.character_level = 20;
        runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(
            CreateBountyOnlyPool(bountyInstances)
        );
        _test.True(
            lootPort.TryRollBattleLootEquipment(
                requestedItemId,
                1,
                0,
                out IReadOnlyList<EquipmentInstanceState> lockedSpecified
            ),
            "specified unique loot resolution should complete while gated"
        );
        _test.Eq(lockedSpecified.Count, 0, "specified Bounty loot should remain sealed below rank 12");

        runtime.SetUniqueEquipmentDropRollRangeForTesting((minimum, maximum) =>
            minimum == 1 && maximum == 100 ? 1 : minimum
        );
        _test.True(
            lootPort.TryRollBattleLootEquipment(
                "bronze_sword",
                1,
                0,
                out IReadOnlyList<EquipmentInstanceState> lockedRandom
            ),
            "random equipment loot should resolve when all unique reserves are gated"
        );
        _test.True(
            lockedRandom.Count == 1 && lockedRandom[0].item_id == new StringName("bronze_sword"),
            "gated unique reserves should not replace the ordinary random drop"
        );

        primaryProfession.rank = 12;
        runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(
            CreateBountyOnlyPool(bountyInstances)
        );
        _test.True(
            lootPort.TryRollBattleLootEquipment(
                "bronze_sword",
                1,
                0,
                out IReadOnlyList<EquipmentInstanceState> unlockedRandom
            ),
            "rank-12 random loot should resolve"
        );
        _test.True(
            unlockedRandom.Count == 1
                && bountyInstances.Any(instance =>
                    instance.instance_id == unlockedRandom[0].instance_id),
            "rank-12 random loot should transfer an original Bounty reserve instance"
        );

        runtime.GetActiveWorldRuntimeData().SetUniqueEquipmentPool(
            CreateBountyOnlyPool(bountyInstances)
        );
        _test.True(
            lootPort.TryRollBattleLootEquipment(
                requestedItemId,
                1,
                0,
                out IReadOnlyList<EquipmentInstanceState> unlockedSpecified
            ),
            "rank-12 specified unique loot should resolve"
        );
        _test.True(
            unlockedSpecified.Count == 1
                && unlockedSpecified[0].item_id == requestedItemId,
            "rank-12 specified loot should transfer the requested Bounty instance"
        );
    }

    private static WorldUniqueEquipmentPoolState CreateBountyOnlyPool(
        IEnumerable<EquipmentInstanceState> instances
    ) => WorldUniqueEquipmentPoolState.CreateNew(
        "bounty_hunter_gate_test_pool",
        instances.Select(instance => instance.DuplicateState())
    );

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
}
