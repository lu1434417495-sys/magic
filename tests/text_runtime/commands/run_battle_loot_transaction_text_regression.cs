using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_battle_loot_transaction_text_regression : LifecycleTestSceneTree
{
    private readonly record struct PendingStack(string EntryId, string ItemId, int Quantity);

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var runner = new GameTextCommandRunner();
        try
        {
            runner.initialize();
            TestExplicitSelectionSurvivesRejectionAndSaveFailure(runner);
            TestDefaultSelectionAndDuplicateConfirmation(runner);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected text loot transaction failure: {exception}");
        }
        finally
        {
            runner.Dispose(true);
            RequestTestExit(_test.Finish("Battle loot text transaction regression"));
        }
    }

    private void TestExplicitSelectionSurvivesRejectionAndSaveFailure(GameTextCommandRunner runner)
    {
        RunOk(runner, "game new test");
        RunOk(runner, "warehouse capacity 1");
        RunOk(runner, "warehouse add bronze_sword 1");
        GameSession session = runner.GetSession().GetGameSessionTyped();
        var warehouse = runner.GetSession().GetRuntimeFacadeTyped().GetWarehouseWindowDataTyped();
        string instanceId = warehouse.Snapshot.Entries
            .Single(entry => entry.ItemId == "bronze_sword").InstanceId.ToString();
        _test.True(instanceId.Length > 0, "The warehouse equipment should have an instance identity.");

        PendingStack loot = FinishEncounterAndReadPendingStack(runner);
        RunOk(runner, "expect warehouse bronze_sword == 1");
        RunOk(runner, $"expect warehouse {loot.ItemId} == 0");

        Reject(runner, $"loot confirm discard=bronze_sword:{instanceId}", RuntimeCommandCode.Failed);
        Reject(runner, $"loot confirm take={loot.EntryId}", RuntimeCommandCode.InvalidState);
        Reject(runner, $"loot confirm take={loot.EntryId} discard=bronze_sword:stale_instance", RuntimeCommandCode.InvalidState);
        AssertPendingLootIntact(runner, loot);

        string confirm = $"loot confirm take={loot.EntryId} discard=bronze_sword:{instanceId}";
        session.fail_payload_write = true;
        try
        {
            Reject(runner, confirm, RuntimeCommandCode.PersistenceFailure);
            AssertPendingLootIntact(runner, loot);
        }
        finally
        {
            session.fail_payload_write = false;
        }

        string saveId = session.GetActiveSaveId();
        RunOk(runner, $"game load {saveId}");
        AssertPendingLootIntact(runner, loot);
        RunOk(runner, confirm);
        RunOk(runner, "expect warehouse bronze_sword == 0");
        RunOk(runner, $"expect warehouse {loot.ItemId} == {loot.Quantity}");
        RunOk(runner, $"game load {saveId}");
        RunOk(runner, "expect warehouse bronze_sword == 0");
        RunOk(runner, $"expect warehouse {loot.ItemId} == {loot.Quantity}");
        Reject(runner, confirm, RuntimeCommandCode.InvalidState);
    }

    private void TestDefaultSelectionAndDuplicateConfirmation(GameTextCommandRunner runner)
    {
        RunOk(runner, "game new test");
        Reject(runner, "loot confirm", RuntimeCommandCode.InvalidState);
        RunOk(runner, "warehouse capacity 20");
        RunOk(runner, "warehouse add bronze_sword 1");
        PendingStack loot = FinishEncounterAndReadPendingStack(runner);
        RunOk(runner, $"expect list battle_loot.default_take_entry_ids contains {loot.EntryId}");
        RunOk(runner, $"expect warehouse {loot.ItemId} == 0");
        RunOk(runner, "loot confirm");
        Reject(runner, "loot confirm", RuntimeCommandCode.InvalidState);
        RunOk(runner, $"expect warehouse {loot.ItemId} == {loot.Quantity}");
        RunOk(runner, "expect warehouse bronze_sword == 1");
    }

    private PendingStack FinishEncounterAndReadPendingStack(GameTextCommandRunner runner)
    {
        RunOk(runner, "battle start settlement");
        RunOk(runner, "expect field battle.start_confirm_visible == true");
        RunOk(runner, "battle confirm");
        RunOk(runner, "battle finish player");
        RunOk(runner, "expect field battle.active == false");
        RunOk(runner, "expect window == battle_loot");
        PendingStack stack = ReadPendingStack(runner);
        _test.True(stack.Quantity > 0, "A victory should expose a positive pending stack quantity.");
        return stack;
    }

    private static PendingStack ReadPendingStack(GameTextCommandRunner runner)
    {
        using GameTextCommandResult snapshot = runner.ExecuteLine("snapshot");
        var loot = (IReadOnlyDictionary<string, object>)snapshot.SnapshotTyped["battle_loot"];
        var entries = (IReadOnlyList<object>)loot["entries"];
        IReadOnlyDictionary<string, object> entry = entries
            .Cast<IReadOnlyDictionary<string, object>>()
            .First(candidate => candidate["is_equipment"] is false);
        return new PendingStack((string)entry["entry_id"], (string)entry["item_id"], (int)entry["quantity"]);
    }

    private void AssertPendingLootIntact(GameTextCommandRunner runner, PendingStack loot)
    {
        RunOk(runner, "expect window == battle_loot");
        _test.Eq(ReadPendingStack(runner), loot, "The pending entry should keep its identity and quantity.");
        RunOk(runner, "expect warehouse bronze_sword == 1");
        RunOk(runner, $"expect warehouse {loot.ItemId} == 0");
    }

    private void RunOk(GameTextCommandRunner runner, string command)
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.True(result.ok, $"{command}: {result.message}");
    }

    private void Reject(GameTextCommandRunner runner, string command, RuntimeCommandCode expected)
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.False(result.ok, $"{command} should be rejected.");
        _test.Eq(result.code, expected, $"{command}: {result.message}");
    }
}
