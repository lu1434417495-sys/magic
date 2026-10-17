using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

/// <summary>
/// Controlled native acceptance fixture. It starts at a synthetic city footprint with a
/// production recruitment catalog and production UI scenes; it does not claim to replay a
/// natural new-save journey from the village.
/// </summary>
public partial class run_recruitment_native_regression : LifecycleTestSceneTree
{
    private const string TestConfigPath = "test";
    private const string SettlementId = "recruitment_native_city";
    private const string ActionId = "service:recruitment";
    private const string CandidateMemberId = "companion_guard_01";

    private readonly TestHarness _test = new();
    private readonly E2eWait _wait;
    private readonly E2eInputDriver _input;

    public run_recruitment_native_regression()
    {
        _wait = new E2eWait(this);
        _input = new E2eInputDriver(this, _wait);
    }

    public override void _Initialize()
    {
        RunAfterProcessStartup(RunAsync);
    }

    private async void RunAsync()
    {
        NativeFixture fixture = null;
        ShopWindow shopWindow = null;
        PartyManagementWindow partyWindow = null;
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);
            fixture = await BuildRuntimeFixture();

            RuntimeCommandResult open =
                fixture.Handler.CommandExecuteSettlementActionRuntimeTyped(
                    ActionId,
                    new GDictionary()
                );
            _test.True(open.Ok, $"受控fixture实际位于工会据点时应打开招募。message={open.Message}");
            SettlementServiceWindowData windowData = fixture.Runtime.GetActiveShopContext();

            shopWindow = GD.Load<PackedScene>(
                    "res://scenes/ui/shop_window.tscn"
                )
                .Instantiate<ShopWindow>();
            Root.AddChild(shopWindow);
            RuntimeCommandResult submission = null;
            shopWindow.RecruitmentActionRequested += request =>
            {
                submission = fixture.Handler.CommandRecruitCandidateRuntimeTyped(request);
            };
            shopWindow.ShowShop(windowData);
            await _wait.FramesAsync(3);

            _test.True(shopWindow.Visible, "生产 ShopWindow 应显示招募面板。");
            _test.Eq(shopWindow.entry_list.ItemCount, 1, "生产 ShopWindow 应显示唯一候选人。");
            _test.True(shopWindow.title_label.Text.Contains("队友招募"), "标题应明确为队友招募。");
            _test.True(
                shopWindow.details_label.Text.Contains("重击")
                    && shopWindow.details_label.Text.Contains("钢制长剑")
                    && shopWindow.details_label.Text.Contains("皮革短甲"),
                "候选详情应可见技能和真实装备。"
            );
            await Capture(shopWindow, "recruitment-candidate.png");

            await _input.ClickAtAsync(
                shopWindow.entry_list,
                new Vector2(
                    Mathf.Min(120.0f, shopWindow.entry_list.Size.X * 0.5f),
                    Mathf.Min(20.0f, shopWindow.entry_list.Size.Y * 0.5f)
                )
            );
            await _input.ClickAsync(shopWindow.confirm_button);
            await _wait.FramesAsync(2);
            _test.True(
                shopWindow.details_label.Text.Contains("确认支付 80 金"),
                "第一次真实点击应显示80金确认说明。"
            );
            await Capture(shopWindow, "recruitment-confirmation.png");

            await _input.ClickAsync(shopWindow.confirm_button);
            await _wait.UntilAsync(
                () => fixture.Runtime.GetPartyState().HasMemberState(CandidateMemberId),
                120,
                "native recruitment typed submission"
            );
            _test.True(submission?.Ok == true, $"typed 招募事件应由当前handler成功提交。message={submission?.Message}");
            _test.False(shopWindow.Visible, "提交后生产 ShopWindow 应关闭。");
            _test.Eq(fixture.Runtime.GetPartyState().GetGold(), 20, "真实点击后应扣除80金。");
            _test.Eq(
                fixture.Runtime.GetPartyState().active_member_ids.Count,
                2,
                "真实点击后应形成主角与首名队友的两人上阵队伍。"
            );

