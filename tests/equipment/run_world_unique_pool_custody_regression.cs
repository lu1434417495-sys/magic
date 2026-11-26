using System;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_world_unique_pool_custody_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestPoolRejectsInvalidInitialIdentities();
            TestShopReservationAndRollbackPreserveCustody();
            TestSaveRejectsInvalidCustodyRows();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected unique pool custody exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("World unique pool custody regression"));
        }
    }

    private void TestPoolRejectsInvalidInitialIdentities()
    {
        var first = EquipmentInstanceState.CreateInstance("ring", "eq_000001");
        var sameInstance = EquipmentInstanceState.CreateInstance("cloak", "eq_000001");
        var sameItem = EquipmentInstanceState.CreateInstance("ring", "eq_000002");
        _test.True(WorldUniqueEquipmentPoolState.CreateNew(" ", new[] { first }) == null, "A new pool needs an identity");
        _test.True(WorldUniqueEquipmentPoolState.CreateNew("pool", Array.Empty<EquipmentInstanceState>()) == null,
            "A newly minted pool needs a generation result");
        _test.True(WorldUniqueEquipmentPoolState.CreateNew("pool", new EquipmentInstanceState[] { null }) == null,
            "Null cannot represent a unique instance");
        _test.True(WorldUniqueEquipmentPoolState.CreateNew("pool", new[] { EquipmentInstanceState.CreateTransientInstance("ring") }) == null,
            "Transient instances cannot own a persistent slot");
        _test.True(WorldUniqueEquipmentPoolState.CreateNew("pool", new[] { first, sameInstance }) == null,
            "Two items cannot share one minted instance ID");
        _test.True(WorldUniqueEquipmentPoolState.CreateNew("pool", new[] { first, sameItem }) == null,
            "New generation rejects duplicate copies of the unique item");
    }

    private void TestShopReservationAndRollbackPreserveCustody()
    {
        var pool = BuildPool();
        _test.False(pool.TryAssignRandomReserveToShop("port", "", (_, max) => max, out _, out _),
            "A shop allocation needs both location IDs");
        _test.False(pool.TryAssignRandomReserveToShop("port", "guild", null, out _, out _),
            "An absent roll cannot transfer reserve custody");
        _test.False(pool.TryTakeRandomReserve((_, max) => max, _ => false, out _), "Ineligible originals stay in reserve");
        _test.Eq(pool.CountAtLocation(WorldUniqueEquipmentLocationKind.Reserve), 2, "Rejected allocations leave both originals in reserve");

        _test.True(pool.TryAssignRandomReserveToShop(" port ", " guild ", (_, max) => max,
                null, instance => instance.item_id == "cloak" ? 3 : 0, out StringName itemId, out StringName instanceId),
            "Weight-zero entries are excluded and the selected original enters the shop");
        _test.Eq(itemId.ToString(), "cloak", "The allocation excludes the zero-weight ring");
        _test.False(pool.TryPeekShopOffer("port", "other_shop", "cloak", out _), "Unrelated shop cannot access the offer");
        _test.True(pool.TryPeekShopOffer("port", "guild", "cloak", out var copy), "The assigned shop can inspect the offer");
        int durability = copy.current_durability;
        copy.current_durability = 0;
        _test.Eq(pool.SnapshotShopOffers("port", "guild")[0].current_durability, durability,
            "Editing an inspection result cannot change original durability");

        var checkpoint = pool.DuplicateState();
        _test.Eq(pool.ReturnShopOffers("port", "guild", _ => false), 0, "Refresh policy can retain the original shop offer");
        _test.True(pool.TryTakeShopOffer("port", "guild", "cloak", out var original), "The shop can transfer its exact original");
        _test.False(pool.TryTakeShopOffer("port", "guild", "cloak", out _), "A transferred offer cannot be taken again");
        _test.False(pool.TryReturnToShop(original, "", "guild"), "Rollback needs a settlement");
        _test.True(pool.TryReturnToReserve(original), "The transfer can return the original to reserve");
        _test.False(pool.TryReturnToReserve(original), "The same instance cannot be returned twice");
        pool.RestoreFrom(checkpoint);
        _test.True(pool.TryGetShopOffer("port", "guild", "cloak", out StringName restored) && restored == instanceId,
            "Rollback restores original shop custody and instance identity");
        _test.False(pool.TryTakeReserveByItem("cloak", out _), "Shop-owned originals cannot be taken from reserve");
    }

    private void TestSaveRejectsInvalidCustodyRows()
    {
        var pool = BuildPool();
        _test.True(pool.TryAssignRandomReserveToShop("port", "guild", (_, max) => max, out _, out StringName expected),
            "Fixture has one reserve original and one shop offer");
        using var lease = RuntimePlainPayload.ProjectDictionaryLease(
            pool.BuildSaveSnapshotPlain(), "unique-pool-custody", LifetimeDomain.Request, "unique-pool-custody");
        GDictionary payload = lease.Value;
        var restored = WorldUniqueEquipmentPoolState.FromDictionary(payload);
        _test.True(restored != null && restored.TryGetShopOffer("port", "guild", "cloak", out StringName actual)
            && actual == expected, "Save round-trip preserves custody without minting another instance");
        using GArray entries = payload["entries"].AsGodotArray();
        using GDictionary reserve = entries[0].AsGodotDictionary();
        using GDictionary shop = entries[1].AsGodotDictionary();

        AssertInvalid(payload, "pool_id", "", "pool_id is required");
        AssertInvalid(payload, "entries", 1, "fields must exactly match");
        AssertInvalid(reserve, "location_kind", 1, "entries[0] fields must exactly match", payload);
        AssertInvalid(reserve, "location_kind", "warehouse", "entries[0] has invalid location_kind", payload);
        AssertInvalid(reserve, "settlement_id", "port", "entries[0] location fields are inconsistent", payload);
        AssertInvalid(reserve, "shop_id", "guild", "entries[0] location fields are inconsistent", payload);
        AssertInvalid(shop, "settlement_id", "", "entries[1] location fields are inconsistent", payload);
        AssertInvalid(shop, "shop_id", "", "entries[1] location fields are inconsistent", payload);
        AssertInvalid(shop, "equipment_instance", "eq_000002", "entries[1] fields must exactly match", payload);
        using GDictionary equipment = shop["equipment_instance"].AsGodotDictionary();
        AssertInvalid(equipment, "item_id", "", "entries[1] is invalid", payload);
        entries[1] = 1;
        _test.True(WorldUniqueEquipmentPoolState.GetPayloadValidationError(payload).Contains("entries[1] must be a Dictionary", StringComparison.Ordinal),
            "An invalid row reports its own index");
    }

    private void AssertInvalid(GDictionary target, string field, Variant replacement, string expected, GDictionary root = null)
    {
        Variant original = target[field];
        target[field] = replacement;
        string error = WorldUniqueEquipmentPoolState.GetPayloadValidationError(root ?? target);
        _test.True(error.Contains(expected, StringComparison.Ordinal), $"Invalid {field} reports '{expected}', got '{error}'");
        target[field] = original;
    }

    private static WorldUniqueEquipmentPoolState BuildPool() =>
        WorldUniqueEquipmentPoolState.CreateNew(" pool ", new[]
        {
            EquipmentInstanceState.CreateInstance("ring", "eq_000001"),
            EquipmentInstanceState.CreateInstance("cloak", "eq_000002"),
        });
}
