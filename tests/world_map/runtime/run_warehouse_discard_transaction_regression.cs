using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_warehouse_discard_transaction_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestStageFailureRestoresPartyAndCheckpoint(false);
            TestStageFailureRestoresPartyAndCheckpoint(true);
            TestConsecutiveDiscardsPersistOnFlush();
        }
        catch (Exception ex) { _test.Fail($"Unexpected exception: {ex}"); }
        finally { RequestTestExit(_test.Finish("Warehouse discard transaction regression")); }
    }

    private void TestStageFailureRestoresPartyAndCheckpoint(bool discardAll)
    {
        GameTextCommandRunner runner = new();
        runner.initialize();
        try
        {
            _test.True(runner.ExecuteLine("game new test").ok, "创建测试世界。");
            GameSession session = runner.GetSession().GetGameSessionTyped();
            GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
            _test.True(runner.ExecuteLine("party open").ok, "打开队伍。");
            _test.True(runner.ExecuteLine("party warehouse").ok, "打开仓库。");
            _test.True(runtime.CommandWarehouseAddItemTyped("iron_ore", 3).Ok, "准备堆叠库存。");
            _test.True(runtime.CommandWarehouseAddItemTyped("bronze_sword", 2).Ok, "准备两个装备实例。");

            var instances = runtime.GetPartyState().warehouse_state.GetNonEmptyEquipmentInstancesTyped();
            EquipmentInstanceState first = null;
            EquipmentInstanceState second = null;
            foreach (EquipmentInstanceState instance in instances)
            {
                if (instance.item_id != new StringName("bronze_sword")) continue;
                if (first == null) first = instance;
                else { second = instance; break; }
            }
            _test.True(first != null && second != null, "两个装备实例存在。");
            if (first == null || second == null) return;
            first.current_durability = 17;
            var trait = TraitInstanceState.Create(
                new StringName($"{first.instance_id}_t01"), "sharp_edge",
                TraitSourceKind.EquipmentRoll, first.instance_id);
            trait.SetIntRoll("amount", 4);
            first.trait_instances.Add(trait);
            StringName firstId = first.instance_id;
            StringName secondId = second.instance_id;
            StringName selected = runtime.GetPartySelectedMemberId();

            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.discard_fixture"), Error.Ok,
                "合法词条和实例先通过正式保存。");
            PartyState previousParty = runtime.GetPartyState();
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "重载使运行时旧队伍图退役。");
            PartyState loadedParty = session.GetPartyState();
            _test.False(ReferenceEquals(previousParty, loadedParty), "读档替换会话队伍图。");
            runtime._world_map_data_context.SetWorldStep(31);
            using (var worldLease = session.GetWorldDataLease())
            {
                worldLease.Value["world_step"] = 47;
                _test.Eq((Error)session.SetWorldData(WorldRuntimeData.FromDictionary(worldLease.Value)), Error.Ok, "设置独立会话世界步。");
            }
            session.QueuePostDecodeSave("discard.checkpoint");
            session.SetPlayerCoord(session.GetPlayerCoord() + Vector2I.Right);
            session.SetBattleSaveLock(true);
            _test.Eq((Error)session.FlushGameState(), Error.Busy, "保存锁建立可观察错误状态。");
            SaveStatus beforeStatus = CaptureStatus(session);

            var sink = new RecordingSink();
            bool console = GameLog.IsConsoleOutputEnabled;
            RuntimeCommandResult result;
            try
            {
                GameLog.AddSink(sink);
                GameLog.IsConsoleOutputEnabled = false;
                result = discardAll
                    ? runtime.CommandWarehouseDiscardAllTyped("iron_ore")
                    : runtime.CommandWarehouseDiscardOneTyped("bronze_sword", firstId);
            }
            finally
            {
                GameLog.IsConsoleOutputEnabled = console;
                GameLog.RemoveSink(sink);
            }
            _test.False(result.Ok, "stage 失败应拒绝丢弃。");
            _test.Eq(result.Code, RuntimeCommandCode.PersistenceFailure, "失败应明确报告暂存失败。");
            _test.True(sink.Has("session.party.retired_graph"), "失败来自真实退役队伍图检查。");
            _test.False(sink.HasUnexpectedErrors(), "故障注入期间不应隐藏其他错误。");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("iron_ore"), 3, "失败保留堆叠库存。");
            EquipmentInstanceState restored = runtime.GetPartyWarehouseService().GetEquipmentInstanceById(firstId, "bronze_sword");
            _test.True(restored != null, "被选中的实例应恢复。");
            _test.True(runtime.GetPartyWarehouseService().GetEquipmentInstanceById(secondId, "bronze_sword") != null, "另一实例应保留。");
            if (restored != null)
            {
                _test.Eq(restored.current_durability, 17, "恢复实例耐久。");
                _test.Eq(restored.trait_instances.Count, 1, "恢复实例词条。");
                if (restored.trait_instances.Count > 0)
                    _test.Eq(restored.trait_instances[0].GetIntRoll("amount"), 4, "恢复词条数值。");
            }
            _test.True(ReferenceEquals(runtime.GetPartyState(), session.GetPartyState()), "运行时与会话重绑同一队伍。");
            _test.Eq(runtime.GetPartySelectedMemberId(), selected, "恢复选中成员。");
            _test.Eq(runtime.GetWorldStep(), 31, "运行时世界步不被覆盖。");
            using (var worldLease = session.GetWorldDataLease())
                _test.Eq(worldLease.Value["world_step"].AsInt32(), 47, "会话世界步不被覆盖。");
            _test.True(session.IsBattleSaveLocked(), "恢复保存锁。");
            _test.True(session.HasPendingSave(), "恢复 pending dirty。");
            SaveStatus afterStatus = CaptureStatus(session);
            _test.Eq(afterStatus, beforeStatus, "回滚应完整恢复保存状态和全部 scopes/reasons。");
            using (var status = session.GetSaveStatusLease())
            {
                _test.Eq((Error)status.Value["last_error"].AsInt32(), Error.Busy, "恢复保存错误。");
                _test.Eq(status.Value["last_error_reason"].AsString(), "flush_game_state", "恢复错误来源。");
                _test.True(status.Value["post_decode_save_pending"].AsBool(), "恢复解码后待保存标记。");
                _test.True(Contains(status.Value["dirty_scopes"], "player_coord"), "恢复原有 dirty scope。");
                _test.True(Contains(status.Value["post_decode_save_reasons"], "discard.checkpoint"), "恢复解码后保存原因。");
            }
            try
            {
                GameLog.AddSink(sink);
                GameLog.IsConsoleOutputEnabled = false;
                _test.Eq((Error)session.SetPartyState(loadedParty), Error.InvalidData, "回滚替换的会话队伍图也应退役。");
            }
            finally
            {
                GameLog.IsConsoleOutputEnabled = console;
                GameLog.RemoveSink(sink);
            }
            _test.False(sink.HasUnexpectedErrors(), "旧图写回拒绝期间不应隐藏其他错误。");
            session.SetBattleSaveLock(false);
            GameSession other = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            try
            {
                PartyState before = other.GetPartyState();
                bool pending = other.HasPendingSave();
                bool rejected = false;
                try { other.RestorePartyStateForRollback(session.GetPartyState().DuplicateState(), session.CaptureRuntimeSaveCheckpoint()); }
                catch (InvalidOperationException) { rejected = true; }
                _test.True(rejected, "跨会话 checkpoint 应被拒绝。");
                _test.True(ReferenceEquals(before, other.GetPartyState()), "拒绝前不得替换队伍。");
                _test.Eq(other.HasPendingSave(), pending, "拒绝前不得修改 dirty 状态。");
            }
            finally { other.Free(); }
        }
        finally { runner.Dispose(true); }
    }

    private void TestConsecutiveDiscardsPersistOnFlush()
    {
        GameTextCommandRunner runner = new();
        runner.initialize();
        try
        {
            _test.True(runner.ExecuteLine("game new test").ok, "创建连续丢弃测试世界。");
            GameSession session = runner.GetSession().GetGameSessionTyped();
            GameRuntimeFacade runtime = runner.GetSession().GetRuntimeFacadeTyped();
            _test.True(runner.ExecuteLine("party open").ok, "打开队伍。");
            _test.True(runner.ExecuteLine("party warehouse").ok, "打开仓库。");
            _test.True(runtime.CommandWarehouseAddItemTyped("iron_ore", 3).Ok, "准备连续丢弃库存。");
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.discard_baseline"), Error.Ok, "保存初始库存。");
            session.fail_payload_write = true;
            _test.True(runtime.CommandWarehouseDiscardOneTyped("iron_ore", "").Ok, "连续丢弃一件成功。");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("iron_ore"), 2, "丢弃一件后的库存。");
            _test.True(runtime.CommandWarehouseDiscardAllTyped("iron_ore").Ok, "连续丢弃全部成功。");
            _test.Eq(runtime.GetPartyWarehouseService().CountItem("iron_ore"), 0, "丢弃全部后的库存。");
            _test.True(session.HasPendingSave(), "丢弃只 stage。");
            session.fail_payload_write = false;
            GameSession diskReader = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            try
            {
                _test.Eq((Error)diskReader.LoadSave(session.GetActiveSaveId()), Error.Ok, "读取丢弃前磁盘状态。");
                _test.Eq(CountOre(diskReader.GetPartyState()), 3, "flush 前磁盘库存保持原样。");
            }
            finally { diskReader.Free(); }
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.discard_flush"), Error.Ok, "最终 flush 成功。");
            _test.False(session.HasPendingSave(), "flush 清除 pending。");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok, "重新读档。");
            _test.Eq(CountOre(session.GetPartyState()), 0, "磁盘保存连续丢弃结果。");
            runtime.SetPartyState(session.GetPartyState());
        }
        finally { runner.Dispose(true); }
    }

    private static int CountOre(PartyState party)
    {
        int count = 0;
        foreach (WarehouseStackState stack in party.warehouse_state.GetNonEmptyStacksTyped())
            if (stack.item_id == new StringName("iron_ore")) count += stack.quantity;
        return count;
    }

    private static bool Contains(Variant value, string expected)
    {
        foreach (Variant entry in value.AsGodotArray())
            if (entry.AsString() == expected) return true;
        return false;
    }

    private readonly record struct SaveStatus(
        bool Pending, bool Locked, int Error, string ErrorReason, bool PostDecodePending,
        string DirtyScopes, string PostDecodeReasons);

    private static SaveStatus CaptureStatus(GameSession session)
    {
        using var lease = session.GetSaveStatusLease();
        GDictionary status = lease.Value;
        return new SaveStatus(
            status["has_pending_save"].AsBool(), status["battle_save_locked"].AsBool(),
            status["last_error"].AsInt32(), status["last_error_reason"].AsString(),
            status["post_decode_save_pending"].AsBool(),
            JoinArray(status["dirty_scopes"]), JoinArray(status["post_decode_save_reasons"]));
    }

    private static string JoinArray(Variant value)
    {
        var entries = new List<string>();
        foreach (Variant entry in value.AsGodotArray()) entries.Add(entry.AsString());
        return string.Join("\u001f", entries);
    }

    private sealed class RecordingSink : IGameLogSink
    {
        private readonly List<GameLogRecord> _records = new();
        public void Write(GameLogRecord record) => _records.Add(record);
        public bool Has(string eventId) => _records.Exists(record => record.EventId == eventId);
        public bool HasUnexpectedErrors() => _records.Exists(record =>
            record.Level >= GameLogLevel.Error && record.EventId != "session.party.retired_graph");
    }
}
