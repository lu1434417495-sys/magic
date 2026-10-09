using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_runtime_final_save_failure_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ApplicationLifetimeCoordinator _coordinator;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _coordinator = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator");
            GameSession canonical = Root.GetNodeOrNull<GameSession>("GameSession");
            if (canonical != null)
                await _coordinator.CloseSessionAsync(canonical);

            await TestWorldMapFinalSaveFailure();
            await TestHeadlessFinalSaveFailure();
            await TestWorldMapNormalFinalSave();
            await TestHeadlessBattleSaveLockSkip();
        }
        catch (Exception exception)
        {
            _test.Fail($"Runtime final-save failure regression: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Runtime final-save failure regression"));
        }
    }

    private async Task TestWorldMapFinalSaveFailure()
    {
        GameSessionPersistenceOptions options = CreateOptions("world_failure");
        GameSession session = null;
        WorldMapSystem world = null;
        try
        {
            session = await CreateActiveSession(options);
            world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(world);
            await ProcessFrames(2);
            _test.True(world._runtime != null, "WorldMap 正式 runtime 已加载。");
            MarkUnsavedChange(session, world._runtime);
            session.fail_payload_write = true;

            var report = CreateReport();
            await ((IApplicationShutdownParticipant)world).CloseForApplicationShutdownAsync(report);

            AssertFinalSaveFailure(report, "runtime-final-save:world-map");
            _test.True(world._runtime == null && world._runtime_proxy == null && world._game_session == null,
                "WorldMap 最终保存失败后仍释放 runtime、proxy 与 session 引用。");
            _test.False(session.IsBattleSaveLocked(), "WorldMap 最终保存失败后不遗留 battle save lock。");
        }
        finally
        {
            if (session != null && GodotObject.IsInstanceValid(session)) session.fail_payload_write = false;
            if (world != null && GodotObject.IsInstanceValid(world))
            {
                world.QueueFree();
                await ProcessFrames(2);
            }
            await CleanupSession(session);
            CleanupDirectory(options);
        }
    }

    private async Task TestHeadlessFinalSaveFailure()
    {
        GameSessionPersistenceOptions options = CreateOptions("headless_failure");
        GameSession session = null;
        HeadlessGameTestSession headless = null;
        try
        {
            session = await CreateActiveSession(options);
            headless = new HeadlessGameTestSession();
            headless.BindOwnedGameSessionForTests(session);
            headless.initialize();
            HeadlessGameTestSession.SessionCommandOutcome loaded = headless.EnsureWorldLoadedTyped();
            _test.True(loaded.Ok, "Headless 正式 runtime 已加载。" + loaded.Message);
            MarkUnsavedChange(session, headless.GetRuntimeFacadeTyped());
            session.fail_payload_write = true;

            var report = CreateReport();
            await ((IApplicationShutdownParticipant)headless).CloseForApplicationShutdownAsync(report);

            AssertFinalSaveFailure(report, "runtime-final-save:headless-session");
            _test.True(headless.GetRuntimeFacadeTyped() == null && headless.GetGameSessionTyped() == null,
                "Headless 最终保存失败后仍释放 runtime 与 session 引用。");
            _test.True(!GodotObject.IsInstanceValid(session) || session.IsClosed,
                "Headless 最终保存失败后仍关闭其拥有的 GameSession。");
            session = null;
        }
        finally
        {
            headless?.Dispose();
            await CleanupSession(session);
            CleanupDirectory(options);
        }
    }

    private async Task TestWorldMapNormalFinalSave()
    {
        GameSessionPersistenceOptions options = CreateOptions("world_success");
        GameSession session = null;
        WorldMapSystem world = null;
        try
        {
            session = await CreateActiveSession(options);
            world = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/main/world_map.tscn").Instantiate<WorldMapSystem>();
            Root.AddChild(world);
            await ProcessFrames(2);
            MarkUnsavedChange(session, world._runtime);

            var report = CreateReport();
            await ((IApplicationShutdownParticipant)world).CloseForApplicationShutdownAsync(report);

            _test.Eq(report.EffectiveExitCode, 0, "正常最终保存保持零退出码。");
            _test.False(report.Failures.Any(failure => failure.Stage.StartsWith("runtime-final-save:")),
                "正常最终保存不记录 runtime-final-save failure。");
            _test.False(session.HasPendingSave(), "正常最终保存提交并清除 pending 状态。");
            _test.True(world._runtime == null && world._runtime_proxy == null && world._game_session == null,
                "正常最终保存后释放 WorldMap runtime owner。");
        }
        finally
        {
            if (world != null && GodotObject.IsInstanceValid(world))
            {
                world.QueueFree();
                await ProcessFrames(2);
            }
            await CleanupSession(session);
            CleanupDirectory(options);
        }
    }

    private async Task TestHeadlessBattleSaveLockSkip()
    {
        GameSessionPersistenceOptions options = CreateOptions("headless_battle_lock");
        GameSession session = null;
        HeadlessGameTestSession headless = null;
        try
        {
            session = await CreateActiveSession(options);
            headless = new HeadlessGameTestSession();
            headless.BindOwnedGameSessionForTests(session);
            headless.initialize();
            HeadlessGameTestSession.SessionCommandOutcome loaded = headless.EnsureWorldLoadedTyped();
            _test.True(loaded.Ok, "battle save lock 边界加载正式 Headless runtime。" + loaded.Message);
            MarkUnsavedChange(session, headless.GetRuntimeFacadeTyped());
            session.SetBattleSaveLock(true);

            var report = CreateReport();
            await ((IApplicationShutdownParticipant)headless).CloseForApplicationShutdownAsync(report);

            _test.Eq(report.EffectiveExitCode, 0, "battle save lock 跳过最终保存不误报退出失败。");
            _test.False(report.Failures.Any(failure => failure.Stage.StartsWith("runtime-final-save:")),
                "battle save lock 跳过不记录 runtime-final-save failure。");
            _test.True(headless.GetRuntimeFacadeTyped() == null && headless.GetGameSessionTyped() == null,
                "battle save lock 跳过后 Headless 仍释放 runtime 与 session owner。");
            _test.True(!GodotObject.IsInstanceValid(session) || session.IsClosed,
                "battle save lock 跳过后关闭其拥有的 GameSession。");
            session = null;
        }
        finally
        {
            headless?.Dispose();
            await CleanupSession(session);
            CleanupDirectory(options);
        }
    }

    private async Task<GameSession> CreateActiveSession(GameSessionPersistenceOptions options)
    {
        GameSession session = GameSessionTestFactory.CreateForCoordinatorAttachment(options);
        Root.AddChild(session);
        await ProcessFrames(1);
        _test.Eq((Error)session.StartNewGame("test"), Error.Ok, "隔离 GameSession 创建正式世界。");
        return session;
    }

    private void MarkUnsavedChange(GameSession session, GameRuntimeFacade runtime)
    {
        _test.True(runtime != null, "标记未保存变化前 runtime 可用。");
        if (runtime == null) return;
        Vector2I changed = runtime.GetPlayerCoord() + Vector2I.Right;
        runtime.SetPlayerCoord(changed);
        _test.Eq((Error)session.SetPlayerCoord(changed), Error.Ok, "标记尚未提交的玩家坐标变化。");
        _test.True(session.HasPendingSave(), "participant 关闭前存在 pending save。");
    }

    private async Task CleanupSession(GameSession session)
    {
        if (session == null || !GodotObject.IsInstanceValid(session)) return;
        if (!session.IsClosed)
        {
            session.fail_payload_write = false;
            session.fail_index_write = false;
            _test.Eq((Error)session.ClearPersistedGame(), Error.Ok, "清理隔离测试存档。");
            await _coordinator.CloseSessionAsync(session);
        }
    }

    private static void CleanupDirectory(GameSessionPersistenceOptions options)
    {
        using GameSession cleanup = GameSessionTestFactory.CreateForCoordinatorAttachment(
            options, "RuntimeFinalSaveCleanup");
        cleanup.fail_payload_write = false;
        cleanup.fail_index_write = false;
        cleanup.ClearPersistedGame();
    }

    private static GameSessionPersistenceOptions CreateOptions(string label)
    {
        string directory = $"user://test_runtime_final_save/{label}_{Guid.NewGuid():N}";
        return new GameSessionPersistenceOptions(directory, $"{directory}/index.dat");
    }

    private static ShutdownReport CreateReport() => new(
        new ShutdownRequest(0, ShutdownReason.TestComplete,
            new ShutdownCallerResult("runtime final-save probe", true)));

    private void AssertFinalSaveFailure(ShutdownReport report, string expectedStage)
    {
        _test.Eq(report.FirstRequest.RequestedExitCode, 0,
            expectedStage + " 前置 shutdown request 为成功退出。");
        _test.Eq(report.EffectiveExitCode, 1, expectedStage + " 强制非零退出码。");
        ShutdownFailure failure = report.Failures.SingleOrDefault(item => item.Stage == expectedStage);
        _test.True(failure != null, expectedStage + " 记录最终保存失败。");
        _test.True(failure?.Message.Contains("final save failed", StringComparison.OrdinalIgnoreCase) == true,
            expectedStage + " 保留 final-save failure 原因。");
    }

    private async Task ProcessFrames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
