using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_settlement_forge_service_regression : LifecycleTestSceneTree
{
    private const string TestConfigPath = "test";
    private const string AshenIntersectionConfigPath = "ashen_intersection";

    private readonly TestHarness _test = new();
    private readonly List<GodotProjectionLease<GDictionary>> _worldDataLeases = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(RunAsync);
    }

    private async void RunAsync()
    {
        try
        {
            TestForgeActionRequestRejectsDefaultStringNames();
            TestMasterReforgeServiceSuccess();
            TestMasterReforgeServiceMissingMaterials();
            await TestSettlementHandlerRoutesMasterReforge();
            await TestSettlementHandlerRoutesGenericForge();
            await TestForgePersistFailureRestoresBothAllocatorsAndRetries();
            await TestNewWorldGenerationExposesMasterReforgeService();
            await TestAshenIntersectionGenerationExposesGenericForgeService();
        }
        catch (Exception exception)
        {
            _test.Fail($"未处理异常：{exception}");
        }
        finally
        {
            DisposeWorldDataLeases();
            RequestTestExit(_test.Finish("Settlement forge service regression"));
        }
    }

    private void TestForgeActionRequestRejectsDefaultStringNames()
    {
        _test.False(
            default(ForgeActionRequest).IsValid,
            "default StringName 组成的 forge request 必须被安全拒绝。"
        );
    }

    private GDictionary ProjectWorldData(GameSession session)
    {
        GodotProjectionLease<GDictionary> lease = session.GetWorldDataLease();
        _worldDataLeases.Add(lease);
        return lease.Value;
    }

    private void DisposeWorldDataLeases()
    {
        for (int index = _worldDataLeases.Count - 1; index >= 0; index--)
            _worldDataLeases[index].Dispose();
        _worldDataLeases.Clear();
    }

    private void TestMasterReforgeServiceSuccess()
    {
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = GetItemDefs();
        IReadOnlyDictionary<StringName, RecipeDefinition> recipeDefs = GetRecipeDefs();
        PartyState partyState = BuildPartyState(6);
        var warehouseService = new PartyWarehouseService();
        warehouseService.Setup(partyState, itemDefs);
        warehouseService.AddItemTyped("bronze_sword", 1);
        warehouseService.AddItemTyped("iron_ore", 2);
        WarehouseBatchSwapResult preflight =
            warehouseService.PreviewBatchSwapEntriesTyped(
                new GArray
                {
                    new GDictionary { ["item_id"] = new StringName("bronze_sword") },
                    new GDictionary { ["item_id"] = new StringName("iron_ore") },
                    new GDictionary { ["item_id"] = new StringName("iron_ore") },
                },
                new GArray
                {
                    new GDictionary { ["item_id"] = new StringName("iron_greatsword") },
                }
            );
        _test.True(
            preflight.Allowed,
            $"重铸前置 batch swap 应允许装备输入和装备产出。error={preflight.ErrorCode} item={preflight.BlockedItemId} instance={preflight.BlockedInstanceId}"
        );

        var forgeService = new SettlementForgeService();
        SettlementServiceResult result = forgeService.ExecuteRecipeResultTyped(
            BuildSettlementRecord(),
            BuildReforgePayload(),
            itemDefs,
            recipeDefs,
            warehouseService,
            partyState,
            new[]
            {
                QuestProgressService.QuestProgressEventData.FromDictionary(
                    new GDictionary
                    {
                        ["event_type"] = "progress",
                        ["quest_id"] = "forge_trial",
                        ["objective_id"] = "reforge_once",
                        ["progress_delta"] = 1,
                        ["target_value"] = 1,
                        ["world_step"] = 1,
                    }
                ),
            }
        );

        _test.True(result.Success, $"重铸服务成功路径应返回 success=true。message={result.Message}");
        _test.True(result.PersistPartyState, "重铸成功后应要求持久化队伍状态。");
        _test.True(result.PersistWorldData, "铸造装备成功后应持久化世界 allocator 状态。");
        _test.Eq(warehouseService.CountItem("bronze_sword"), 0, "重铸成功后应消耗青铜短剑。");
        _test.Eq(warehouseService.CountItem("iron_ore"), 0, "重铸成功后应消耗两份铁矿石。");
        _test.Eq(warehouseService.CountItem("iron_greatsword"), 1, "重铸成功后应产出铁制大剑。");
        _test.True(!string.IsNullOrEmpty(result.Message), "重铸成功应返回反馈信息。");
        _test.Eq(
            DictString(SettlementServiceResultProjection.ProjectInventoryDelta(result), "recipe_id", ""),
            "master_reforge_iron_greatsword",
            "inventory_delta 应记录 recipe_id。"
        );
        _test.Eq(result.QuestProgressEvents.Count, 1, "重铸服务应保留调用方传入的 quest_progress_events。");
    }

    private void TestMasterReforgeServiceMissingMaterials()
    {
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = GetItemDefs();
        IReadOnlyDictionary<StringName, RecipeDefinition> recipeDefs = GetRecipeDefs();
        PartyState partyState = BuildPartyState(6);
        var warehouseService = new PartyWarehouseService();
        warehouseService.Setup(partyState, itemDefs);
        warehouseService.AddItemTyped("bronze_sword", 1);

        var forgeService = new SettlementForgeService();
        SettlementServiceResult result = forgeService.ExecuteRecipeResultTyped(
            BuildSettlementRecord(),
            BuildReforgePayload(),
            itemDefs,
            recipeDefs,
            warehouseService,
            partyState
        );

        _test.False(result.Success, "缺少材料时重铸服务应失败。");
        _test.False(result.PersistPartyState, "重铸失败时不应要求持久化队伍状态。");
        _test.False(result.PersistWorldData, "未执行锻造时不应标记世界变化。");
        _test.True(!string.IsNullOrEmpty(result.Message), "缺少材料时应返回失败信息。");
        _test.Eq(warehouseService.CountItem("bronze_sword"), 1, "失败时不应吞掉已有材料。");
        _test.Eq(warehouseService.CountItem("iron_greatsword"), 0, "失败时不应提前写入产物。");
    }

    private async Task TestSettlementHandlerRoutesMasterReforge()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture("master", BuildPartyState(6), BuildSettlementRecord(true));
        try
        {
            fixture.WarehouseService.AddItemTyped("bronze_sword", 1);
            fixture.WarehouseService.AddItemTyped("iron_ore", 2);

            SettlementServiceEntryData reforgeEntry = FindServiceEntry(
                fixture.Handler.GetSettlementOverviewWindowData("forge_town"),
                "service_master_reforge"
            );
            _test.True(reforgeEntry != null, "据点窗口应暴露 service_master_reforge 服务入口。");
            _test.True(reforgeEntry?.IsEnabled ?? false, "存在可执行配方时，大师重铸入口应可用。");
            _test.Eq(reforgeEntry?.CostLabel ?? "", "按配方材料", "大师重铸入口应显示按配方材料计价。");

            RuntimeCommandResult openResult =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:master_reforge",
                    new GDictionary()
                );
            _test.True(openResult.Ok, "service:master_reforge 首次触发应成功打开 forge modal。");
            _test.Eq(fixture.Runtime.GetActiveModalKind(), RuntimeModalKind.Forge, "首次点击大师重铸服务后应切换到 forge modal。");
            SettlementServiceWindowData masterForgeWindowData =
                fixture.Handler.GetForgeWindowDataTyped();
            _test.True(masterForgeWindowData.IsValid, "打开 forge modal 后应能读取 forge window data。");
            _test.True(
                masterForgeWindowData.Entries.Count > 0,
                "forge window data 应暴露可选配方。"
            );
            _test.Eq(fixture.WarehouseService.CountItem("iron_greatsword"), 0, "仅打开 forge modal 时不应提前产出铁制大剑。");

            RuntimeCommandResult commandResult =
                fixture.Handler.CommandExecuteForgeActionRuntimeTyped(
                    new ForgeActionRequest(
                        new StringName("forge_town"),
                        new StringName("service:master_reforge"),
                        new StringName("service:master_reforge"),
                        default,
                        new StringName("master_reforge_iron_greatsword")
                    )
                );
            _test.True(
                commandResult.Ok,
                $"forge modal 提交配方后应成功执行重铸。message={commandResult.Message}"
            );
            _test.Eq(fixture.Runtime.GetActiveModalKind(), RuntimeModalKind.Forge, "执行重铸后应继续停留在 forge modal。");
            _test.Eq(fixture.WarehouseService.CountItem("iron_greatsword"), 1, "通过 handler 执行后应真正产出铁制大剑。");
            _test.False(fixture.GameSession.HasPendingSave(), "重铸成功后应提交队伍状态持久化。");
            _test.True(fixture.Runtime.GetPartyState() == fixture.Runtime._character_management.GetPartyState(), "重铸成功后应同步角色管理侧队伍状态。");
            _test.True(!string.IsNullOrEmpty(fixture.Runtime.GetSettlementFeedbackText()), "handler 应把重铸反馈写入据点窗口。");
            _test.True(!string.IsNullOrEmpty(fixture.Runtime.GetStatusText()), "handler 应刷新重铸完成状态。");

            fixture.Handler.OnForgeWindowClosed();
            _test.Eq(fixture.Runtime.GetActiveModalKind(), RuntimeModalKind.Settlement, "关闭 forge modal 后应返回 settlement modal。");
        }
        finally
        {
            await DisposeFixture(fixture);
        }
    }

    private async Task TestSettlementHandlerRoutesGenericForge()
    {
        PartyState partyState = BuildPartyState(10);
        AddMemberToParty(partyState, "mage", "Mage");
        RuntimeFixture fixture = await BuildRuntimeFixture("generic", partyState, BuildSettlementRecord(true, true));
        try
        {
            fixture.WarehouseService.AddItemTyped("iron_ore", 2);
            fixture.WarehouseService.AddItemTyped("hardwood_lumber", 1);
            fixture.WarehouseService.AddItemTyped("whetstone", 1);
            fixture.WarehouseService.AddItemTyped("forge_coal", 1);

            SettlementServiceEntryData genericEntry = FindServiceEntry(
                fixture.Handler.GetSettlementOverviewWindowData("forge_town"),
                "service_repair_gear"
            );
            _test.True(genericEntry != null, "据点窗口应暴露通用 forge 服务入口。");
            _test.True(genericEntry?.IsEnabled ?? false, "存在通用 forge 配方时，service_repair_gear 应可用。");
            _test.Eq(genericEntry?.CostLabel ?? "", "按配方材料", "通用 forge 入口应显示按配方材料计价。");

            RuntimeCommandResult openResult =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    "service:repair_gear",
                    new GDictionary { ["member_id"] = "mage" }
                );
            _test.True(
                openResult.Ok,
                $"service:repair_gear 首次触发应成功打开 forge modal。message={openResult.Message}"
            );
            _test.Eq(fixture.Runtime.GetActiveModalKind(), RuntimeModalKind.Forge, "首次点击通用 forge 服务后应切换到 forge modal。");
            SettlementServiceWindowData forgeWindowData =
                fixture.Handler.GetForgeWindowDataTyped();
            _test.Eq(
                forgeWindowData.ActionId.ToString(),
                "service:repair_gear",
                "通用 forge modal 应保留原始 action_id。"
            );
            _test.Eq(
                forgeWindowData.DefaultMemberId.ToString(),
                "mage",
                "通用 forge modal 应保留据点窗口选择的默认成员。"
            );
            string selectedMemberId = forgeWindowData.SelectedMemberId.ToString();
            _test.Eq(selectedMemberId, "mage", "通用 forge modal 应保留据点窗口选择的当前成员。");
            _test.True(
                !string.IsNullOrEmpty(forgeWindowData.Title),
                "通用 forge modal 应提供标题。"
            );
            _test.True(
                forgeWindowData.Entries.Count > 0,
                "通用 forge window data 应暴露可选配方。"
            );
            HashSet<string> recipeIds = CollectRecipeIds(forgeWindowData.Entries);
            _test.True(recipeIds.Contains("forge_smith_iron_greatsword"), "通用 forge modal 应继续暴露铁制大剑配方。");
            _test.True(recipeIds.Contains("forge_militia_axe"), "通用 forge modal 应暴露民兵手斧配方。");
            _test.True(recipeIds.Contains("forge_watchman_mace"), "通用 forge modal 应暴露卫兵钉锤配方。");

            RuntimeCommandResult commandResult =
                fixture.Handler.CommandExecuteForgeActionRuntimeTyped(
                    new ForgeActionRequest(
                        new StringName("forge_town"),
                        new StringName("service:repair_gear"),
                        new StringName("service:repair_gear"),
                        new StringName(selectedMemberId),
                        new StringName("forge_militia_axe")
                    )
                );
            _test.True(
                commandResult.Ok,
                $"forge modal 提交通用配方后应成功执行锻造。message={commandResult.Message}"
            );
            _test.Eq(fixture.Runtime.GetActiveModalKind(), RuntimeModalKind.Forge, "执行通用 forge 后应继续停留在 forge modal。");
            _test.Eq(fixture.WarehouseService.CountItem("iron_ore"), 1, "通用 forge 成功后应按配方扣除铁矿石。");
            _test.Eq(fixture.WarehouseService.CountItem("hardwood_lumber"), 0, "通用 forge 成功后应消耗硬木板。");
            _test.Eq(fixture.WarehouseService.CountItem("whetstone"), 0, "通用 forge 成功后应消耗磨刃石。");
            _test.Eq(fixture.WarehouseService.CountItem("militia_axe"), 1, "通用 forge 成功后应真正产出民兵手斧。");
            _test.False(fixture.GameSession.HasPendingSave(), "通用 forge 成功后应提交队伍状态持久化。");
            _test.True(fixture.Runtime.GetPartyState() == fixture.Runtime._character_management.GetPartyState(), "通用 forge 成功后应同步角色管理侧队伍状态。");
            _test.True(!string.IsNullOrEmpty(fixture.Runtime.GetSettlementFeedbackText()), "handler 应把通用 forge 反馈写入据点窗口。");
            _test.True(!string.IsNullOrEmpty(fixture.Runtime.GetStatusText()), "handler 应刷新通用 forge 完成状态。");

            fixture.Handler.OnForgeWindowClosed();
            _test.Eq(fixture.Runtime.GetActiveModalKind(), RuntimeModalKind.Settlement, "关闭通用 forge modal 后应返回 settlement modal。");
        }
        finally
        {
            await DisposeFixture(fixture);
        }
    }

    private async Task TestForgePersistFailureRestoresBothAllocatorsAndRetries()
    {
        RuntimeFixture fixture = await BuildRuntimeFixture(
            "rollback", BuildPartyState(8), BuildSettlementRecord(true)
        );
        try
        {
            GameRuntimeFacade runtime = fixture.Runtime;
            GameSession session = fixture.GameSession;
            runtime.SyncPartyStateServices();
            runtime.GetPartyState().SetGold(200);
            fixture.WarehouseService.AddItemTyped("bronze_sword", 1);
            fixture.WarehouseService.AddItemTyped("iron_ore", 2);
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.forge.baseline"), Error.Ok,
                "锻造回滚前应持久化真实材料实例。");
            _test.True(fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                "service:master_reforge", new GDictionary()).Ok,
                "锻造回滚前应打开正式 forge modal。");

            int sessionSerial = session.GetNextEquipmentInstanceSerial();
            runtime._world_map_data_context.RootRuntimeData.AdvanceNextEquipmentInstanceSerial(sessionSerial + 20);
            int runtimeSerial = runtime._world_map_data_context.RootRuntimeData.NextEquipmentInstanceSerial;
            int originalGold = runtime.GetPartyState().GetGold();
            var request = new ForgeActionRequest(
                "forge_town", "service:master_reforge", "service:master_reforge",
                default, "master_reforge_iron_greatsword"
            );

            session.fail_payload_write = true;
            RuntimeCommandResult failure = fixture.Handler.CommandExecuteForgeActionRuntimeTyped(request);
            _test.Eq(failure.Code, RuntimeCommandCode.PersistenceFailure,
                "铸造成功但写盘失败时应返回持久化失败。");
            _test.Eq(session.GetNextEquipmentInstanceSerial(), sessionSerial,
                "失败必须恢复 session allocator baseline。");
            _test.Eq(runtime._world_map_data_context.RootRuntimeData.NextEquipmentInstanceSerial, runtimeSerial,
                "失败必须恢复独立的 runtime allocator baseline。");
            _test.Eq(fixture.WarehouseService.CountItem("bronze_sword"), 1,
                "失败必须退回原装备材料。");
            _test.Eq(fixture.WarehouseService.CountItem("iron_ore"), 2,
                "失败必须退回原堆叠材料。");
            _test.Eq(fixture.WarehouseService.CountItem("iron_greatsword"), 0,
                "失败不得残留铸造产物。");
            _test.Eq(runtime.GetPartyState().GetGold(), originalGold, "失败不得改变金币。");
            _test.True(ReferenceEquals(session.GetPartyState(), runtime.GetPartyState()),
                "失败后 session/runtime 必须采用同一 party 根。");
            _test.False(session.HasPendingSave(), "失败应恢复原干净保存状态。");

            session.fail_payload_write = false;
            RuntimeCommandResult retry = fixture.Handler.CommandExecuteForgeActionRuntimeTyped(request);
            _test.True(retry.Ok, $"失败后应能重新锻造一次：{retry.Message}");
            _test.Eq(fixture.WarehouseService.CountItem("iron_greatsword"), 1,
                "重试应只产出一件装备。");
            int committedSerial = session.GetNextEquipmentInstanceSerial();
            _test.Eq(committedSerial, runtimeSerial + 1, "重试应只消耗一个新实例序号。");
            _test.Eq((Error)runtime.FlushCanonicalRuntimeState("test.forge.retry_flush"), Error.Ok,
                "重试成功后应能完整 flush。");
            _test.Eq((Error)session.LoadSave(session.GetActiveSaveId()), Error.Ok,
                "锻造提交后应能重新读档。");
            runtime.SetPartyState(session.GetPartyState());
            _test.Eq(fixture.WarehouseService.CountItem("bronze_sword"), 0,
                "读档后装备材料应只扣除一次。");
            _test.Eq(fixture.WarehouseService.CountItem("iron_ore"), 0,
                "读档后堆叠材料应只扣除一次。");
            _test.Eq(fixture.WarehouseService.CountItem("iron_greatsword"), 1,
                "读档后铸造产物应恰好一件。");
            _test.Eq(runtime.GetPartyState().GetGold(), originalGold, "读档后金币应保持正确。");
            _test.Eq(session.GetNextEquipmentInstanceSerial(), committedSerial,
                "读档后 allocator 序号应保留已提交值。");
        }
        finally
        {
            fixture.GameSession.fail_payload_write = false;
            await DisposeFixture(fixture);
        }
    }

    private async Task TestNewWorldGenerationExposesMasterReforgeService()
    {
        GameSession gameSession = await InstallGameSession("ForgeGameSession");
        try
        {
            int createError = gameSession.CreateNewSave(TestConfigPath, "test", "大师重铸入口验证");
            _test.Eq(createError, (int)Error.Ok, "创建带重铸入口验证的新世界应成功。");
            if (createError == (int)Error.Ok)
            {
                bool foundReforgeService = false;
                foreach (GDictionary settlement in Dictionaries(DictArray(ProjectWorldData(gameSession), "settlements")))
                {
                    foreach (GDictionary service in Dictionaries(DictArray(settlement, "available_services")))
                    {
                        if (DictString(service, "interaction_script_id", "") == "service_master_reforge")
                        {
                            foundReforgeService = true;
                            break;
                        }
                    }
                    if (foundReforgeService)
                    {
                        break;
                    }
                }
                _test.True(foundReforgeService, "新生成世界的 available_services 应包含 service_master_reforge。");
            }
        }
        finally
        {
            await DisposeGameSession(gameSession, "清理重铸入口验证存档应成功。");
        }
    }

    private async Task TestAshenIntersectionGenerationExposesGenericForgeService()
    {
        GameSession gameSession = await InstallGameSession("AshenForgeGameSession");
        try
        {
            int createError = gameSession.CreateNewSave(AshenIntersectionConfigPath, "ashen_intersection", "通用 forge 入口验证");
            _test.Eq(createError, (int)Error.Ok, "创建灰烬交界世界应成功。");
            if (createError == (int)Error.Ok)
            {
                GDictionary worldData = ProjectWorldData(gameSession);
                Vector2I playerStartCoord = DictVector2I(worldData, "player_start_coord", Vector2I.Zero);
                GDictionary startSettlement = FindSettlementCoveringCoord(DictArray(worldData, "settlements"), playerStartCoord);
                GDictionary genericEntry = FindWorldDataServiceEntry(
                    DictArray(startSettlement, "available_services"),
                    "service_repair_gear"
                );
                _test.True(startSettlement.Count > 0, "灰烬交界的起始坐标应落在一个据点上。");
                _test.True(genericEntry.Count > 0, "灰烬交界的起始据点应暴露通用 forge 服务入口。");
            }
        }
        finally
        {
            await DisposeGameSession(gameSession, "清理通用 forge 入口验证存档应成功。");
        }
    }

    private async Task<RuntimeFixture> BuildRuntimeFixture(string suffix, PartyState partyState, GDictionary settlementRecord)
    {
        GameSession gameSession = await InstallGameSession($"ForgeHandlerGameSession_{suffix}");
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = gameSession.GetItemDefsTyped();
        GDictionary worldData = BuildWorldData(settlementRecord);
        ConfigureSessionForRuntimeTest(gameSession, $"forge_handler_{suffix}", worldData, partyState);

        var runtime = new GameRuntimeFacade();
        runtime.SetupForTestFixture(
            gameSession: gameSession,
            partyState: partyState,
            playerCoord: Vector2I.Zero,
            selectedCoord: Vector2I.Zero,
            playerFactionId: "player"
        );
        runtime.SetActiveSettlementId("forge_town");
        runtime.SetRuntimeActiveModalKind(RuntimeModalKind.Settlement);
        runtime._world_map_data_context.BindRootWorldData(worldData);
        var contextGrid = new WorldMapGridSystem();
        runtime._world_map_data_context.SyncActiveWorldContext(
            gameSession._generation_definition,
            contextGrid,
            Vector2I.Zero,
            Vector2I.Zero
        );
        runtime._fog_system.Setup(new Vector2I(8, 8));
        runtime._fog_system.RebuildVisibilityForFaction(
            "player",
            new[] { new VisionSourceData("test_forge_visibility", Vector2I.Zero, 1, "player") }
        );
        runtime._character_management.setup(
            partyState,
            gameSession.GetContentCatalogTyped().GetSkillDefinitionsTyped(),
            gameSession.GetProfessionDefsTyped(),
            gameSession.GetAchievementDefsTyped(),
            itemDefs,
            gameSession.GetQuestDefsTyped(),
            default,
            gameSession.GetProgressionIdentityCatalogTyped()
        );
        runtime._party_warehouse_service.Setup(partyState, itemDefs);
        runtime._settlement_command_handler.SetupRuntime(runtime);

        return new RuntimeFixture(runtime, gameSession, runtime._settlement_command_handler, runtime._party_warehouse_service);
    }

    private static void ConfigureSessionForRuntimeTest(GameSession gameSession, string saveId, GDictionary worldData, PartyState partyState)
    {
        gameSession.ConfigureRuntimeWorldForTests(
            saveId,
            TestConfigPath,
            worldData,
            partyState,
            "forge_handler_test",
            "Forge Handler Test",
            new Vector2I(8, 8),
            TestWorldGenerationDefinitionFactory.Load(TestConfigPath)
        );
    }

    private async Task<GameSession> InstallGameSession(string nodeName)
    {
        foreach (Node child in Root.GetChildren())
        {
            if (child.Name == nodeName)
            {
                child.QueueFree();
            }
        }
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot(nodeName);
        Root.AddChild(gameSession);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
        return gameSession;
    }

    private async Task DisposeFixture(RuntimeFixture fixture)
    {
        fixture.GameSession?.DiscardPendingSave();
        fixture.Runtime?.Dispose();
        await DisposeGameSession(fixture.GameSession, "清理 forge handler 验证存档应成功。");
    }

    private async Task DisposeGameSession(GameSession gameSession, string clearMessage)
    {
        if (gameSession == null)
        {
            return;
        }
        int clearError = gameSession.ClearPersistedGame();
        _test.Eq(clearError, (int)Error.Ok, clearMessage);
        gameSession.QueueFree();
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static GDictionary BuildSettlementRecord(bool includeMasterServiceEntry = false, bool includeGenericServiceEntry = false)
    {
        var serviceNpcs = new GArray
        {
            new GDictionary
            {
                ["npc_id"] = "npc_blacksmith",
                ["display_name"] = "灰烬铁匠",
                ["service_type"] = "锻火",
                ["interaction_script_id"] = "service_repair_gear",
                ["facility_id"] = "ash_forge",
                ["facility_name"] = "灰烬工坊",
            },
            new GDictionary
            {
                ["npc_id"] = "npc_master_smith",
                ["display_name"] = "大师铁匠",
                ["service_type"] = "重铸",
                ["interaction_script_id"] = "service_master_reforge",
                ["facility_id"] = "ash_forge",
                ["facility_name"] = "灰烬工坊",
            },
        };
        var facility = new GDictionary
        {
            ["facility_id"] = "ash_forge",
            ["display_name"] = "灰烬工坊",
            ["category"] = "support",
            ["interaction_type"] = "craft",
            ["slot_tag"] = "support",
            ["service_npcs"] = serviceNpcs,
        };
        var availableServices = new GArray();
        if (includeGenericServiceEntry)
        {
            availableServices.Add(
                new GDictionary
                {
                    ["action_id"] = "service:repair_gear",
                    ["facility_id"] = "ash_forge",
                    ["facility_name"] = "灰烬工坊",
                    ["npc_id"] = "npc_blacksmith",
                    ["npc_name"] = "灰烬铁匠",
                    ["service_type"] = "锻火",
                    ["interaction_script_id"] = "service_repair_gear",
                }
            );
        }
        if (includeMasterServiceEntry)
        {
            availableServices.Add(
                new GDictionary
                {
                    ["action_id"] = "service:master_reforge",
                    ["facility_id"] = "ash_forge",
                    ["facility_name"] = "灰烬工坊",
                    ["npc_id"] = "npc_master_smith",
                    ["npc_name"] = "大师铁匠",
                    ["service_type"] = "重铸",
                    ["interaction_script_id"] = "service_master_reforge",
                }
            );
        }
        return new GDictionary
        {
            ["entity_id"] = "settlement_forge_town",
            ["template_id"] = "test_forge_town",
            ["settlement_id"] = "forge_town",
            ["display_name"] = "灰烬镇",
            ["tier"] = 1,
            ["tier_name"] = "村镇",
            ["faction_id"] = "neutral",
            ["country_id"] = "",
            ["origin"] = Vector2I.Zero,
            ["footprint_size"] = Vector2I.One,
            ["facilities"] = new GArray { facility },
            ["service_npcs"] = serviceNpcs,
            ["available_services"] = availableServices,
            ["is_player_start"] = true,
            ["settlement_state"] = BuildSettlementState(),
        };
    }

    private static GDictionary BuildWorldData(GDictionary settlementRecord)
    {
        return new GDictionary
        {
            ["map_seed"] = 1,
            ["world_step"] = 0,
            ["next_equipment_instance_serial"] = 1,
            ["active_submap_id"] = "",
            ["submap_return_stack"] = new GArray(),
            ["settlements"] = new GArray { settlementRecord },
            ["world_events"] = new GArray(),
            ["encounter_anchors"] = new GArray(),
            ["resource_nodes"] = new GArray(),
            ["mounted_submaps"] = new GDictionary(),
            ["world_npcs"] = new GArray(),
            ["player_start_coord"] = Vector2I.Zero,
            ["player_start_settlement_id"] = "forge_town",
            ["player_start_settlement_name"] = "灰烬镇",
            ["fog_states"] = new GDictionary
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new GDictionary(),
            },
        };
    }

    private static GDictionary BuildSettlementState()
    {
        return new GDictionary
        {
            ["visited"] = true,
            ["reputation"] = 0,
            ["active_conditions"] = new GArray(),
            ["cooldowns"] = new GDictionary(),
            ["shop_states"] = new GDictionary(),
        };
    }

    private static GDictionary BuildReforgePayload()
    {
        return new GDictionary
        {
            ["facility_id"] = "ash_forge",
            ["facility_name"] = "灰烬工坊",
            ["npc_id"] = "npc_master_smith",
            ["npc_name"] = "大师铁匠",
            ["service_type"] = "重铸",
            ["interaction_script_id"] = "service_master_reforge",
        };
    }

    private static PartyState BuildPartyState(int storageSpace)
    {
        var partyState = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
        };
        var hero = new PartyMemberState
        {
            member_id = "hero",
            display_name = "Hero",
        };
        var progression = new UnitProgress
        {
            unit_id = "hero",
            display_name = "Hero",
            unit_base_attributes = new UnitBaseAttributes(),
        };
        progression.unit_base_attributes.custom_stats["storage_space"] = storageSpace;
        hero.progression = progression;
        partyState.SetMemberState(hero);
        return partyState;
    }

    private static void AddMemberToParty(PartyState partyState, StringName memberId, string displayName)
    {
        var member = new PartyMemberState
        {
            member_id = memberId,
            display_name = displayName,
            progression = new UnitProgress
            {
                unit_id = memberId,
                display_name = displayName,
            },
        };
        partyState.SetMemberState(member);
        if (!partyState.active_member_ids.Contains(memberId))
        {
            partyState.active_member_ids.Add(memberId);
        }
    }

    private static IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefs() =>
        GameSessionTestFactory.GetProcessSnapshot().Items;

    private static IReadOnlyDictionary<StringName, RecipeDefinition> GetRecipeDefs() =>
        GameSessionTestFactory.GetProcessSnapshot().Recipes;

    // World data records stay Godot dictionaries: this reads the raw spawn payload, not window data.
    private static GDictionary FindWorldDataServiceEntry(
        GArray services,
        string interactionScriptId
    )
    {
        foreach (GDictionary serviceData in Dictionaries(services))
        {
            if (DictString(serviceData, "interaction_script_id", "") == interactionScriptId)
                return serviceData;
        }
        return new GDictionary();
    }

    private static SettlementServiceEntryData FindServiceEntry(
        SettlementOverviewWindowData windowData,
        string interactionScriptId
    )
    {
        if (windowData == null)
            return null;
        foreach (SettlementServiceEntryData service in windowData.Services)
        {
            if (service.InteractionScriptId.ToString() == interactionScriptId)
                return service;
        }
        return null;
    }

    private static GDictionary FindSettlementCoveringCoord(GArray settlements, Vector2I coord)
    {
        foreach (GDictionary settlement in Dictionaries(settlements))
        {
            Vector2I origin = DictVector2I(settlement, "origin", Vector2I.Zero);
            Vector2I footprintSize = DictVector2I(settlement, "footprint_size", Vector2I.One);
            var rect = new Rect2I(origin, footprintSize);
            if (rect.HasPoint(coord))
            {
                return settlement;
            }
        }
        return new GDictionary();
    }

    private static HashSet<string> CollectRecipeIds(
        IReadOnlyList<SettlementServiceWindowEntryData> entries
    )
    {
        var recipeIds = new HashSet<string>();
        foreach (SettlementServiceWindowEntryData entryData in entries)
        {
            if (entryData.Selection is SettlementForgeSelectionData forgeSelection)
            {
                recipeIds.Add(forgeSelection.RecipeId.ToString());
            }
        }
        return recipeIds;
    }

    private static IEnumerable<GDictionary> Dictionaries(GArray values)
    {
        if (values == null)
        {
            yield break;
        }
        foreach (Variant value in values)
        {
            if (value.VariantType == Variant.Type.Dictionary)
            {
                yield return value.AsGodotDictionary();
            }
        }
    }

    private static GArray DictArray(GDictionary dictionary, string key)
    {
        return dictionary != null
            && dictionary.ContainsKey(key)
            && dictionary[key].VariantType == Variant.Type.Array
                ? dictionary[key].AsGodotArray()
                : new GArray();
    }

    private static GDictionary DictDictionary(GDictionary dictionary, string key)
    {
        return dictionary != null
            && dictionary.ContainsKey(key)
            && dictionary[key].VariantType == Variant.Type.Dictionary
                ? dictionary[key].AsGodotDictionary()
                : new GDictionary();
    }

    private static bool DictBool(GDictionary dictionary, string key, bool fallback)
    {
        return dictionary != null && dictionary.ContainsKey(key)
            ? dictionary[key].AsBool()
            : fallback;
    }

    private static string DictString(GDictionary dictionary, string key, string fallback)
    {
        return dictionary != null && dictionary.ContainsKey(key)
            ? dictionary[key].AsString()
            : fallback;
    }

    private static Vector2I DictVector2I(GDictionary dictionary, string key, Vector2I fallback)
    {
        return dictionary != null && dictionary.ContainsKey(key)
            ? dictionary[key].AsVector2I()
            : fallback;
    }

    private sealed class RuntimeFixture
    {
        public RuntimeFixture(
            GameRuntimeFacade runtime,
            GameSession gameSession,
            GameRuntimeSettlementCommandHandler handler,
            PartyWarehouseService warehouseService)
        {
            Runtime = runtime;
            GameSession = gameSession;
            Handler = handler;
            WarehouseService = warehouseService;
        }

        public GameRuntimeFacade Runtime { get; }
        public GameSession GameSession { get; }
        public GameRuntimeSettlementCommandHandler Handler { get; }
        public PartyWarehouseService WarehouseService { get; }
    }
}
