using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_game_session_transaction_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";
    private const string SaveIndexPath = "user://saves/index.dat";
    private const string IndexDegradedEventId =
        "session.save.index.degraded_after_payload_commit";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestSettersStageRuntimeWithoutDiskWrite();
        TestCommitRuntimeStatePersistsCompleteSnapshot();
        TestCommitFailureKeepsDirtyAndLastError();
        TestNewSaveKeepsPayloadCommitWhenIndexWriteFails();
        TestExistingSaveKeepsPayloadCommitWhenIndexWriteFails();
        TestUnloadCommitsPendingRuntimeState();
        TestReloadRetiresPreviousPartyGraph();
        TestSessionOwnsReusableSaveCheckpoint();

        RequestTestExit(_test.Finish("GameSession transaction regression"));
    }

    private void TestSettersStageRuntimeWithoutDiskWrite()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "事务 setter 回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
            {
                return;
            }

            Dictionary<string, object> originalPayload = ReadActiveSavePayload(gameSession);
            Vector2I originalCoord = PayloadPlayerCoord(originalPayload);
            Vector2I stagedCoord = originalCoord + Vector2I.Right;

            Error setError = (Error)gameSession.SetPlayerCoord(stagedCoord);
            _test.Eq(setError, Error.Ok, "set_player_coord 应只更新运行时并标记 dirty。");
            _test.Eq(gameSession.GetPlayerCoord(), stagedCoord, "set_player_coord 后内存坐标应立即更新。");
            _test.True(gameSession.HasPendingSave(), "setter 更新后应存在 pending save。");

            Dictionary<string, object> diskPayload = ReadActiveSavePayload(gameSession);
            _test.Eq(PayloadPlayerCoord(diskPayload), originalCoord, "未 commit 前 setter 不应把玩家坐标写入磁盘。");
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestCommitRuntimeStatePersistsCompleteSnapshot()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "事务 commit 回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
            {
                return;
            }

            Dictionary<string, object> originalPayload = ReadActiveSavePayload(gameSession);
            Vector2I originalCoord = PayloadPlayerCoord(originalPayload);
            int originalWorldStep = PayloadWorldStep(originalPayload);
            Vector2I stagedCoord = originalCoord + Vector2I.Right;
            using GodotProjectionLease<GDictionary> stagedWorldDataLease =
                gameSession.GetWorldDataLease();
            GDictionary stagedWorldData = stagedWorldDataLease.Value;
            stagedWorldData["world_step"] = originalWorldStep + 7;
            WorldRuntimeData stagedWorldRuntimeData = WorldRuntimeData.FromDictionary(
                stagedWorldData
            );
            _test.True(
                stagedWorldRuntimeData != null,
                "事务 commit 回归前置：typed world_data 应能从合法 staging payload 构建。"
            );

            _test.Eq((Error)gameSession.SetPlayerCoord(stagedCoord), Error.Ok, "事务 commit 回归前置：坐标 staging 应成功。");
            _test.Eq(
                (Error)gameSession.SetWorldData(stagedWorldRuntimeData),
                Error.Ok,
                "事务 commit 回归前置：trusted typed world_data staging 应成功。"
            );

            Error commitError = (Error)gameSession.CommitRuntimeState(new StringName("test.full_snapshot"));
            _test.Eq(commitError, Error.Ok, "commit_runtime_state 应一次性持久化完整运行时快照。");
            _test.False(gameSession.HasPendingSave(), "commit 成功后 pending save 应被清空。");

            Dictionary<string, object> committedPayload = ReadActiveSavePayload(gameSession);
            _test.Eq(PayloadPlayerCoord(committedPayload), stagedCoord, "commit 后磁盘应保存 staged 玩家坐标。");
            _test.Eq(PayloadWorldStep(committedPayload), originalWorldStep + 7, "commit 后磁盘应保存 staged world_data。");
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestCommitFailureKeepsDirtyAndLastError()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "事务失败回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
            {
                return;
            }

            Dictionary<string, object> originalPayload = ReadActiveSavePayload(gameSession);
            Vector2I originalCoord = PayloadPlayerCoord(originalPayload);
            Vector2I stagedCoord = originalCoord + Vector2I.Right;
            _test.Eq((Error)gameSession.SetPlayerCoord(stagedCoord), Error.Ok, "事务失败回归前置：坐标 staging 应成功。");

            gameSession.fail_payload_write = true;
            Error commitError = (Error)gameSession.CommitRuntimeState(new StringName("test.fail_payload_write"));
            _test.Eq(commitError, Error.CantCreate, "payload 写入失败时 commit_runtime_state 应返回底层错误。");
            _test.True(gameSession.HasPendingSave(), "commit 失败后 pending save 不能被清空。");

            using GodotProjectionLease<GDictionary> statusLease =
                gameSession.GetSaveStatusLease();
            GDictionary status = statusLease.Value;
            _test.Eq(DictError(status, "last_error", Error.Ok), Error.CantCreate, "commit 失败后 save_status 应记录最近错误。");
            _test.True(
                ArrayHasStringName(status.ContainsKey("dirty_scopes") ? status["dirty_scopes"] : Variant.From(new GArray()), new StringName("player_coord")),
                "commit 失败后 dirty_scopes 应保留玩家坐标变更。"
            );

            Dictionary<string, object> diskPayload = ReadActiveSavePayload(gameSession);
            _test.Eq(PayloadPlayerCoord(diskPayload), originalCoord, "commit 失败后磁盘坐标应保持旧快照。");
        }
        finally
        {
            gameSession.fail_payload_write = false;
            CleanupTestSession(gameSession);
        }
    }

    private void TestNewSaveKeepsPayloadCommitWhenIndexWriteFails()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            _test.Eq(
                (Error)gameSession.ClearPersistedGame(),
                Error.Ok,
                "index 降级回归前应清理旧存档。"
            );
            gameSession.fail_index_write = true;

            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);

            _test.Eq(
                createError,
                Error.Ok,
                "payload 已提交时，index 写失败不得把新建存档报告为失败。"
            );
            string saveId = gameSession.GetActiveSaveId();
            _test.True(saveId.Length > 0, "index 降级后新建存档仍应保持 active save。");
            _test.True(
                FileAccess.FileExists(gameSession.GetActiveSavePath()),
                "index 降级后权威 payload 必须已落盘。"
            );
            _test.False(
                FileAccess.FileExists(SaveIndexPath),
                "故障注入期间不应误称 index 已写入。"
            );
            _test.True(
                LogHasEvent(gameSession, IndexDegradedEventId),
                "index 降级应记录稳定 warning event。"
            );

            gameSession.fail_index_write = false;
            List<Dictionary<string, object>> rebuiltSlots = gameSession.ListSaveSlotsPlain();
            _test.Eq(
                CountSaveId(rebuiltSlots, saveId),
                1,
                "恢复后应从 payload 重建且只发布一次新存档。"
            );
            _test.True(
                FileAccess.FileExists(SaveIndexPath),
                "恢复后读取存档列表应重新写出 index cache。"
            );
        }
        finally
        {
            gameSession.fail_index_write = false;
            CleanupTestSession(gameSession);
        }
    }

    private void TestExistingSaveKeepsPayloadCommitWhenIndexWriteFails()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "已有存档 index 降级回归前置：应能创建存档。");
            if (createError != Error.Ok)
                return;

            string saveId = gameSession.GetActiveSaveId();
            Dictionary<string, object> originalPayload = ReadActiveSavePayload(gameSession);
            Vector2I stagedCoord = PayloadPlayerCoord(originalPayload) + Vector2I.Right;
            _test.Eq(
                (Error)gameSession.SetPlayerCoord(stagedCoord),
                Error.Ok,
                "已有存档 index 降级回归前置：坐标 staging 应成功。"
            );
            gameSession.fail_index_write = true;

            Error commitError = (Error)gameSession.CommitRuntimeState(
                "test.fail_index_write"
            );

            _test.Eq(
                commitError,
                Error.Ok,
                "已有 payload 已提交时，index 写失败不得触发上层事务回滚。"
            );
            _test.False(
                gameSession.HasPendingSave(),
                "payload 已提交后 runtime dirty 状态应清除。"
            );
            using GodotProjectionLease<GDictionary> statusLease =
                gameSession.GetSaveStatusLease();
            _test.Eq(
                DictError(statusLease.Value, "last_error", Error.Failed),
                Error.Ok,
                "index cache 降级不应污染 authoritative save last_error。"
            );
            _test.Eq(
                PayloadPlayerCoord(ReadActiveSavePayload(gameSession)),
                stagedCoord,
                "commit 返回成功时磁盘 payload 应包含 staged 状态。"
            );
            _test.True(
                LogHasEvent(gameSession, IndexDegradedEventId),
                "已有存档 index 降级也应记录稳定 warning event。"
            );

            gameSession.fail_index_write = false;
            _test.Eq(
                CountSaveId(gameSession.ListSaveSlotsPlain(), saveId),
                1,
                "index 恢复后已有存档不得重复发布。"
            );
        }
        finally
        {
            gameSession.fail_index_write = false;
            CleanupTestSession(gameSession);
        }
    }

    private void TestUnloadCommitsPendingRuntimeState()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "卸载提交回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
            {
                return;
            }

            string saveId = gameSession.GetActiveSaveId();
            Dictionary<string, object> originalPayload = ReadActiveSavePayload(gameSession);
            Vector2I stagedCoord = PayloadPlayerCoord(originalPayload) + Vector2I.Right;
            _test.Eq((Error)gameSession.SetPlayerCoord(stagedCoord), Error.Ok, "卸载提交回归前置：坐标 staging 应成功。");
            _test.True(gameSession.HasPendingSave(), "卸载前应存在 pending save。");

            try
            {
                gameSession.UnloadActiveWorld();
            }
            catch (Exception ex)
            {
                _test.Fail($"卸载 active world 不应抛异常。| error={ex.Message}");
                return;
            }

            _test.False(gameSession.HasActiveWorld(), "卸载 active world 应清理当前内存态。");
            Error loadError = (Error)gameSession.LoadSave(saveId);
            _test.Eq(loadError, Error.Ok, "卸载前的 pending save 应先提交，之后仍能重新载入。");
            if (loadError == Error.Ok)
            {
                _test.Eq(gameSession.GetPlayerCoord(), stagedCoord, "卸载触发的提交应保存 staged 玩家坐标。");
            }
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestReloadRetiresPreviousPartyGraph()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            Error createError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(createError, Error.Ok, "旧队伍图回归前置：应能创建测试存档。");
            if (createError != Error.Ok)
            {
                return;
            }

            PartyState previousParty = gameSession.GetPartyState();
            int previousMemberCount = previousParty.GetMemberStates().Count;
            StringName previousLeaderId = previousParty.leader_member_id;
            _test.True(previousMemberCount > 0, "旧队伍图回归前置：新存档应带有队伍成员。");

            Error loadError = (Error)gameSession.LoadSave(gameSession.GetActiveSaveId());
            _test.Eq(loadError, Error.Ok, "旧队伍图回归前置：应能重新载入当前存档。");
            if (loadError != Error.Ok)
            {
                return;
            }

            PartyState loadedParty = gameSession.GetPartyState();
            _test.False(ReferenceEquals(previousParty, loadedParty), "读档应替换为新的队伍图。");
            _test.Eq(
                previousParty.GetMemberStates().Count,
                previousMemberCount,
                "读档不得掏空仍被外部持有的旧队伍图。"
            );
            _test.Eq(previousParty.leader_member_id, previousLeaderId, "旧队伍图的队长应保持不变。");

            bool pendingBeforeRejectedWrite = gameSession.HasPendingSave();
            _test.Eq(
                (Error)gameSession.SetPartyState(previousParty),
                Error.InvalidData,
                "读档前的旧队伍图不得写回会话。"
            );
            _test.True(
                ReferenceEquals(gameSession.GetPartyState(), loadedParty),
                "拒绝旧队伍图后会话应保留读档得到的队伍。"
            );
            _test.Eq(
                gameSession.HasPendingSave(),
                pendingBeforeRejectedWrite,
                "被拒绝的旧队伍图不应改变 pending save。"
            );

            _test.Eq(
                (Error)gameSession.SetPartyState(loadedParty),
                Error.Ok,
                "读档得到的当前队伍图仍应可以提交。"
            );
        }
        finally
        {
            CleanupTestSession(gameSession);
        }
    }

    private void TestSessionOwnsReusableSaveCheckpoint()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameSession other = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        try
        {
            _test.Eq((Error)session.CreateNewSave(TestWorldConfig), Error.Ok,
                "保存checkpoint回归应能创建存档。");
            session.QueuePostDecodeSave("checkpoint.baseline");
            session.SetBattleSaveLock(true);
            session.SetPlayerCoord(session.GetPlayerCoord() + Vector2I.Right);
            _test.Eq((Error)session.FlushGameState(), Error.Busy,
                "checkpoint 应能捕获带有错误信息的待保存状态。");
            GameSession.RuntimeSaveCheckpoint checkpoint = session.CaptureRuntimeSaveCheckpoint();

            for (int attempt = 0; attempt < 2; attempt++)
            {
                session.DiscardPendingSave();
                session.SetBattleSaveLock(false);
                session.QueuePostDecodeSave("checkpoint.later");
                session.RestoreRuntimeSaveCheckpoint(checkpoint);

                _test.True(session.IsBattleSaveLocked(), "checkpoint 应还原战斗保存锁。");
                _test.True(session.HasPendingSave(), "checkpoint 应还原待保存状态。");
                using GodotProjectionLease<GDictionary> status = session.GetSaveStatusLease();
                _test.Eq(DictError(status.Value, "last_error", Error.Ok), Error.Busy,
                    "checkpoint 应还原捕获时的错误。");
                _test.Eq(status.Value["last_error_reason"].AsString(), "flush_game_state",
                    "checkpoint 应还原错误来源。");
                _test.True(status.Value["post_decode_save_pending"].AsBool(),
                    "checkpoint 应还原解码后保存标记。");
                _test.True(ArrayHasStringName(status.Value["dirty_scopes"], "player_coord"),
                    "checkpoint 应还原dirty scopes。");
                _test.True(ArrayHasStringName(status.Value["post_decode_save_reasons"], "checkpoint.baseline"),
                    "checkpoint 应保留捕获时的原因。");
                _test.False(ArrayHasStringName(status.Value["post_decode_save_reasons"], "checkpoint.later"),
                    "重复恢复不得受到后续修改影响。");
            }

            bool rejected = false;
            try { other.RestoreRuntimeSaveCheckpoint(checkpoint); }
            catch (InvalidOperationException) { rejected = true; }
            _test.True(rejected, "checkpoint 不得恢复到另一个session。");
        }
        finally
        {
            session.SetBattleSaveLock(false);
            CleanupTestSession(session);
            CleanupTestSession(other);
        }
    }

    private static Dictionary<string, object> ReadActiveSavePayload(GameSession gameSession)
    {
        string savePath = gameSession.GetActiveSavePath();
        if (string.IsNullOrEmpty(savePath))
        {
            return new Dictionary<string, object>(StringComparer.Ordinal);
        }

        int readError = gameSession.ReadSavePayload(
            savePath,
            out Dictionary<string, object> payload,
            false
        );
        return readError == (int)Error.Ok
            ? payload
            : new Dictionary<string, object>(StringComparer.Ordinal);
    }

    private static Vector2I PayloadPlayerCoord(
        IReadOnlyDictionary<string, object> payload
    )
    {
        IReadOnlyDictionary<string, object> worldState = PlainDictionary(
            payload,
            "world_state"
        );
        return worldState.TryGetValue("player_coord", out object value)
            && value is Vector2I coord
            ? coord
            : Vector2I.Zero;
    }

    private static int PayloadWorldStep(IReadOnlyDictionary<string, object> payload)
    {
        IReadOnlyDictionary<string, object> worldState = PlainDictionary(
            payload,
            "world_state"
        );
        IReadOnlyDictionary<string, object> worldData = PlainDictionary(
            worldState,
            "world_data"
        );
        return worldData.TryGetValue("world_step", out object value)
            ? Convert.ToInt32(value)
            : 0;
    }

    private static IReadOnlyDictionary<string, object> PlainDictionary(
        IReadOnlyDictionary<string, object> values,
        string key
    ) =>
        values != null
        && values.TryGetValue(key, out object value)
        && value is IReadOnlyDictionary<string, object> dictionary
            ? dictionary
            : new Dictionary<string, object>(StringComparer.Ordinal);

    private static Variant DictionaryGet(GDictionary values, string key)
    {
        if (values == null)
        {
            return default;
        }
        if (values.ContainsKey(key))
        {
            return values[key];
        }

        StringName stringNameKey = new(key);
        return values.ContainsKey(stringNameKey) ? values[stringNameKey] : default;
    }

    private static GDictionary DictDictionary(GDictionary dictionary, string key)
    {
        Variant value = DictionaryGet(dictionary, key);
        return value.VariantType == Variant.Type.Dictionary
            ? value.AsGodotDictionary()
            : new GDictionary();
    }

    private static Vector2I DictVector2I(GDictionary dictionary, string key, Vector2I fallback)
    {
        Variant value = DictionaryGet(dictionary, key);
        return value.VariantType == Variant.Type.Vector2I ? value.AsVector2I() : fallback;
    }

    private static int DictInt(GDictionary dictionary, string key, int fallback)
    {
        Variant value = DictionaryGet(dictionary, key);
        return value.VariantType == Variant.Type.Int ? value.AsInt32() : fallback;
    }

    private static Error DictError(GDictionary dictionary, string key, Error fallback)
    {
        return (Error)DictInt(dictionary, key, (int)fallback);
    }

    private static bool ArrayHasStringName(Variant values, StringName expected)
    {
        if (values.VariantType != Variant.Type.Array)
        {
            return false;
        }

        foreach (Variant value in values.AsGodotArray())
        {
            if (new StringName(value.AsString()) == expected)
            {
                return true;
            }
        }
        return false;
    }

    private static int CountSaveId(
        IReadOnlyList<Dictionary<string, object>> entries,
        string saveId
    )
    {
        int count = 0;
        foreach (Dictionary<string, object> entry in entries)
        {
            if (
                entry != null
                && entry.TryGetValue("save_id", out object value)
                && value is string entrySaveId
                && string.Equals(entrySaveId, saveId, StringComparison.Ordinal)
            )
            {
                count++;
            }
        }
        return count;
    }

    private static bool LogHasEvent(GameSession gameSession, string eventId)
    {
        IReadOnlyDictionary<string, object> snapshot = gameSession.GetLogSnapshotPlain();
        if (
            !snapshot.TryGetValue("entries", out object entriesValue)
            || entriesValue
                is not IEnumerable<IReadOnlyDictionary<string, object>> entries
        )
        {
            return false;
        }
        foreach (IReadOnlyDictionary<string, object> entry in entries)
        {
            if (
                entry != null
                && entry.TryGetValue("event_id", out object value)
                && value is string entryEventId
                && string.Equals(entryEventId, eventId, StringComparison.Ordinal)
            )
            {
                return true;
            }
        }
        return false;
    }

    private static void CleanupTestSession(GameSession gameSession)
    {
        if (gameSession == null)
        {
            return;
        }
        gameSession.ClearPersistedGame();
        gameSession.Free();
    }
}
