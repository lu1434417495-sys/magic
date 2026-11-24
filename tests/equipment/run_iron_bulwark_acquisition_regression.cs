using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_iron_bulwark_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempTestName = "iron-bulwark-acquisition";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        string ownedSaveDirectory = null;
        try
        {
            StringName setId = "iron_bulwark_set";
            IReadOnlyList<StringName> registered = GameSessionTestFactory.GetProcessSnapshot().WorldUniqueGearSetIds;
            _test.True(registered.Contains(setId), "铁壁套装应显式注册到新世界唯一装备池。");
            _test.True(registered.Contains(new StringName("dawn_paladin_set")), "新增铁壁套装时应保留既有黎明套装注册。");

            GameSessionPersistenceOptions persistenceOptions =
                GameSessionTestFactory.CreateAbsoluteTempPersistenceOptions(
                    TempTestName,
                    out ownedSaveDirectory
                );
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
                this,
                persistenceOptions
            );
            session.SetRandomStartingSkillSelectorForTests(_ => "mage_arcane_missile");
            Error createError = (Error)session.CreateNewSave("test");
            _test.Eq(createError, Error.Ok, "新存档应通过正式初始化路径创建世界唯一池。");
            if (createError != Error.Ok)
                return;

            WorldRuntimeData world = ReadSessionWorldData(session);
            WorldUniqueEquipmentPoolState pool = world?.UniqueEquipmentPool;
            _test.True(pool != null, "新存档应暴露已初始化的世界唯一装备池。");
            if (pool == null)
                return;

            IReadOnlyDictionary<StringName, GearSetDefinition> sets =
                session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = session.GetItemDefsTyped();
            GearSetDefinition set = sets[setId];
            int registeredMemberCount = registered.Where(sets.ContainsKey).Sum(id =>
                sets[id].MemberItemIds.Count(itemId =>
                    itemDefs.TryGetValue(itemId, out ItemDefinition item)
                    && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(item)));
            var expected = new HashSet<StringName>(set.MemberItemIds);
            EquipmentInstanceState[] instances = pool.SnapshotInstances()
                .Where(instance => expected.Contains(instance.item_id))
                .ToArray();
            _test.Eq(instances.Length, 10, "新世界唯一池应铸造全部十件铁壁装备。");
            _test.Eq(instances.Select(instance => instance.item_id).Distinct().Count(), 10, "每个铁壁物品ID应只铸造一次。");
            _test.Eq(instances.Select(instance => instance.instance_id).Distinct().Count(), 10, "十件铁壁装备应具有互不相同的实例ID。");
            _test.True(instances.All(instance => instance.rarity == (int)EquipmentInstanceState.RarityTier.LEGENDARY),
                "铁壁世界唯一装备应全部铸造为传奇品质。");
            _test.True(instances.All(instance => instance.current_durability == 200),
                "铁壁传奇装备初始耐久应全部为200。");
            _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve), pool.RemainingInstanceCount,
                "铸造后的铁壁装备应先位于共享储备池并参与随机分配。");

            EquipmentInstanceState original = instances[0];
            EquipmentInstanceState[] reserveBeforeTransfer = pool.SnapshotInstances().ToArray();
            int originalOrdinal = Array.FindIndex(
                reserveBeforeTransfer,
                instance => instance.instance_id == original.instance_id
            );
            _test.True(originalOrdinal >= 0, "待转移的铁壁原实例应位于共享储备池。");
            bool assigned = pool.TryAssignRandomReserveToShop(
                "iron_bulwark_test_settlement",
                "iron_bulwark_test_shop",
                (_, _) => originalOrdinal,
                out StringName pickedItem,
                out StringName pickedInstance
            );
            _test.True(assigned, "共享储备池的正式随机路径应能分配一个物品到商店。");
            if (!assigned)
                return;
            _test.Eq(pickedItem, original.item_id, "按共享储备池快照序号应命中指定铁壁成员。");
            _test.Eq(pickedInstance, original.instance_id, "随机转移应保留指定铁壁实例身份。");
            _test.True(pool.TryGetShopOffer("iron_bulwark_test_settlement", "iron_bulwark_test_shop", pickedItem, out StringName offerInstance),
                "随机分配的铁壁物品应可通过正式商店报价查询。");
            _test.Eq(offerInstance, pickedInstance, "商店报价应保留世界唯一实例身份。");
            _test.True(pool.TryTakeShopOffer("iron_bulwark_test_settlement", "iron_bulwark_test_shop", pickedItem,
                out EquipmentInstanceState transfer), "正式购买转移应能取出该铁壁实例。");
            _test.Eq(transfer?.instance_id ?? "", pickedInstance, "购买转移应返回原始世界唯一实例。");
            _test.Eq(pool.RemainingInstanceCount, registeredMemberCount - 1, "取走一个报价后池中应只减少一个实例。");
            _test.True(pool.TryReturnToReserve(transfer), "原始铁壁实例应能通过正式路径退回储备池。");
            _test.False(pool.TryReturnToReserve(transfer), "同一铁壁实例ID不得重复放回世界唯一池。");
            _test.Eq(pool.SnapshotInstances().Count(instance => instance.instance_id == pickedInstance), 1,
                "退回后世界唯一池中仍应只有一个该实例。");
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            try
            {
                try
                {
                    if (session?.HasActiveWorld() == true)
                        session.UnloadActiveWorld();
                }
                finally
                {
                    try
                    {
                        session?.Dispose();
                    }
                    finally
                    {
                        GameSessionTestFactory.DeleteAbsoluteTempPersistenceDirectory(
                            TempTestName,
                            ownedSaveDirectory
                        );
                    }
                }
            }
            catch (Exception cleanupException)
            {
                _test.Fail($"铁壁隔离存档清理失败：{cleanupException}");
            }
            RequestTestExit(_test.Finish("Iron Bulwark unique acquisition regression"));
        }
    }

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<GDictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
