using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_dawn_paladin_acquisition_regression : LifecycleTestSceneTree
{
    private const string TempTestName = "dawn-paladin-acquisition";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        string ownedSaveDirectory = null;
        try
        {
            IReadOnlyList<StringName> registered = GameSessionTestFactory.GetProcessSnapshot().WorldUniqueGearSetIds;
            _test.True(registered.Contains(new StringName("dawn_paladin_set")), "Dawn set is explicitly registered for new-world unique pool initialization.");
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
            _test.Eq(createError, Error.Ok, "New save should initialize the unique equipment pool from the process snapshot.");
            if (createError != Error.Ok)
                return;

            WorldRuntimeData worldData = ReadSessionWorldData(session);
            WorldUniqueEquipmentPoolState pool = worldData?.UniqueEquipmentPool;
            _test.True(pool != null, "New save exposes its initialized world-unique pool.");
            if (pool == null)
                return;

            GearSetDefinition set = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped()["dawn_paladin_set"];
            var gearSets = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = session.GetItemDefsTyped();
            int registeredMemberCount = registered
                .Where(setId => gearSets.ContainsKey(setId))
                .Sum(setId => gearSets[setId].MemberItemIds.Count(itemId =>
                    itemDefs.TryGetValue(itemId, out ItemDefinition item)
                    && WorldUniqueEquipmentContentRules.IsWorldUniqueEquipment(item)));
            var expected = new HashSet<StringName>(set.MemberItemIds);
            var dawnInstances = pool.SnapshotInstances().Where(instance => expected.Contains(instance.item_id)).ToArray();
            _test.Eq(dawnInstances.Length, 10, "The shared pool contains all ten Dawn unique instances at new-world creation.");
            _test.Eq(dawnInstances.Select(instance => instance.item_id).Distinct().Count(), 10, "Each Dawn member is minted exactly once.");
            _test.Eq(dawnInstances.Select(instance => instance.instance_id).Distinct().Count(), 10, "Each Dawn instance has a unique instance id.");
            _test.True(dawnInstances.All(instance => instance.rarity == (int)EquipmentInstanceState.RarityTier.LEGENDARY), "Every Dawn member is minted as legendary.");
            _test.True(dawnInstances.All(instance => instance.current_durability == 200), "Every Dawn member starts at 200 durability.");
            _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve), pool.RemainingInstanceCount,
                "All minted unique gear initially remains eligible in the shared reserve.");

            // Pick a known Dawn instance by its actual ordinal in the initialized shared reserve.
            EquipmentInstanceState original = dawnInstances[0];
            EquipmentInstanceState[] reserveBeforeTransfer = pool.SnapshotInstances().ToArray();
            int originalOrdinal = Array.FindIndex(
                reserveBeforeTransfer,
                instance => instance.instance_id == original.instance_id
            );
            _test.True(originalOrdinal >= 0, "The selected Dawn instance remains in the shared reserve.");
            bool assigned = pool.TryAssignRandomReserveToShop("dawn_test_settlement", "dawn_test_shop", (_, _) => originalOrdinal,
                out StringName pickedItem, out StringName pickedInstance);
            _test.True(assigned, "A random reserve selection should transfer one eligible instance to shop location.");
            if (!assigned)
                return;
            _test.Eq(pickedItem, original.item_id, "The snapshot ordinal selects the intended Dawn member.");
            _test.Eq(pickedInstance, original.instance_id, "Random transfer preserves the intended Dawn instance identity.");
            _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Shop), 1, "Random selection creates one shop location reference.");
            bool found = pool.TryGetShopOffer("dawn_test_settlement", "dawn_test_shop", pickedItem, out StringName offerInstance);
            _test.True(found, "The selected random instance is queryable as a shop offer.");
            _test.Eq(offerInstance, pickedInstance, "Shop offer retains the minted instance identity.");
            bool taken = pool.TryTakeShopOffer("dawn_test_settlement", "dawn_test_shop", pickedItem, out EquipmentInstanceState transfer);
            _test.True(taken, "Shop transfer takes the selected unique instance.");
            _test.Eq(transfer?.instance_id ?? "", pickedInstance, "Transferred item is the original pool instance.");
            _test.Eq(pool.RemainingInstanceCount, registeredMemberCount - 1,
                "Taking an offer removes exactly one pool-owned copy.");
            _test.True(pool.TryReturnToReserve(transfer), "An explicitly returned original instance may re-enter the shared pool.");
            _test.False(pool.TryReturnToReserve(transfer), "The same instance id cannot be inserted into the pool twice.");
            _test.Eq(pool.SnapshotInstances().Count(instance => instance.instance_id == pickedInstance), 1,
                "A returned instance has exactly one pool copy.");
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
                _test.Fail($"Dawn isolated save cleanup failed: {cleanupException}");
            }
            RequestTestExit(_test.Finish("Dawn Paladin unique acquisition regression"));
        }
    }

    private static WorldRuntimeData ReadSessionWorldData(GameSession session)
    {
        using GodotProjectionLease<GDictionary> lease = session.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(lease.Value);
    }
}
