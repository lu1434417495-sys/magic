using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_vipers_kiss_acquisition_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "vipers_kiss_set";
    private const string TempTestName = "vipers-kiss-acquisition";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        string ownedSaveDirectory = null;
        try
        {
            IReadOnlyList<StringName> registered =
                GameSessionTestFactory.GetProcessSnapshot().WorldUniqueGearSetIds;
            _test.True(registered.Contains(SetId), "毒蛇之吻应显式注册到新世界唯一装备池。");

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

            IReadOnlyDictionary<StringName, GearSetDefinition> sets = session
                .GetContentCatalogTyped()
                .GetGearSetDefinitionsTyped();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = session.GetItemDefsTyped();
            GearSetDefinition set = sets[SetId];
            int registeredMemberCount = registered
                .Where(sets.ContainsKey)
                .Sum(id => sets[id].MemberItemIds.Count(itemId =>
                    itemDefs.TryGetValue(itemId, out ItemDefinition item)
                    && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(item)));
            var expected = new HashSet<StringName>(set.MemberItemIds);
            EquipmentInstanceState[] instances = pool.SnapshotInstances()
                .Where(instance => expected.Contains(instance.item_id))
                .ToArray();
            _test.Eq(instances.Length, 10, "新世界唯一池应铸造全部十件毒蛇之吻装备。");
            _test.Eq(instances.Select(instance => instance.item_id).Distinct().Count(), 10,
                "每个毒蛇之吻物品ID应只铸造一次。");
            _test.Eq(instances.Select(instance => instance.instance_id).Distinct().Count(), 10,
                "十件毒蛇之吻装备应具有互不相同的实例ID。");
            _test.True(instances.All(instance =>
                    instance.rarity == (int)EquipmentInstanceState.RarityTier.LEGENDARY),
                "毒蛇之吻世界唯一装备应全部铸造为传奇品质。");
            _test.True(instances.All(instance => instance.current_durability == 200),
                "毒蛇之吻传奇装备初始耐久应全部为200。");
            _test.Eq(
                pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve),
                pool.RemainingInstanceCount,
                "铸造后的毒蛇之吻装备应先位于共享储备池。"
            );

            EquipmentInstanceState original = instances[0];
            EquipmentInstanceState[] reserveBeforeTransfer = pool.SnapshotInstances().ToArray();
            int originalOrdinal = Array.FindIndex(
                reserveBeforeTransfer,
                instance => instance.instance_id == original.instance_id
            );
            _test.True(originalOrdinal >= 0, "待转移的毒蛇之吻原实例应位于共享储备池。");
            bool assigned = pool.TryAssignRandomReserveToShop(
                "vipers_kiss_test_settlement",
                "vipers_kiss_test_shop",
                (_, _) => originalOrdinal,
                out StringName pickedItem,
                out StringName pickedInstance
            );
            _test.True(assigned, "共享储备池的正式随机路径应能分配毒蛇之吻实例到商店。");
            if (!assigned)
                return;
            _test.Eq(pickedItem, original.item_id, "快照序号应选中指定毒蛇之吻成员。");
            _test.Eq(pickedInstance, original.instance_id, "商店分配应保留原世界唯一实例身份。");
            _test.True(
                pool.TryGetShopOffer(
                    "vipers_kiss_test_settlement",
                    "vipers_kiss_test_shop",
                    pickedItem,
                    out StringName offerInstance
                ),
                "随机分配的毒蛇之吻物品应可通过正式商店报价查询。"
            );
            _test.Eq(offerInstance, pickedInstance, "商店报价应引用原毒蛇之吻实例。");
            _test.True(
                pool.TryTakeShopOffer(
                    "vipers_kiss_test_settlement",
                    "vipers_kiss_test_shop",
                    pickedItem,
                    out EquipmentInstanceState transfer
                ),
                "正式购买转移应能取出毒蛇之吻原实例。"
            );
            _test.Eq(transfer?.instance_id ?? "", pickedInstance,
                "购买转移不得重铸毒蛇之吻实例ID。");
            _test.Eq(pool.RemainingInstanceCount, registeredMemberCount - 1,
                "取走一个报价后共享池应只减少一个实例。");
            _test.True(pool.TryReturnToReserve(transfer),
                "毒蛇之吻原实例应能通过正式路径退回储备池。");
            _test.False(pool.TryReturnToReserve(transfer),
                "同一毒蛇之吻实例ID不得重复放回世界唯一池。");
            _test.Eq(
                pool.SnapshotInstances().Count(instance => instance.instance_id == pickedInstance),
                1,
                "退回后世界唯一池中仍应只有一个该实例。"
            );

            string saveId = session.GetActiveSaveId();
            _test.Eq((Error)session.SetWorldData(world), Error.Ok,
                "退回后的毒蛇之吻唯一池应可写回session。");
            _test.Eq(
                (Error)session.CommitRuntimeState("vipers_kiss_unique_pool_round_trip"),
                Error.Ok,
                "毒蛇之吻唯一池应可提交到隔离存档。"
            );
            session.UnloadActiveWorld();
            _test.Eq((Error)session.LoadSave(saveId), Error.Ok,
                "毒蛇之吻唯一池存档应可重新加载。");

            WorldUniqueEquipmentPoolState reloadedPool = ReadSessionWorldData(session)
                ?.UniqueEquipmentPool;
            _test.True(reloadedPool != null, "重载后世界唯一装备池应继续存在。");
            EquipmentInstanceState reloaded = reloadedPool?.SnapshotInstances()
                .SingleOrDefault(instance => instance.instance_id == pickedInstance);
            _test.True(reloaded != null, "重载后应保留退回储备池的毒蛇之吻原实例。");
            _test.Eq(reloaded?.item_id ?? "", original.item_id,
                "重载后毒蛇之吻实例应保留原物品ID。");
            _test.Eq(reloaded?.rarity ?? -1,
                (int)EquipmentInstanceState.RarityTier.LEGENDARY,
                "重载后毒蛇之吻实例应保持传奇品质。");
            _test.Eq(reloaded?.current_durability ?? -1, 200,
                "重载后毒蛇之吻实例应保持200耐久。");
            _test.Eq(
                reloadedPool?.SnapshotInstances().Count(instance =>
                    instance.instance_id == pickedInstance) ?? 0,
                1,
                "存档往返后不得复制毒蛇之吻原实例。"
            );
            _test.Eq(reloadedPool?.RemainingInstanceCount ?? -1, registeredMemberCount,
                "退回实例的唯一池总数应在存档往返后保持完整。");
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
                _test.Fail($"毒蛇之吻隔离存档清理失败：{cleanupException}");
            }
            RequestTestExit(_test.Finish("Viper's Kiss acquisition regression"));
        }
    }

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<GDictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
