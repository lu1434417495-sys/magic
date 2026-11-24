using System;
using System.Collections.Generic;
using Godot;

public partial class run_quest_accept_encounter_binding_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestBoundAcceptSpawnsBeforeAcceptAndCommitsPartyWithWorld();
        TestSpawnFailureRollsBackBeforeAccept();
        TestFailedAcceptRemovesAddedAnchorAndRollsBack();
        TestExistingAnchorIsReusedWithoutDuplicateRemoval();
        TestActiveStableAnchorWithDifferentGrowthStageIsRejected();
        TestClearedStableAnchorIsRebuilt();
        TestCommitFailureRollsBackPartyAndWorld();
        TestPlacementPrefersSouthAndIsDeterministic();
        TestWorldOwnerAddsAndIndexesEncounterAnchor();
        TestAbandonQuestRemovesEncountersAndValidatesGuards();
        TestCompleteQuestCleansUpLeftoverEncounters();
        TestMultiAnchorAcceptSpawnsAllAndAppendsCoords();
        TestOutsideStartingAreaPlacementSkipsInteriorAndIsDeterministic();
        TestWorldPortHasAndRemovesMultiObjectiveQuestEncounters();

        RequestTestExit(_test.Finish("Quest accept encounter binding regression"));
    }

    private void TestBoundAcceptSpawnsBeforeAcceptAndCommitsPartyWithWorld()
    {
        QuestDefinition definition = BuildQuestDefinition();
        var port = new RecordingQuestCommandPort(definition);
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult result = handler.CommandAcceptQuestTyped(
                definition.QuestId
            );

            _test.True(result.Ok, $"绑定遭遇的任务应可接取。message={result.Message}");
            _test.Eq(
                string.Join(",", port.Operations),
                "capture,spawn,accept,commit",
                "接取链必须先添加遭遇，再写入任务状态，最后一次提交。"
            );
            _test.True(
                port.CapturedTransaction?.PersistPartyState ?? false,
                "接取事务必须包含 party。"
            );
            _test.True(
                port.CapturedTransaction?.PersistWorldData ?? false,
                "绑定遭遇的接取事务必须包含 world。"
            );
            _test.Eq(
                port.SpawnProfileId,
                new StringName("farm_wolves"),
                "接取链应使用 objective 投影出的 encounter_profile_id。"
            );
            _test.Eq(
                port.SpawnDisplayName,
                "村南受袭农田",
                "接取链应使用 objective 投影出的 encounter_display_name。"
            );
            _test.Eq(
                port.SpawnGrowthStage,
                1,
                "接取链应把 objective 的 encounter_growth_stage 传给同一遭遇模板。"
            );
            _test.Eq(
                port.SpawnAnchorId,
                new StringName("quest_farmers_plea_encounter"),
                "任务遭遇 anchor id 必须由 quest_id 稳定推导。"
            );
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void TestSpawnFailureRollsBackBeforeAccept()
    {
        QuestDefinition definition = BuildQuestDefinition();
        var port = new RecordingQuestCommandPort(definition)
        {
            SpawnSucceeds = false,
        };
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult result = handler.CommandAcceptQuestTyped(
                definition.QuestId
            );

            _test.False(result.Ok, "任务遭遇生成失败时接取命令必须失败。");
            _test.Eq(
                string.Join(",", port.Operations),
                "capture,spawn,rollback",
                "遭遇生成失败必须回滚已捕获的 party+world 事务，且不得写入任务状态。"
            );
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void TestFailedAcceptRemovesAddedAnchorAndRollsBack()
    {
        QuestDefinition definition = BuildQuestDefinition();
        var port = new RecordingQuestCommandPort(definition)
        {
            AcceptSucceeds = false,
        };
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult result = handler.CommandAcceptQuestTyped(
                definition.QuestId
            );

            _test.False(result.Ok, "任务状态写入失败时接取命令必须失败。");
            _test.Eq(
                string.Join(",", port.Operations),
                "capture,spawn,accept,remove,rollback",
                "任务状态写入失败时必须移除刚添加的 anchor 并回滚，不得提交。"
            );
            _test.Eq(
                port.RemovedAnchorId,
                new StringName("quest_farmers_plea_encounter"),
                "失败清理必须命中本次稳定 anchor id。"
            );
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void TestExistingAnchorIsReusedWithoutDuplicateRemoval()
    {
        QuestDefinition definition = BuildQuestDefinition();
        var port = new RecordingQuestCommandPort(definition)
        {
            SpawnAsExisting = true,
        };
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult result = handler.CommandAcceptQuestTyped(
                definition.QuestId
            );

            _test.True(result.Ok, "同 profile 的 stable anchor 已存在时应复用并继续接取。");
            _test.Eq(
                string.Join(",", port.Operations),
                "capture,spawn,accept,commit",
                "复用已有 anchor 不得执行 remove 或第二次添加。"
            );
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void TestClearedStableAnchorIsRebuilt()
    {
        var runtime = new GameRuntimeFacade();
        try
        {
            runtime._grid_system.Setup(new Vector2I(8, 8), Vector2I.One);
            runtime.SetupForTestFixture(playerCoord: new Vector2I(4, 4));
            runtime._world_map_data_context.BindRootWorldData(WorldRuntimeData.Empty());
            runtime.SetBattleEncounterDefinitionForTests(
                new BattleEncounterDefinition(
                    "farm_wolves",
                    "村南受袭农田",
                    "farm_wolves_roster",
                    BattleEliminationObjectiveDefinition.Instance,
                    new BattleEncounterWorldResolutionDefinition(
                        BattleWorldResolutionMode.Clear,
                        BattleWorldResolutionMode.Preserve,
                        BattleWorldResolutionMode.Preserve,
                        0
                    )
                )
            );
            EncounterAnchorData cleared = BuildAnchor(
                "quest_farmers_plea_encounter",
                new Vector2I(4, 5)
            );
            cleared.is_cleared = true;
            _test.True(
                runtime._world_map_data_context.TryAddEncounterAnchor(cleared),
                "前置条件：应能放入已清除的 stable anchor。"
            );

            QuestAcceptEncounterSpawnResult spawn =
                ((IGameRuntimeQuestCommandPort)runtime).TryAddQuestAcceptEncounter(
                    "farmers_plea",
                    "farm_wolves",
                    "村南受袭农田",
                    1
                );
            EncounterAnchorData rebuilt =
                runtime._world_map_data_context.GetEncounterAnchorById(
                    "quest_farmers_plea_encounter"
                );

            _test.True(spawn.Ok && spawn.Added, "已清除的同 profile anchor 必须重建，不能复用。");
            _test.True(rebuilt != null, "重建后 stable anchor 必须仍可按 id 查询。");
            _test.False(rebuilt?.is_cleared ?? true, "重建的任务遭遇必须恢复为未清除状态。");
            _test.Eq(rebuilt?.growth_stage ?? -1, 1, "重建锚点应使用任务绑定的 growth stage。");
            _test.Eq(
                rebuilt?.world_coord ?? new Vector2I(-1, -1),
                new Vector2I(4, 5),
                "旧锚点移除后应确定性复用发布者正南空格。"
            );
            _test.Eq(
                runtime._world_map_data_context.GetActiveEncounterAnchors().Count,
                1,
                "重建不得留下 cleared 重复锚点。"
            );
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private void TestActiveStableAnchorWithDifferentGrowthStageIsRejected()
    {
        var runtime = new GameRuntimeFacade();
        try
        {
            runtime._grid_system.Setup(new Vector2I(8, 8), Vector2I.One);
            runtime.SetupForTestFixture(playerCoord: new Vector2I(4, 4));
            runtime._world_map_data_context.BindRootWorldData(WorldRuntimeData.Empty());
            runtime.SetBattleEncounterDefinitionForTests(
                new BattleEncounterDefinition(
                    "farm_wolves",
                    "村南受袭农田",
                    "farm_wolves_roster",
                    BattleEliminationObjectiveDefinition.Instance,
                    new BattleEncounterWorldResolutionDefinition(
                        BattleWorldResolutionMode.Clear,
                        BattleWorldResolutionMode.Preserve,
                        BattleWorldResolutionMode.Preserve,
                        0
                    )
                )
            );
            EncounterAnchorData active = BuildAnchor(
                "quest_farmers_plea_encounter",
                new Vector2I(4, 5)
            );
            _test.True(
                runtime._world_map_data_context.TryAddEncounterAnchor(active),
                "前置条件：应能放入 stage 0 的活动 stable anchor。"
            );

            QuestAcceptEncounterSpawnResult spawn =
                ((IGameRuntimeQuestCommandPort)runtime).TryAddQuestAcceptEncounter(
                    "farmers_plea",
                    "farm_wolves",
                    "村南受袭农田",
                    1
                );
            EncounterAnchorData preserved =
                runtime._world_map_data_context.GetEncounterAnchorById(
                    "quest_farmers_plea_encounter"
                );

            _test.False(spawn.Ok, "活动 stable anchor 的 stage 不同时不得静默复用。");
            _test.False(spawn.Added, "stage 冲突失败不得报告已添加新锚点。");
            _test.True(
                spawn.Message.Contains("growth stage", StringComparison.Ordinal),
                $"stage 冲突应返回明确错误。message={spawn.Message}"
            );
            _test.False(preserved?.is_cleared ?? true, "拒绝后原锚点必须仍处于活动状态。");
            _test.Eq(preserved?.growth_stage ?? -1, 0, "拒绝后必须保留原活动锚点的 stage。");
            _test.Eq(
                preserved?.world_coord ?? new Vector2I(-1, -1),
                new Vector2I(4, 5),
                "拒绝 stage 冲突不得移动原活动锚点。"
            );
            _test.Eq(
                runtime._world_map_data_context.GetActiveEncounterAnchors().Count,
                1,
                "拒绝 stage 冲突不得删除或复制原活动锚点。"
            );
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private void TestCommitFailureRollsBackPartyAndWorld()
    {
        QuestDefinition definition = BuildQuestDefinition();
        var port = new RecordingQuestCommandPort(definition)
        {
            CommitSucceeds = false,
        };
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult result = handler.CommandAcceptQuestTyped(
                definition.QuestId
            );

            _test.False(result.Ok, "party+world 提交失败时接取命令必须失败。");
            _test.Eq(
                string.Join(",", port.Operations),
                "capture,spawn,accept,commit,rollback",
                "提交失败必须回滚同一 party+world 事务。"
            );
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void TestPlacementPrefersSouthAndIsDeterministic()
    {
        var grid = new WorldMapGridSystem();
        grid.Setup(new Vector2I(4, 4), new Vector2I(4, 4));
        Vector2I center = new(6, 6);

        bool found = QuestAcceptEncounterPlacement.TryFindAvailableCoord(
            grid,
            center,
            _ => true,
            out Vector2I first
        );
        _test.True(found, "发布者附近存在空格时应能找到任务遭遇位置。");
        _test.Eq(first, new Vector2I(6, 7), "确定性放置应优先选择发布者正南一格。");

        bool fallbackFound = QuestAcceptEncounterPlacement.TryFindAvailableCoord(
            grid,
            center,
            coord => coord != new Vector2I(6, 7),
            out Vector2I fallback
        );
        _test.True(fallbackFound, "正南被占用时应继续寻找同圈空格。");
        _test.Eq(
            fallback,
            new Vector2I(5, 7),
            "同一输入与占用集合必须得到稳定的西南候选。"
        );
    }

    private void TestWorldOwnerAddsAndIndexesEncounterAnchor()
    {
        var context = new WorldMapDataContext();
        try
        {
            context.BindRootWorldData(WorldRuntimeData.Empty());
            EncounterAnchorData anchor = BuildAnchor(
                "quest_farmers_plea_encounter",
                new Vector2I(3, 4)
            );

            _test.True(
                context.TryAddEncounterAnchor(anchor),
                "WorldMapDataContext 应通过 typed world owner 添加合法 anchor。"
            );
            _test.Eq(
                context.GetEncounterAnchorAt(new Vector2I(3, 4))?.entity_id
                    ?? new StringName(""),
                new StringName("quest_farmers_plea_encounter"),
                "添加后必须立即重建 coord lookup。"
            );
            _test.False(
                context.TryAddEncounterAnchor(
                    BuildAnchor("another_anchor", new Vector2I(3, 4))
                ),
                "同一 world coord 不得添加第二个 encounter anchor。"
            );
            _test.False(
                context.TryAddEncounterAnchor(
                    BuildAnchor("quest_farmers_plea_encounter", new Vector2I(4, 4))
                ),
                "同一 stable entity_id 不得添加第二个 encounter anchor。"
            );
        }
        finally
        {
            context.Dispose();
        }
    }

    private void TestAbandonQuestRemovesEncountersAndValidatesGuards()
    {
        QuestDefinition sideQuest = BuildQuestDefinition();
        var port = new RecordingQuestCommandPort(sideQuest)
        {
            QuestState = new QuestCommandStateData(
                isActive: true,
                isClaimable: false,
                isCompleted: false,
                isFailed: false
            ),
            HasBoundEncounters = true,
            CompleteSucceeds = true,
        };
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult abandoned = handler.CommandAbandonQuestTyped(sideQuest.QuestId);
            _test.True(abandoned.Ok, $"进行中的可放弃任务应允许放弃。message={abandoned.Message}");
            _test.Eq(abandoned.Message, "已放弃任务《农夫的恳求》。", "放弃成功反馈文案应清晰。");
            _test.Eq(
                string.Join(",", port.Operations),
                "capture,abandon,remove_all,commit",
                "放弃绑定遭遇的任务必须先放弃任务、清理绑定遭遇，再统一提交。"
            );
            _test.True(
                port.CapturedTransaction?.PersistPartyState ?? false,
                "放弃事务必须包含 party。"
            );
            _test.True(
                port.CapturedTransaction?.PersistWorldData ?? false,
                "存在绑定遭遇时放弃事务必须包含 world。"
            );
        }
        finally
        {
            handler.Dispose();
        }

        var rollbackPort = new RecordingQuestCommandPort(sideQuest)
        {
            QuestState = new QuestCommandStateData(true, false, false, false),
            HasBoundEncounters = true,
            CommitSucceeds = false,
        };
        var rollbackHandler = new GameRuntimeQuestCommandHandler();
        rollbackHandler.Setup(rollbackPort);
        try
        {
            RuntimeCommandResult failedCommit = rollbackHandler.CommandAbandonQuestTyped(
                sideQuest.QuestId
            );
            _test.False(failedCommit.Ok, "放弃提交失败时命令必须返回失败。");
            _test.Eq(
                string.Join(",", rollbackPort.Operations),
                "capture,abandon,remove_all,commit,rollback",
                "放弃提交失败必须回滚 party+world 事务。"
            );
        }
        finally
        {
            rollbackHandler.Dispose();
        }

        QuestDefinition mainStoryQuest = BuildQuestDefinition(
            questId: "main_story_probe",
            displayName: "主线试炼",
            tags: new[] { new StringName("main_story") }
        );
        var protectedPort = new RecordingQuestCommandPort(mainStoryQuest)
        {
            QuestState = new QuestCommandStateData(true, false, false, false),
        };
        var protectedHandler = new GameRuntimeQuestCommandHandler();
        protectedHandler.Setup(protectedPort);
        try
        {
            RuntimeCommandResult rejected = protectedHandler.CommandAbandonQuestTyped(
                mainStoryQuest.QuestId
            );
            _test.False(rejected.Ok, "主线任务不可放弃。");
            _test.Eq(rejected.Message, "主线或教学任务不可放弃。", "主线任务拒绝文案必须准确。");
            _test.Eq(protectedPort.Operations.Count, 0, "不可放弃任务不得启动事务。");
        }
        finally
        {
            protectedHandler.Dispose();
        }

        var claimablePort = new RecordingQuestCommandPort(sideQuest)
        {
            QuestState = new QuestCommandStateData(false, true, false, false),
        };
        var claimableHandler = new GameRuntimeQuestCommandHandler();
        claimableHandler.Setup(claimablePort);
        try
        {
            RuntimeCommandResult rejected = claimableHandler.CommandAbandonQuestTyped(
                sideQuest.QuestId
            );
            _test.False(rejected.Ok, "可领奖任务不可放弃。");
            _test.True(
                rejected.Message.Contains("奖励待领取", StringComparison.Ordinal),
                $"可领奖拒绝应给出清晰提示。message={rejected.Message}"
            );
        }
        finally
        {
            claimableHandler.Dispose();
        }
    }

    private void TestCompleteQuestCleansUpLeftoverEncounters()
    {
        QuestDefinition definition = BuildQuestDefinition();
        var port = new RecordingQuestCommandPort(definition)
        {
            HasBoundEncounters = true,
            CompleteSucceeds = true,
        };
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult result = handler.CommandCompleteQuestTyped(definition.QuestId);
            _test.True(result.Ok, $"存在遗留遭遇时非战斗完成应成功。message={result.Message}");
            _test.True(
                port.CapturedTransaction?.PersistWorldData ?? false,
                "存在遗留绑定遭遇时完成任务必须标记 world changed。"
            );
            _test.Eq(
                string.Join(",", port.Operations),
                "capture,complete,remove_all,commit",
                "完成任务时必须同步清理遗留绑定遭遇。"
            );
        }
        finally
        {
            handler.Dispose();
        }
    }

    private void TestMultiAnchorAcceptSpawnsAllAndAppendsCoords()
    {
        QuestDefinition dualQuest = BuildQuestDefinition(
            questId: "dual_hunt",
            displayName: "双路清剿",
            objectives: new[]
            {
                new QuestObjectiveDefinition(
                    "first_pack",
                    "defeat_enemy_in_single_battle",
                    "wolf_pack",
                    3,
                    "farm_wolves",
                    "村南狼群",
                    1
                ),
                new QuestObjectiveDefinition(
                    "second_pack",
                    "defeat_enemy_in_single_battle",
                    "wolf_pack",
                    3,
                    "farm_wolves",
                    "村东狼群",
                    2
                ),
            }
        );
        var port = new RecordingQuestCommandPort(dualQuest)
        {
            SpawnCoords = new[] { new Vector2I(4, 5), new Vector2I(5, 5) },
        };
        var handler = new GameRuntimeQuestCommandHandler();
        handler.Setup(port);
        try
        {
            RuntimeCommandResult result = handler.CommandAcceptQuestTyped(dualQuest.QuestId);
            _test.True(result.Ok, $"多目标遭遇任务应可接取。message={result.Message}");
            _test.Eq(port.SpawnedAnchorIds.Count, 2, "多目标任务应生成全部绑定遭遇锚点。");
            _test.Eq(
                port.SpawnedAnchorIds[0],
                new StringName("quest_dual_hunt_encounter"),
                "首个锚点应保持原有稳定 ID 向后兼容。"
            );
            _test.Eq(
                port.SpawnedAnchorIds[1],
                new StringName("quest_dual_hunt_encounter_second_pack"),
                "第二个起锚点应附带 objective_id 后缀。"
            );
            _test.True(
                result.Message.Contains("（位于坐标 4, 5、5, 5）", StringComparison.Ordinal),
                $"接取反馈应包含生成遭遇坐标。message={result.Message}"
            );
        }
        finally
        {
            handler.Dispose();
        }

        var partialFailPort = new RecordingQuestCommandPort(dualQuest)
        {
            FailOnSpawnCallIndex = 1,
        };
        var partialFailHandler = new GameRuntimeQuestCommandHandler();
        partialFailHandler.Setup(partialFailPort);
        try
        {
            RuntimeCommandResult result = partialFailHandler.CommandAcceptQuestTyped(
                dualQuest.QuestId
            );
            _test.False(result.Ok, "第二个锚点生成失败时接取必须中止。");
            _test.Eq(
                string.Join(",", partialFailPort.Operations),
                "capture,spawn,spawn,remove,rollback",
                "第二个锚点失败必须清理已添加的首个锚点并回滚。"
            );
            _test.Eq(
                partialFailPort.RemovedAnchorId,
                new StringName("quest_dual_hunt_encounter"),
                "失败回滚应清理首个已生成的锚点。"
            );
        }
        finally
        {
            partialFailHandler.Dispose();
        }
    }

    private void TestOutsideStartingAreaPlacementSkipsInteriorAndIsDeterministic()
    {
        var grid = new WorldMapGridSystem();
        grid.Setup(new Vector2I(10, 10), new Vector2I(100, 100));
        var bounds = new Rect2I(400, 400, 200, 200);

        int checks = 0;
        bool foundCenter = QuestAcceptEncounterPlacement.TryFindAvailableCoordOutsideBounds(
            grid,
            new Vector2I(500, 500),
            bounds,
            candidate =>
            {
                checks++;
                return !bounds.HasPoint(candidate);
            },
            out Vector2I centerOutside
        );
        _test.True(foundCenter, "出生区中心应能在外缘找到合法坐标。");
        _test.Eq(centerOutside, new Vector2I(500, 600), "中心点等距时应确定性优先南缘。");
        _test.Eq(checks, 1, "出生区外缘首点可用时应仅检查 1 格而非扫描区内全部格子。");

        int nwChecks = 0;
        bool interiorVisited = false;
        bool foundNearWest = QuestAcceptEncounterPlacement.TryFindAvailableCoordOutsideBounds(
            grid,
            new Vector2I(410, 420),
            bounds,
            candidate =>
            {
                nwChecks++;
                if (bounds.HasPoint(candidate))
                    interiorVisited = true;
                return candidate != new Vector2I(399, 420) && !bounds.HasPoint(candidate);
            },
            out Vector2I nearWestOutside
        );
        _test.True(foundNearWest, "西缘首点被占用时应沿外缘环状扩张找到相邻合法格。");
        _test.Eq(nearWestOutside, new Vector2I(399, 421), "西缘首点被占时应优先南邻外缘格。");
        _test.False(interiorVisited, "外缘扩张不得把出生区内部格子送入判定。");
        _test.True(nwChecks <= 4, $"邻近外缘落点检查次数应极少，实际={nwChecks}。");
    }

    private void TestWorldPortHasAndRemovesMultiObjectiveQuestEncounters()
    {
        var runtime = new GameRuntimeFacade();
        try
        {
            runtime._grid_system.Setup(new Vector2I(8, 8), Vector2I.One);
            runtime.SetupForTestFixture(playerCoord: new Vector2I(4, 4));
            runtime._world_map_data_context.BindRootWorldData(WorldRuntimeData.Empty());
            _test.True(
                runtime._world_map_data_context.TryAddEncounterAnchor(
                    BuildAnchor("quest_farmers_plea_encounter", new Vector2I(4, 5))
                ),
                "应能放入主锚点。"
            );
            _test.True(
                runtime._world_map_data_context.TryAddEncounterAnchor(
                    BuildAnchor("quest_farmers_plea_encounter_pack_two", new Vector2I(5, 5))
                ),
                "应能放入第二目标锚点。"
            );
            _test.True(
                runtime._world_map_data_context.TryAddEncounterAnchor(
                    BuildAnchor("quest_other_encounter", new Vector2I(3, 5))
                ),
                "应能放入其他任务锚点。"
            );

            IGameRuntimeQuestCommandPort port = runtime;
            _test.True(
                port.HasQuestAcceptEncounters("farmers_plea"),
                "端口应能检测到该任务的绑定遭遇锚点。"
            );
            int removedCount = port.RemoveAllQuestAcceptEncounters("farmers_plea");
            _test.Eq(removedCount, 2, "移除应命中主锚点与多目标后缀锚点。");
            _test.False(
                port.HasQuestAcceptEncounters("farmers_plea"),
                "移除后该任务不应再残留绑定遭遇锚点。"
            );
            _test.True(
                runtime._world_map_data_context.GetEncounterAnchorById("quest_other_encounter")
                    != null,
                "移除指定任务锚点不得误删其他任务的锚点。"
            );
        }
        finally
        {
            runtime.Dispose();
        }
    }

    private static QuestDefinition BuildQuestDefinition(
        StringName questId = default,
        string displayName = "农夫的恳求",
        IReadOnlyList<StringName> tags = null,
        IReadOnlyList<QuestObjectiveDefinition> objectives = null
    ) =>
        new(
            questId != null && !questId.IsEmpty ? questId : new StringName("farmers_plea"),
            displayName,
            "测试接取遭遇绑定。",
            "npc_village_chief",
            tags ?? Array.Empty<StringName>(),
            Array.Empty<QuestAcceptRequirementDefinition>(),
            objectives
                ?? new[]
                {
                    new QuestObjectiveDefinition(
                        "defeat_wolves",
                        "defeat_enemy_in_single_battle",
                        "wolf_pack",
                        5,
                        "farm_wolves",
                        "村南受袭农田",
                        1
                    ),
                },
            Array.Empty<QuestRewardDefinition>(),
            false,
            "npc",
            new[] { new StringName("npc_offer") },
            "",
            "",
            "",
            ""
        );

    private static EncounterAnchorData BuildAnchor(StringName anchorId, Vector2I coord) =>
        new()
        {
            entity_id = anchorId,
            display_name = "村南受袭农田",
            world_coord = coord,
            faction_id = "hostile",
            region_tag = "",
            vision_range = 1,
            is_cleared = false,
            encounter_kind = EncounterAnchorData.ToStringName(EncounterAnchorKind.Single),
            encounter_profile_id = "farm_wolves",
            growth_stage = 0,
            suppressed_until_step = 0,
        };

    private sealed class RecordingQuestCommandPort : IGameRuntimeQuestCommandPort
    {
        private readonly QuestCommandDefData _definition;
        private int _spawnCallCount;

        internal RecordingQuestCommandPort(QuestDefinition definition)
        {
            _definition = QuestCommandDefData.FromQuestDefinition(definition);
        }

        internal List<string> Operations { get; } = new();
        internal QuestCommandStateData QuestState { get; set; }
        internal bool AcceptSucceeds { get; set; } = true;
        internal bool AbandonSucceeds { get; set; } = true;
        internal bool CompleteSucceeds { get; set; }
        internal bool HasBoundEncounters { get; set; }
        internal bool SpawnSucceeds { get; set; } = true;
        internal int FailOnSpawnCallIndex { get; set; } = -1;
        internal bool SpawnAsExisting { get; set; }
        internal IReadOnlyList<Vector2I> SpawnCoords { get; set; }
        internal bool CommitSucceeds { get; set; } = true;
        internal RuntimeTransaction CapturedTransaction { get; private set; }
        internal StringName SpawnProfileId { get; private set; } = "";
        internal string SpawnDisplayName { get; private set; } = "";
        internal int SpawnGrowthStage { get; private set; }
        internal StringName SpawnAnchorId { get; private set; } = "";
        internal List<StringName> SpawnedAnchorIds { get; } = new();
        internal StringName RemovedAnchorId { get; private set; } = "";

        public bool IsAvailable() => true;

        public RuntimeCommandResult ValidateQuestAccess(StringName questId, bool accepting) =>
            RuntimeCommandResult.Success();

        public QuestCommandDefData GetQuestCommandDefData(StringName questId) =>
            _definition;

        public QuestCommandStateData GetQuestCommandStateData(StringName questId) =>
            QuestState;

        public int GetWorldStep() => 1;

        public string GetItemDisplayName(StringName itemId) => itemId.ToString();

        public bool AcceptQuestAndSyncParty(StringName questId, bool allowReaccept)
        {
            Operations.Add("accept");
            return AcceptSucceeds;
        }

        public bool AbandonQuestAndSyncParty(StringName questId)
        {
            Operations.Add("abandon");
            return AbandonSucceeds;
        }

        public RuntimeTransactionRollbackState CaptureQuestRollbackState(
            RuntimeTransaction transaction
        )
        {
            Operations.Add("capture");
            CapturedTransaction = transaction;
            return null;
        }

        public QuestAcceptEncounterSpawnResult TryAddQuestAcceptEncounter(
            StringName questId,
            StringName encounterProfileId,
            string encounterDisplayName,
            int encounterGrowthStage,
            StringName encounterAnchorId = default
        )
        {
            int callIndex = _spawnCallCount++;
            Operations.Add("spawn");
            SpawnProfileId = encounterProfileId;
            SpawnDisplayName = encounterDisplayName;
            SpawnGrowthStage = encounterGrowthStage;
            SpawnAnchorId =
                encounterAnchorId != null && !encounterAnchorId.IsEmpty
                    ? encounterAnchorId
                    : QuestAcceptEncounterPlacement.BuildStableAnchorId(questId);
            if (!SpawnSucceeds || callIndex == FailOnSpawnCallIndex)
                return QuestAcceptEncounterSpawnResult.Failure("spawn failed");
            SpawnedAnchorIds.Add(SpawnAnchorId);
            if (SpawnCoords != null && callIndex < SpawnCoords.Count)
            {
                Vector2I coord = SpawnCoords[callIndex];
                return SpawnAsExisting
                    ? QuestAcceptEncounterSpawnResult.ExistingAnchor(SpawnAnchorId, coord)
                    : QuestAcceptEncounterSpawnResult.AddedAnchor(SpawnAnchorId, coord);
            }
            return SpawnAsExisting
                ? QuestAcceptEncounterSpawnResult.ExistingAnchor(SpawnAnchorId)
                : QuestAcceptEncounterSpawnResult.AddedAnchor(SpawnAnchorId);
        }

        public void RemoveQuestAcceptEncounter(StringName encounterAnchorId)
        {
            Operations.Add("remove");
            RemovedAnchorId = encounterAnchorId;
        }

        public bool HasQuestAcceptEncounters(StringName questId) => HasBoundEncounters;

        public int RemoveAllQuestAcceptEncounters(StringName questId)
        {
            Operations.Add("remove_all");
            if (!HasBoundEncounters)
                return 0;
            HasBoundEncounters = false;
            return 1;
        }

        public RuntimeCommitResult CommitQuestTransaction(
            RuntimeTransaction transaction,
            StringName reason
        )
        {
            Operations.Add("commit");
            return CommitSucceeds
                ? new RuntimeCommitResult()
                : new RuntimeCommitResult { CommitError = (int)Error.Failed };
        }

        public void RollbackQuestTransaction(
            RuntimeTransaction transaction,
            RuntimeTransactionRollbackState rollbackState
        )
        {
            Operations.Add("rollback");
        }

        public QuestProgressApplyResultData ApplyDirectQuestProgressAndSyncParty(
            StringName questId,
            StringName objectiveId,
            int progressDelta,
            QuestProgressCommandPayloadData progressPayload
        ) => new();

        public bool CompleteQuestAndSyncParty(StringName questId)
        {
            Operations.Add("complete");
            return CompleteSucceeds;
        }

        public QuestSubmitItemResultData SubmitItemObjectiveAndSyncParty(
            StringName questId,
            StringName objectiveId
        ) => QuestSubmitItemResultData.Failed("unused");

        public QuestClaimResultData ClaimQuestRewardAndSyncParty(StringName questId) =>
            QuestClaimResultData.Failed("unused");

        public Error PersistQuestPartyState() => Error.Ok;

        public void UpdateStatus(string message) { }
    }
}
