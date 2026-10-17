using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_recruitment_transaction_regression : LifecycleTestSceneTree
{
    private const string TestConfigPath = "test";
    private const string SettlementId = "recruitment_fixture_city";
    private const string ActionId = "service:recruitment";
    private const string CandidateId = "first_companion";
    private const string CandidateMemberId = "companion_guard_01";

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(RunAsync);
    }

    private async void RunAsync()
    {
        RuntimeFixture fixture = null;
        try
        {
            fixture = await BuildRuntimeFixture();
            await TestPersistFailureRollbackRetryAndDiskRead(fixture);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            if (fixture != null)
                await DisposeFixture(fixture);
            RequestTestExit(_test.Finish("Recruitment transaction regression"));
        }
    }

    private async Task TestPersistFailureRollbackRetryAndDiskRead(RuntimeFixture fixture)
    {
        RuntimeCommandResult open = fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
            ActionId,
            new GDictionary()
        );
        _test.True(open.Ok, $"实际位于工会据点时应能打开招募。message={open.Message}");
        _test.Eq(
            fixture.Runtime.GetActiveModalKind(),
            RuntimeModalKind.Shop,
            "招募复用正式 ShopWindow modal。"
        );
        SettlementServiceWindowData context = fixture.Runtime.GetActiveShopContext();
        _test.Eq(context.PanelKind, SettlementPanelKind.Recruitment, "应打开 typed 招募面板。");
        _test.Eq(context.Entries.Count, 1, "生产目录应列出唯一候选人。");

        var request = new SettlementRecruitmentActionRequest(
            new SettlementActionRequest(
                context.SettlementId,
                context.ActionId,
                context.ActionId,
                "",
                0,
                SettlementSubmissionSource.Recruitment
            ),
            CandidateId
        );

        fixture.GameSession.fail_payload_write = true;
        RuntimeCommandResult failed = fixture.Handler.CommandRecruitCandidateRuntimeTyped(request);
        _test.False(failed.Ok, "招募写盘失败时命令必须失败。");
        _test.Eq(
            fixture.Runtime.GetPartyState().GetGold(),
            100,
            "写盘失败应回滚80金币扣款。"
        );
        _test.False(
            fixture.Runtime.GetPartyState().HasMemberState(CandidateMemberId),
            "写盘失败应回滚新队友。"
        );
        _test.Eq(
            ReadNextEquipmentSerial(fixture.GameSession),
            1,
            "写盘失败应连同两件装备消耗的实例序列一起回滚。"
        );
        _test.Eq(
            fixture.Runtime._world_map_data_context.RootRuntimeData.NextEquipmentInstanceSerial,
            1,
            "写盘失败应同时回滚运行时根世界的装备实例序列。"
        );
        _test.Eq(
            fixture.Runtime.GetActiveModalKind(),
            RuntimeModalKind.Shop,
            "写盘失败应恢复招募面板，允许重试。"
        );

        fixture.GameSession.fail_payload_write = false;
        SettlementServiceWindowData retryContext = fixture.Runtime.GetActiveShopContext();
        var retryRequest = new SettlementRecruitmentActionRequest(
            new SettlementActionRequest(
                retryContext.SettlementId,
                retryContext.ActionId,
                retryContext.ActionId,
                "",
                0,
                SettlementSubmissionSource.Recruitment
            ),
            CandidateId
        );
        RuntimeCommandResult retry = fixture.Handler.CommandRecruitCandidateRuntimeTyped(
            retryRequest
        );
        _test.True(retry.Ok, $"解除写盘故障后应能重试招募。message={retry.Message}");

        PartyState committedParty = fixture.Runtime.GetPartyState();
        PartyMemberState companion = committedParty.GetMemberState(CandidateMemberId);
        _test.Eq(committedParty.GetGold(), 20, "重试成功后应准确扣除80金币。");
        _test.Eq(committedParty.active_member_ids.Count, 2, "主角与首名队友应组成两人上阵队伍。");
        _test.True(
            committedParty.active_member_ids.Contains(CandidateMemberId),
            "首名队友应真实进入上阵名单。"
        );
        _test.True(
            companion?.progression?.GetSkillProgress("warrior_heavy_strike")?.is_learned == true,
            "首名队友的重击应可用。"
        );
        _test.Eq(
            companion?.equipment_state?.GetEquippedItemId("main_hand") ?? new StringName(""),
            new StringName("steel_longsword"),
            "首名队友应真实装备钢制长剑。"
        );
        _test.Eq(
            companion?.equipment_state?.GetEquippedItemId("body") ?? new StringName(""),
            new StringName("leather_jerkin"),
            "首名队友应真实装备皮革短甲。"
        );
        _test.Eq(
            ReadNextEquipmentSerial(fixture.GameSession),
            3,
            "成功招募两件装备应只消费两个稳定实例ID。"
        );
        _test.Eq(
            fixture.Runtime._world_map_data_context.RootRuntimeData.NextEquipmentInstanceSerial,
            3,
            "成功招募应在提交前推进运行时根世界的装备实例序列。"
        );

        int readError = fixture.GameSession.ReadSavePayload(
            fixture.GameSession.GetActiveSavePath(),
            out Dictionary<string, object> payload,
            false
        );
        _test.Eq(readError, (int)Error.Ok, "招募成功后应能读取实际保存文件。");
        IReadOnlyDictionary<string, object> partyPayload = ReadDictionary(payload, "party_state");
        using GodotProjectionLease<GDictionary> partyLease =
            RuntimePlainPayload.ProjectDictionaryLease(
                partyPayload,
                "RecruitmentTransaction.DiskParty",
                LifetimeDomain.Request,
                "run_recruitment_transaction_regression.disk_party"
            );
        PartyState restored = PartyState.FromDictionary(partyLease.Value);
        PartyMemberState restoredCompanion = restored?.GetMemberState(CandidateMemberId);
        _test.True(restoredCompanion != null, "从实际保存文件读取时应恢复首名队友。");
        _test.Eq(restored?.GetGold() ?? -1, 20, "从实际保存文件读取时应保留招募扣款。");
        _test.Eq(restored?.active_member_ids.Count ?? -1, 2, "读档后仍应是两人上阵。");
        _test.Eq(
            restoredCompanion?.equipment_state?.GetEquippedItemId("main_hand")
                ?? new StringName(""),
            new StringName("steel_longsword"),
            "读档后应保留首名队友装备。"
        );
        _test.True(
            restoredCompanion?.progression?.GetSkillProgress("warrior_heavy_strike")?.is_learned
                == true,
            "读档后应保留首名队友技能。"
        );
        await Task.CompletedTask;
    }

    private async Task<RuntimeFixture> BuildRuntimeFixture()
    {
        GameSession gameSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            "RecruitmentTransactionGameSession"
        );
        gameSession.Name = "RecruitmentTransactionGameSession";
        Root.AddChild(gameSession);
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);

        PartyState party = BuildParty();
        GDictionary settlement = BuildSettlementRecord();
        GDictionary worldData = BuildWorldData(settlement);
        gameSession.ConfigureRuntimeWorldForTests(
            "recruitment_transaction",
            TestConfigPath,
            worldData,
            party,
            "recruitment_transaction_test",
            "Recruitment Transaction Test",
            new Vector2I(8, 8),
            TestWorldGenerationDefinitionFactory.Load(TestConfigPath)
        );

        var runtime = new GameRuntimeFacade
        {
            _generation_definition = gameSession._generation_definition,
        };
        runtime.SetupForTestFixture(
            gameSession,
            party,
            Vector2I.Zero,
            Vector2I.Zero,
            "player"
        );
        runtime.SetActiveSettlementId(SettlementId);
        runtime.SetRuntimeActiveModalKind(RuntimeModalKind.Settlement);
        runtime._world_map_data_context.BindRootWorldData(worldData);
        GameContentCatalog content = gameSession.GetContentCatalogTyped();
        runtime._world_map_data_context.ConfigureEncounterChallenges(
            new EncounterChallengeCatalog(
                content.GetBattleEncounterDefinitions(),
                content.GetEncounterRosterDefinitions(),
                content.GetEnemyTemplateDefinitions()
            )
        );
        runtime._world_map_data_context.SyncActiveWorldContext(
            gameSession._generation_definition,
            runtime._grid_system,
            Vector2I.Zero,
            Vector2I.Zero
        );
        runtime._fog_system.Setup(new Vector2I(8, 8));
        runtime._fog_system.RebuildVisibilityForFaction(
            "player",
            new[] { new VisionSourceData("recruitment_transaction", Vector2I.Zero, 6, "player") }
        );
        IReadOnlyDictionary<StringName, ItemDefinition> items = gameSession.GetItemDefsTyped();
        runtime._character_management.setup(
            party,
            content.GetSkillDefinitionsTyped(),
            gameSession.GetProfessionDefsTyped(),
            gameSession.GetAchievementDefsTyped(),
            items,
            gameSession.GetQuestDefsTyped(),
            gameSession.AllocateEquipmentInstanceId,
            gameSession.GetProgressionIdentityCatalogTyped()
        );
        runtime._party_warehouse_service.Setup(
            party,
            items,
            gameSession.AllocateEquipmentInstanceId
        );
        runtime._party_item_use_service.Setup(
            party,
            items,
            content.GetSkillDefinitionsTyped(),
            runtime._party_warehouse_service,
            runtime._character_management
        );
        runtime._party_equipment_service.Setup(
            party,
            items,
            runtime._party_warehouse_service,
            gameSession.AllocateEquipmentInstanceId
        );
        runtime._settlement_command_handler.SetupRuntime(runtime);
        runtime._warehouse_handler.Setup(runtime);
        runtime._quest_command_handler.Setup(runtime);
        runtime._reward_flow_handler.Setup(runtime);

        return new RuntimeFixture(runtime, gameSession, runtime._settlement_command_handler);
    }

    private async Task DisposeFixture(RuntimeFixture fixture)
    {
        fixture.GameSession.fail_payload_write = false;
        fixture.Runtime.Dispose();
        int clearError = fixture.GameSession.ClearPersistedGame();
        _test.Eq(clearError, (int)Error.Ok, "清理招募事务回归存档应成功。");
        fixture.GameSession.QueueFree();
        await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private static PartyState BuildParty()
    {
        var party = new PartyState
        {
            leader_member_id = "hero",
            main_character_member_id = "hero",
            active_member_ids = new StringNameList { "hero" },
            gold = 100,
        };
        var hero = new PartyMemberState
        {
            member_id = "hero",
            display_name = "Hero",
            current_hp = 20,
            progression = new UnitProgress
            {
                unit_id = "hero",
                display_name = "Hero",
                unit_base_attributes = new UnitBaseAttributes(),
            },
        };
        hero.progression.unit_base_attributes.custom_stats["storage_space"] = 12;
        hero.progression.unit_base_attributes.custom_stats["hp_max"] = 40;
        party.SetMemberState(hero);
        return party;
    }

    private static GDictionary BuildSettlementRecord() =>
        new()
        {
            ["entity_id"] = $"settlement_{SettlementId}",
            ["template_id"] = "template_city",
            ["settlement_id"] = SettlementId,
            ["display_name"] = "招募测试城",
            ["tier"] = 2,
            ["tier_name"] = "城市",
            ["faction_id"] = "neutral",
            ["country_id"] = "",
            ["origin"] = Vector2I.Zero,
            ["footprint_size"] = Vector2I.One,
            ["facilities"] = new GArray(),
            ["service_npcs"] = new GArray(),
            ["available_services"] = new GArray
            {
                new GDictionary
                {
                    ["settlement_id"] = SettlementId,
                    ["facility_id"] = "guild_hall",
                    ["facility_template_id"] = "guild_hall",
                    ["facility_name"] = "佣兵工会",
                    ["npc_id"] = "npc_mercenary_recruiter",
                    ["npc_template_id"] = "npc_mercenary_recruiter",
                    ["npc_name"] = "佣兵招募官",
                    ["service_type"] = "招募",
                    ["action_id"] = ActionId,
                    ["interaction_script_id"] = RecruitmentService.InteractionScriptId,
                },
            },
            ["is_player_start"] = true,
            ["settlement_state"] = new GDictionary
            {
                ["visited"] = true,
                ["reputation"] = 0,
                ["active_conditions"] = new GArray(),
                ["cooldowns"] = new GDictionary(),
                ["shop_states"] = new GDictionary(),
            },
        };

    private static GDictionary BuildWorldData(GDictionary settlement) =>
        new()
        {
            ["map_seed"] = 1,
            ["world_step"] = 0,
            ["next_equipment_instance_serial"] = 1,
            ["active_submap_id"] = "",
            ["submap_return_stack"] = new GArray(),
            ["settlements"] = new GArray { settlement },
            ["world_events"] = new GArray(),
            ["encounter_anchors"] = new GArray(),
            ["resource_nodes"] = new GArray(),
            ["mounted_submaps"] = new GDictionary(),
            ["world_npcs"] = new GArray(),
            ["player_start_coord"] = Vector2I.Zero,
            ["player_start_settlement_id"] = SettlementId,
            ["player_start_settlement_name"] = "招募测试城",
            ["fog_states"] = new GDictionary
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new GDictionary(),
            },
        };

    private static int ReadNextEquipmentSerial(GameSession gameSession)
    {
        using GodotProjectionLease<GDictionary> worldLease = gameSession.GetWorldDataLease();
        GDictionary world = worldLease.Value;
        if (!world.ContainsKey("next_equipment_instance_serial"))
            return -1;
        Variant value = world["next_equipment_instance_serial"];
        return value.VariantType == Variant.Type.Int ? value.AsInt32() : -1;
    }

    private static IReadOnlyDictionary<string, object> ReadDictionary(
        IReadOnlyDictionary<string, object> values,
        string key
    ) => values != null
        && values.TryGetValue(key, out object value)
        && value is IReadOnlyDictionary<string, object> dictionary
            ? dictionary
            : new Dictionary<string, object>(StringComparer.Ordinal);

    private sealed class RuntimeFixture
    {
        internal RuntimeFixture(
            GameRuntimeFacade runtime,
            GameSession gameSession,
            GameRuntimeSettlementCommandHandler handler
        )
        {
            Runtime = runtime;
            GameSession = gameSession;
            Handler = handler;
        }

        internal GameRuntimeFacade Runtime { get; }
        internal GameSession GameSession { get; }
        internal GameRuntimeSettlementCommandHandler Handler { get; }
    }
}
