using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_world_map_save_transaction_regression : LifecycleTestSceneTree
{
    private const string TestWorldConfig = "test";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestPlainWorldMoveStagesWithoutDiskWrite();
        TestResourceHarvestRollbackOnPersistFailure();
        TestWorldOnlyCommitAdoptsCanonicalParty();
        TestRetiredPartyStageFailureDoesNotTouchOtherOwners();
        TestSessionReplacementCloseDoesNotWriteNewSession();

        RequestTestExit(_test.Finish("World map save transaction regression"));
    }

    private void TestPlainWorldMoveStagesWithoutDiskWrite()
    {
        Vector2I[] directions =
        {
            Vector2I.Right,
            Vector2I.Left,
            Vector2I.Down,
            Vector2I.Up,
        };

        foreach (Vector2I direction in directions)
        {
            RuntimeContext context = CreateRuntimeContext();
            if (context == null)
            {
                return;
            }

            try
            {
                Dictionary<string, object> originalPayload =
                    ReadActiveSavePayload(context.GameSession);
                Vector2I originalCoord = PayloadPlayerCoord(originalPayload);
                RuntimeCommandResult result =
                    context.Facade.CommandWorldMoveTyped(direction, 1);
                bool movedWithoutBoundary =
                    result.Ok
                    && context.Facade.GetPlayerCoord() != originalCoord
                    && context.Facade.GetActiveModalId() == ""
                    && !context.Facade.IsBattleActive();
                if (!movedWithoutBoundary)
                {
                    continue;
                }

                _test.True(context.GameSession.HasPendingSave(), "普通大地图移动后应只标记 pending save。");
                Dictionary<string, object> diskPayload =
                    ReadActiveSavePayload(context.GameSession);
                _test.Eq(
                    PayloadPlayerCoord(diskPayload),
                    originalCoord,
                    "普通大地图移动不应逐步写入磁盘坐标。"
                );
                return;
            }
            finally
            {
                context.Dispose();
            }
        }

        _test.Fail("测试地图应至少存在一个不会打开窗口或战斗的相邻可移动格。");
    }

    private void TestResourceHarvestRollbackOnPersistFailure()
    {
        RuntimeContext context = CreateRuntimeContext();
        if (context == null)
        {
            return;
        }

        try
        {
            WorldMapResourceNodeData node = FindHarvestableResourceNode(context.Facade);
            _test.True(node != null, "资源采集回滚测试前置：测试地图应存在可采集资源点。");
            if (node == null)
            {
                return;
            }

            Vector2I coord = node.WorldCoord;
            StringName itemId = node.YieldItemId;
            int warehouseCountBefore = context.Facade
                .GetPartyWarehouseService()
                .CountItem(itemId);
            int remainingChargesBefore = node.RemainingCharges;
            bool hadPendingSaveBefore = context.GameSession.HasPendingSave();
            WorldMapResourceNodeData sessionNodeBefore = FindSessionResourceNode(
                context.GameSession,
                coord
            );
            _test.Eq(
                sessionNodeBefore?.RemainingCharges ?? -1,
                remainingChargesBefore,
                "资源采集回滚测试前置：session world 应与 active world 一致。"
            );

            context.Facade.SetupForTestFixture(
                activeModalKind: RuntimeModalKind.ResourceHarvestConfirm,
                pendingHarvestCoord: coord
            );
            context.GameSession.fail_payload_write = true;

            RuntimeCommandResult result =
                context.Facade.CommandConfirmResourceHarvestTyped();

            _test.False(result.Ok, "资源采集提交失败时命令应返回失败。");
            _test.True(
                result.Message.Contains("操作已回滚", StringComparison.Ordinal),
                "资源采集提交失败时应明确报告操作已回滚。"
            );
            _test.False(
                result.Message.Contains("已采集", StringComparison.Ordinal),
                "资源采集提交失败时不应继续报告采集成功。"
            );
            _test.Eq(
                context.Facade.GetPartyWarehouseService().CountItem(itemId),
                warehouseCountBefore,
                "资源采集提交失败后仓库物品数量应恢复。"
            );
            _test.True(
                ReferenceEquals(
                    context.Facade.GetPartyState(),
                    context.GameSession.GetPartyState()
                ),
                "资源采集回滚后 runtime 应重新绑定 session 的 canonical party state。"
            );

            WorldMapResourceNodeData activeNode =
                context.Facade._world_map_data_context.GetResourceNodeAt(coord);
            _test.True(activeNode != null, "资源采集提交失败后 active world 资源点不应丢失。");
            _test.Eq(
                activeNode?.RemainingCharges ?? -1,
                remainingChargesBefore,
                "资源采集提交失败后 active world 的剩余次数应恢复。"
            );

            WorldMapResourceNodeData rootNode = FindResourceNode(
                context.Facade._world_map_data_context.RootRuntimeData,
                coord
            );
            _test.True(rootNode != null, "资源采集提交失败后 root world 资源点不应丢失。");
            _test.Eq(
                rootNode?.RemainingCharges ?? -1,
                remainingChargesBefore,
                "资源采集提交失败后 root world 的剩余次数应恢复。"
            );

            WorldMapResourceNodeData sessionNodeAfter = FindSessionResourceNode(
                context.GameSession,
                coord
            );
            _test.True(sessionNodeAfter != null, "资源采集提交失败后 session world 资源点不应丢失。");
            _test.Eq(
                sessionNodeAfter?.RemainingCharges ?? -1,
                remainingChargesBefore,
                "资源采集提交失败后 session world 的剩余次数应恢复。"
            );
            _test.Eq(
                context.GameSession.HasPendingSave(),
                hadPendingSaveBefore,
                "资源采集提交失败后 session 保存状态应恢复到命令前。"
            );
        }
        finally
        {
            context.GameSession.fail_payload_write = false;
            context.Dispose();
        }
    }

    private void TestWorldOnlyCommitAdoptsCanonicalParty()
    {
        using RuntimeContext context = CreateRuntimeContext();
        if (context == null)
            return;

        PartyState candidate = context.Facade.GetPartyState().DuplicateState();
        context.Facade.SetPartyState(candidate);
        RuntimeCommitResult result = context.Facade.CommitRuntimeTransaction(
            new RuntimeTransaction().MarkWorldChanged(), "test.world_only_canonical_party"
        );
        _test.True(result.Ok, "仅world范围的事务仍应能提交完整快照。");
        PartyState accepted = context.GameSession.GetPartyState();
        _test.False(ReferenceEquals(candidate, accepted), "session 应规范化候选聚合。");
        _test.True(ReferenceEquals(accepted, context.Facade.GetPartyState()),
            "完整快照接纳队伍后必须采用它，不受事务 dirty scope 限制。");
        _test.True(ReferenceEquals(accepted, context.Facade.GetCharacterManagement().GetPartyState()),
            "仅world范围的提交也必须重新绑定角色服务。");

        var scopes = new RuntimeTransaction().MarkWorldChanged();
        RuntimeTransactionRollbackState rollback = RuntimeTransactionRollbackState.Capture(context.Facade, scopes);
        context.Facade.SetPartyState(accepted.DuplicateState());
        try
        {
            context.GameSession.fail_payload_write = true;
            RuntimeCommitResult failed = context.Facade.CommitRuntimeTransaction(scopes, "test.world_only_failed_commit");
            _test.Eq((Error)failed.CommitError, Error.CantCreate, "测试必须命中保存失败路径。");
            scopes.Rollback(context.Facade, rollback);
            _test.True(ReferenceEquals(context.GameSession.GetPartyState(), context.Facade.GetPartyState()),
                "仅world范围回滚也不得留下两张队伍图。");
            _test.True(ReferenceEquals(context.GameSession.GetPartyState(), context.Facade.GetCharacterManagement().GetPartyState()),
                "仅world范围失败后服务仍须采用session聚合。");
        }
        finally
        {
            context.GameSession.fail_payload_write = false;
        }
    }

    private void TestRetiredPartyStageFailureDoesNotTouchOtherOwners()
    {
        using RuntimeContext context = CreateRuntimeContext();
        if (context == null)
            return;

        PartyState retiredParty = context.Facade.GetPartyState();
        string saveId = context.GameSession.GetActiveSaveId();
        _test.Eq(
            (Error)context.GameSession.LoadSave(saveId),
            Error.Ok,
            "retired party 回归前置：应能重新加载当前存档。"
        );
        _test.False(
            ReferenceEquals(retiredParty, context.GameSession.GetPartyState()),
            "成功读档应替换 session canonical party。"
        );

        int sessionWorldStep = GetSessionWorldStep(context.GameSession);
        Vector2I sessionCoord = context.GameSession.GetPlayerCoord();
        bool pendingBeforeCommit = context.GameSession.HasPendingSave();
        context.Facade._world_map_data_context.SetWorldStep(sessionWorldStep + 37);
        context.Facade.SetPlayerCoord(sessionCoord + new Vector2I(11, 7));

        RuntimeCommitResult result = context.Facade.CommitRuntimeTransaction(
            new RuntimeTransaction().MarkWorldChanged(),
            "test.retired_party_stage_failure"
        );

        _test.Eq(
            (Error)result.PartyError,
            Error.InvalidData,
            "retired party graph 应在事务首阶段被拒绝。"
        );
        _test.Eq(
            (Error)result.WorldError,
            Error.Ok,
            "party stage 失败后不应产生额外 world stage 错误。"
        );
        _test.Eq(
            (Error)result.PlayerError,
            Error.Ok,
            "party stage 失败后不应产生额外 player stage 错误。"
        );
        _test.Eq(
            GetSessionWorldStep(context.GameSession),
            sessionWorldStep,
            "party stage 失败后不得把旧 runtime world 写入新 session。"
        );
        _test.Eq(
            context.GameSession.GetPlayerCoord(),
            sessionCoord,
            "party stage 失败后不得把旧 runtime 坐标写入新 session。"
        );
        _test.Eq(
            context.GameSession.HasPendingSave(),
            pendingBeforeCommit,
            "party stage 失败后不得改变新 session 的 pending-save 状态。"
        );
    }

    private void TestSessionReplacementCloseDoesNotWriteNewSession()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        GameRuntimeFacade facade = null;
        try
        {
            Error oldCreateError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(
                oldCreateError,
                Error.Ok,
                "session replacement 回归前置：应能创建旧 runtime 的存档。"
            );
            if (oldCreateError != Error.Ok)
                return;
            string oldSaveId = gameSession.GetActiveSaveId();

            Error replacementCreateError = (Error)gameSession.CreateNewSave(TestWorldConfig);
            _test.Eq(
                replacementCreateError,
                Error.Ok,
                "session replacement 回归前置：应能创建待加载的新存档。"
            );
            if (replacementCreateError != Error.Ok)
                return;
            string replacementSaveId = gameSession.GetActiveSaveId();
            bool hasDistinctSaveIds =
                !string.IsNullOrEmpty(oldSaveId) && replacementSaveId != oldSaveId;
            _test.True(
                hasDistinctSaveIds,
                "session replacement 回归需要两个不同的存档槽位。"
            );
            if (!hasDistinctSaveIds)
                return;

            const int replacementWorldStep = 23;
            WorldRuntimeData replacementWorld = GetSessionWorldData(gameSession);
            _test.True(replacementWorld != null, "新存档应提供 typed world fixture。");
            if (replacementWorld == null)
                return;
            replacementWorld.SetWorldStep(replacementWorldStep);
            Vector2I replacementCoord = gameSession.GetPlayerCoord() + new Vector2I(2, 1);
            _test.Eq(
                (Error)gameSession.SetWorldData(replacementWorld),
                Error.Ok,
                "session replacement 回归前置：应能设置新存档 world。"
            );
            _test.Eq(
                (Error)gameSession.SetPlayerCoord(replacementCoord),
                Error.Ok,
                "session replacement 回归前置：应能设置新存档坐标。"
            );
            Error fixtureCommitError =
                (Error)gameSession.CommitRuntimeState("test.replacement_save_fixture");
            _test.Eq(
                fixtureCommitError,
                Error.Ok,
                "session replacement 回归前置：应能提交新存档 fixture。"
            );
            if (fixtureCommitError != Error.Ok)
                return;

            Error oldLoadError = (Error)gameSession.LoadSave(oldSaveId);
            _test.Eq(
                oldLoadError,
                Error.Ok,
                "session replacement 回归前置：应能加载旧 runtime 的存档。"
            );
            if (oldLoadError != Error.Ok)
                return;
            facade = new GameRuntimeFacade();
            facade.Setup(gameSession);
            PartyState oldRuntimeParty = facade.GetPartyState();
            facade._world_map_data_context.SetWorldStep(replacementWorldStep + 100);
            facade.SetPlayerCoord(replacementCoord + new Vector2I(40, 40));

            Error replacementLoadError = (Error)gameSession.LoadSave(replacementSaveId);
            _test.Eq(
                replacementLoadError,
                Error.Ok,
                "应能成功加载 replacement session。"
            );
            if (replacementLoadError != Error.Ok)
                return;
            _test.False(
                ReferenceEquals(oldRuntimeParty, gameSession.GetPartyState()),
                "成功加载 replacement session 后旧 runtime 应持有 retired party。"
            );
            bool pendingBeforeClose = gameSession.HasPendingSave();
            // Rebind only the party root so a mistaken normal close would successfully
            // stage the old runtime's world/coord and make the contamination observable.
            facade.SetPartyState(gameSession.GetPartyState());

            _test.Eq(
                (Error)facade.CloseAfterSessionReplacement(),
                Error.Ok,
                "replacement close 仅清理旧 runtime，不应尝试最终提交。"
            );
            facade = null;

            _test.Eq(
                gameSession.GetActiveSaveId(),
                replacementSaveId,
                "旧 runtime 关闭后 active save 应保持 replacement session。"
            );
            _test.Eq(
                GetSessionWorldStep(gameSession),
                replacementWorldStep,
                "旧 runtime 关闭后不得污染 replacement world。"
            );
            _test.Eq(
                gameSession.GetPlayerCoord(),
                replacementCoord,
                "旧 runtime 关闭后不得污染 replacement 坐标。"
            );
            _test.Eq(
                gameSession.HasPendingSave(),
                pendingBeforeClose,
                "旧 runtime 关闭后不得改变 replacement post-decode dirty 状态。"
            );

            facade = new GameRuntimeFacade();
            facade.Setup(gameSession);
            gameSession.SetBattleSaveLock(true);
            _test.Eq(
                (Error)facade.CloseAfterSessionReplacement(),
                Error.Ok,
                "replacement close 应能在新 session 已加锁时只清理 runtime。"
            );
            facade = null;
            _test.True(
                gameSession.IsBattleSaveLocked(),
                "replacement close 不得释放新 session 的 battle save lock。"
            );
        }
        finally
        {
            facade?.CloseAfterSessionReplacement();
            gameSession.SetBattleSaveLock(false);
            CleanupGameSession(gameSession);
        }
    }

    private static WorldMapResourceNodeData FindHarvestableResourceNode(
        GameRuntimeFacade facade
    )
    {
        foreach (
            WorldMapResourceNodeData node in facade._world_map_data_context.GetActiveResourceNodes()
        )
        {
            if (node != null && node.Exists && node.RemainingCharges > 0)
                return node;
        }
        return null;
    }

    private static WorldMapResourceNodeData FindResourceNode(
        WorldRuntimeData worldData,
        Vector2I coord
    )
    {
        if (worldData == null)
            return null;
        foreach (WorldMapResourceNodeData node in worldData.ResourceNodes)
        {
            if (node != null && node.Exists && node.WorldCoord == coord)
                return node;
        }
        return null;
    }

    private static WorldMapResourceNodeData FindSessionResourceNode(
        GameSession gameSession,
        Vector2I coord
    )
    {
        using GodotProjectionLease<GDictionary> worldDataLease =
            gameSession.GetWorldDataLease();
        return FindResourceNode(WorldRuntimeData.FromDictionary(worldDataLease.Value), coord);
    }

    private static WorldRuntimeData GetSessionWorldData(GameSession gameSession)
    {
        using GodotProjectionLease<GDictionary> worldDataLease =
            gameSession.GetWorldDataLease();
        return WorldRuntimeData.FromDictionary(worldDataLease.Value);
    }

    private static int GetSessionWorldStep(GameSession gameSession) =>
        GetSessionWorldData(gameSession)?.WorldStep ?? -1;

    private RuntimeContext CreateRuntimeContext()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
        int createError = gameSession.CreateNewSave(TestWorldConfig);
        _test.Eq(createError, (int)Error.Ok, "大地图保存事务回归前置：应能创建测试存档。");
        if (createError != (int)Error.Ok)
        {
            CleanupGameSession(gameSession);
            return null;
        }

        GameRuntimeFacade facade = new();
        facade.Setup(gameSession);
        return new RuntimeContext(gameSession, facade);
    }

    private static Dictionary<string, object> ReadActiveSavePayload(
        GameSession gameSession
    )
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
        if (
            payload == null
            || !payload.TryGetValue("world_state", out object worldStateValue)
            || worldStateValue is not IReadOnlyDictionary<string, object> worldState
        )
        {
            return Vector2I.Zero;
        }
        return worldState.TryGetValue("player_coord", out object coordValue)
            && coordValue is Vector2I coord
            ? coord
            : Vector2I.Zero;
    }

    private static void CleanupGameSession(GameSession gameSession)
    {
        if (gameSession == null)
        {
            return;
        }
        gameSession.ClearPersistedGame();
        gameSession.Free();
    }

    private sealed class RuntimeContext : IDisposable
    {
        public RuntimeContext(GameSession gameSession, GameRuntimeFacade facade)
        {
            GameSession = gameSession;
            Facade = facade;
        }

        public GameSession GameSession { get; }

        public GameRuntimeFacade Facade { get; }

        public void Dispose()
        {
            Facade?.Dispose();
            CleanupGameSession(GameSession);
        }
    }
}