            partyWindow = GD.Load<PackedScene>(
                    "res://scenes/ui/party_management_window.tscn"
                )
                .Instantiate<PartyManagementWindow>();
            Root.AddChild(partyWindow);
            partyWindow.ShowParty(
                PartyManagementViewBuilder.Capture(
                    fixture.Runtime.GetPartyState(),
                    fixture.Runtime.GetCharacterManagement()
                )
            );
            await _wait.FramesAsync(3);
            _test.True(partyWindow.Visible, "生产队伍管理窗口应能展示招募后的队伍。");
            _test.True(
                partyWindow.status_label.Text.Contains("上阵 2 / 4"),
                "队伍管理窗口应显示两名上阵成员。"
            );
            _test.True(
                HasVisibleText(partyWindow, "艾琳"),
                "队伍管理窗口应实际显示首名队友。"
            );
            await Capture(partyWindow, "recruitment-party.png");
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            await _input.ReleaseAllAsync();
            if (partyWindow != null && GodotObject.IsInstanceValid(partyWindow))
                partyWindow.QueueFree();
            if (shopWindow != null && GodotObject.IsInstanceValid(shopWindow))
                shopWindow.QueueFree();
            if (fixture != null)
                await DisposeFixture(fixture);
            await _wait.NextFrameAsync();
            RequestTestExit(_test.Finish("Recruitment native regression"));
        }
    }

    private async Task<NativeFixture> BuildRuntimeFixture()
    {
        GameSession session = GameSessionTestFactory.CreateBorrowingProcessSnapshot(
            "RecruitmentNativeGameSession"
        );
        session.Name = "RecruitmentNativeGameSession";
        Root.AddChild(session);
        await _wait.NextFrameAsync();

        PartyState party = BuildParty();
        GDictionary settlement = BuildSettlementRecord();
        GDictionary worldData = BuildWorldData(settlement);
        session.ConfigureRuntimeWorldForTests(
            "recruitment_native",
            TestConfigPath,
            worldData,
            party,
            "recruitment_native_test",
            "Recruitment Native Test",
            new Vector2I(8, 8),
            TestWorldGenerationDefinitionFactory.Load(TestConfigPath)
        );

        var runtime = new GameRuntimeFacade
        {
            _generation_definition = session._generation_definition,
        };
        runtime.SetupForTestFixture(session, party, Vector2I.Zero, Vector2I.Zero, "player");
        runtime.SetActiveSettlementId(SettlementId);
        runtime.SetRuntimeActiveModalKind(RuntimeModalKind.Settlement);
        runtime._world_map_data_context.BindRootWorldData(worldData);
        GameContentCatalog content = session.GetContentCatalogTyped();
        runtime._world_map_data_context.ConfigureEncounterChallenges(
            new EncounterChallengeCatalog(
                content.GetBattleEncounterDefinitions(),
                content.GetEncounterRosterDefinitions(),
                content.GetEnemyTemplateDefinitions()
            )
        );
        runtime._world_map_data_context.SyncActiveWorldContext(
            session._generation_definition,
            runtime._grid_system,
            Vector2I.Zero,
            Vector2I.Zero
        );
        runtime._fog_system.Setup(new Vector2I(8, 8));
        runtime._fog_system.RebuildVisibilityForFaction(
            "player",
            new[] { new VisionSourceData("recruitment_native", Vector2I.Zero, 6, "player") }
        );
        IReadOnlyDictionary<StringName, ItemDefinition> items = session.GetItemDefsTyped();
        runtime._character_management.setup(
            party,
            content.GetSkillDefinitionsTyped(),
            session.GetProfessionDefsTyped(),
            session.GetAchievementDefsTyped(),
            items,
            session.GetQuestDefsTyped(),
            content.GetTraitDefsTyped(),
            session.AllocateEquipmentInstanceId,
            session.GetProgressionIdentityCatalogTyped()
        );
        runtime._party_warehouse_service.Setup(
            party,
            items,
            session.AllocateEquipmentInstanceId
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
            session.AllocateEquipmentInstanceId
        );
        runtime._settlement_command_handler.SetupRuntime(runtime);
        runtime._warehouse_handler.Setup(runtime);
        runtime._quest_command_handler.Setup(runtime);
        runtime._reward_flow_handler.Setup(runtime);
        return new NativeFixture(runtime, session, runtime._settlement_command_handler);
    }

    private async Task DisposeFixture(NativeFixture fixture)
    {
        fixture.Runtime.Dispose();
        int clearError = fixture.Session.ClearPersistedGame();
        _test.Eq(clearError, (int)Error.Ok, "清理native招募fixture存档应成功。");
        fixture.Session.QueueFree();
        await _wait.NextFrameAsync();
    }

    private async Task Capture(Control control, string fileName)
    {
        if (DisplayServer.GetName() == "headless")
            return;
        string directory = OS.GetEnvironment("MAGIC_QUEST_CAPTURE_DIR").Trim();
        if (string.IsNullOrEmpty(directory) || !Path.IsPathFullyQualified(directory))
        {
            _test.Fail("Native recruitment capture requires absolute MAGIC_QUEST_CAPTURE_DIR.");
            return;
        }
        string projectRoot = ProjectSettings.GlobalizePath("res://").TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar
        );
        string resolvedDirectory = Path.GetFullPath(directory);
        if (resolvedDirectory.StartsWith(projectRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            _test.Fail("MAGIC_QUEST_CAPTURE_DIR must be outside the repository.");
            return;
        }
        Directory.CreateDirectory(resolvedDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = control.GetViewport().GetTexture().GetImage();
        _test.Eq(
            image.SavePng(Path.Combine(resolvedDirectory, fileName)),
            Error.Ok,
            $"保存原生招募截图 {fileName}。"
        );
    }

    private static bool HasVisibleText(Node root, string expected)
    {
        foreach (Node child in root.FindChildren("*", "Label", true, false))
        {
            if (child is Label label && label.Visible && label.Text.Contains(expected))
                return true;
        }
        foreach (Node child in root.FindChildren("*", "Button", true, false))
        {
            if (child is Button button && button.Visible && button.Text.Contains(expected))
                return true;
        }
        foreach (Node child in root.FindChildren("*", "ItemList", true, false))
        {
            if (child is not ItemList list || !list.Visible)
                continue;
            for (int index = 0; index < list.ItemCount; index++)
            {
                if (list.GetItemText(index).Contains(expected))
                    return true;
            }
        }
        return false;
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
            display_name = "主角",
            current_hp = 20,
            progression = new UnitProgress
            {
                unit_id = "hero",
                display_name = "主角",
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
            ["display_name"] = "招募验收城",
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
            ["player_start_settlement_name"] = "招募验收城",
            ["fog_states"] = new GDictionary
            {
                ["version"] = WorldMapFogSystem.PersistentStateVersion,
                ["factions"] = new GDictionary(),
            },
        };

    private sealed class NativeFixture
    {
        internal NativeFixture(
            GameRuntimeFacade runtime,
            GameSession session,
            GameRuntimeSettlementCommandHandler handler
        )
        {
            Runtime = runtime;
            Session = session;
            Handler = handler;
        }

        internal GameRuntimeFacade Runtime { get; }
        internal GameSession Session { get; }
        internal GameRuntimeSettlementCommandHandler Handler { get; }
    }
}
