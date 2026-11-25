using System;
using System.Linq;
using Godot;

public partial class run_party_loadout_transaction_text_regression : LifecycleTestSceneTree
{
    private const string MemberId = "player_sword_01";
    private const string SwordId = "bronze_sword";
    private const string GreatswordId = "iron_greatsword";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        var runner = new GameTextCommandRunner();
        try
        {
            runner.initialize();
            TestInstanceSelectionAndCapacityRetry(runner);
        }
        catch (Exception exception)
        {
            _test.Fail($"队伍装备事务回归出现异常：{exception}");
        }
        finally
        {
            runner.Dispose(true);
            RequestTestExit(_test.Finish("Party loadout text transaction regression"));
        }
    }

    private void TestInstanceSelectionAndCapacityRetry(GameTextCommandRunner runner)
    {
        RunOk(runner, "game new test");
        RunOk(runner, "warehouse capacity 8");
        RunOk(runner, $"warehouse add {SwordId} 2");
        RunOk(runner, $"warehouse add {GreatswordId} 1");
        RunOk(runner, "warehouse add travel_ration 1");
        HeadlessGameTestSession session = runner.GetSession();
        GameRuntimeFacade runtime = session.GetRuntimeFacadeTyped();
        string[] swords = WarehouseInstanceIds(runtime, SwordId);
        string greatsword = WarehouseInstanceIds(runtime, GreatswordId).Single();
        _test.Eq(swords.Length, 2, "两把同款短剑应具有独立身份。");
        StringName mainHandBefore = Equipped(runtime).GetEquippedInstanceId("main_hand");

        Reject(runner, $"party equip no_such_member {SwordId}");
        Reject(runner, $"party equip {MemberId} no_such_item");
        Reject(runner, $"party equip {MemberId} travel_ration");
        Reject(runner, $"party equip {MemberId} leather_cap");
        Reject(runner, $"party equip {MemberId} {SwordId} main_hand");
        Reject(runner, $"party equip {MemberId} {SwordId} main_hand instance_id={greatsword}");
        Reject(runner, $"party equip {MemberId} {SwordId} main_hand instance_id=missing_instance");
        Reject(runner, $"party equip {MemberId} {SwordId} head instance_id={swords[0]}");
        _test.True(WarehouseInstanceIds(runtime, SwordId).SequenceEqual(swords), "所有拒绝均应保留两把短剑原实例。");
        _test.Eq(WarehouseInstanceIds(runtime, GreatswordId).Single(), greatsword, "错误的实例选择不应移除大剑。");
        _test.Eq(Equipped(runtime).GetEquippedInstanceId("main_hand"), mainHandBefore, "拒绝不会改变当前主手装备。");

        RunOk(runner, $"party equip {MemberId} {SwordId} main_hand instance_id={swords[1]}");
        _test.Eq(Equipped(runtime).GetEquippedInstanceId("main_hand").ToString(), swords[1], "装备选择应采用指定实例。");
        _test.True(WarehouseInstanceIds(runtime, SwordId).SequenceEqual(new[] { swords[0] }), "同款未选择的实例应留在共享仓库。");
        int used = runtime.GetWarehouseWindowDataTyped().Snapshot.UsedSlots;
        RunOk(runner, $"warehouse capacity {used}");
        Reject(runner, $"party unequip {MemberId} main_hand");
        _test.Eq(Equipped(runtime).GetEquippedInstanceId("main_hand").ToString(), swords[1], "满仓时卸装拒绝应保留已装备实例。");
        _test.True(WarehouseInstanceIds(runtime, SwordId).SequenceEqual(new[] { swords[0] }), "失败不能生成额外的装备实例。");

        RunOk(runner, "party open");
        RunOk(runner, "party warehouse");
        RunOk(runner, "warehouse discard-all travel_ration");
        RunOk(runner, $"party unequip {MemberId} main_hand");
        _test.True(WarehouseInstanceIds(runtime, SwordId).SequenceEqual(swords), "腾出容量后卸下的短剑应按原实例返回共享仓库。");
        Reject(runner, $"party unequip {MemberId} main_hand");
        Reject(runner, $"party unequip {MemberId} invalid_slot");
        RunOk(runner, $"party equip {MemberId} {GreatswordId} main_hand instance_id={greatsword}");
        AssertGreatswordLayout(runtime, greatsword, swords);

        string saveId = session.GetGameSessionTyped().GetActiveSaveId();
        RunOk(runner, $"game load {saveId}");
        AssertGreatswordLayout(session.GetRuntimeFacadeTyped(), greatsword, swords);
    }

    private void AssertGreatswordLayout(GameRuntimeFacade runtime, string greatsword, string[] swords)
    {
        EquipmentState equipped = Equipped(runtime);
        _test.Eq(equipped.GetEquippedInstanceId("main_hand").ToString(), greatsword, "主手应持有原始大剑实例。");
        _test.True(equipped.GetOccupiedSlotIdsForEntryTyped("main_hand").Contains(new StringName("off_hand")),
            "双手装备应保留副手占用关系。");
        _test.Eq(WarehouseInstanceIds(runtime, GreatswordId).Length, 0, "已装备大剑不应同时出现在仓库。");
        _test.True(WarehouseInstanceIds(runtime, SwordId).SequenceEqual(swords), "两把短剑都应保留在共享仓库。");
    }

    private static EquipmentState Equipped(GameRuntimeFacade runtime) =>
        runtime.GetPartyState().GetMemberState(MemberId).equipment_state;

    private static string[] WarehouseInstanceIds(GameRuntimeFacade runtime, string itemId) =>
        runtime.GetWarehouseWindowDataTyped().Snapshot.Entries
            .Where(entry => entry.ItemId == itemId && entry.HasEquipmentInstance)
            .Select(entry => entry.InstanceId.ToString())
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

    private void RunOk(GameTextCommandRunner runner, string command)
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.True(result.ok, $"{command}: {result.message}");
    }

    private void Reject(GameTextCommandRunner runner, string command)
    {
        using GameTextCommandResult result = runner.ExecuteLine(command);
        _test.False(result.ok, $"应拒绝命令 {command}。");
        _test.Eq(result.code, RuntimeCommandCode.InvalidState, $"{command}: {result.message}");
    }
}
